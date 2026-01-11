using dersprogramolusturucu.Data;
using dersprogramolusturucu.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace dersprogramolusturucu.Controllers;

[Authorize(Roles = "Rektor")]
public class RektorController : Controller
{
    private readonly AppDbContext _context;

    public RektorController(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var fakulteler = await _context.Fakulteler.Where(f => f.Aktif).ToListAsync();
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        
        ViewBag.AktifDonem = aktifDonem;
        ViewBag.Fakulteler = fakulteler;
        
        return View();
    }

    [HttpGet]
    public IActionResult FakulteEkle()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> FakulteEkle(FakultE fakulte)
    {
        if (ModelState.IsValid)
        {
            _context.Fakulteler.Add(fakulte);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Fakülte başarıyla eklendi.";
            return RedirectToAction("Index");
        }
        return View(fakulte);
    }

    [HttpGet]
    public async Task<IActionResult> FakulteGuncelle(int id)
    {
        var fakulte = await _context.Fakulteler.FindAsync(id);
        if (fakulte == null)
        {
            return NotFound();
        }
        return View(fakulte);
    }

    [HttpPost]
    public async Task<IActionResult> FakulteGuncelle(FakultE fakulte)
    {
        if (ModelState.IsValid)
        {
            _context.Fakulteler.Update(fakulte);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Fakülte başarıyla güncellendi.";
            return RedirectToAction("Index");
        }
        return View(fakulte);
    }

    [HttpGet]
    public async Task<IActionResult> GetFakulteSilmeDurumu(int id)
    {
        var hasData = await _context.Bolumler.AnyAsync(b => b.FakultEId == id) ||
                      await _context.Bloklar.AnyAsync(b => b.FakultEId == id) ||
                      await _context.Kullanicilar.AnyAsync(k => k.FakultEId == id);
        
        return Json(new { hasData });
    }

    [HttpPost]
    public async Task<IActionResult> FakulteSil(int id, bool silIliskiliVeriler = false)
    {
        var fakulte = await _context.Fakulteler.FindAsync(id);
        if (fakulte == null)
        {
            TempData["Error"] = "Fakülte bulunamadı.";
            return RedirectToAction("Index");
        }

        // Alt veri kontrolü (Bölüm, Blok, Kullanıcı)
        var altVeriVarMi = await _context.Bolumler.AnyAsync(b => b.FakultEId == id) ||
                           await _context.Bloklar.AnyAsync(b => b.FakultEId == id) ||
                           await _context.Kullanicilar.AnyAsync(k => k.FakultEId == id);

        if (silIliskiliVeriler)
        {
            // --- CASCADE DELETE (Tüm verileri silme) ---
            
            // 1. Fakülteye bağlı bölümleri ve ID'lerini al
            var bolumler = await _context.Bolumler.Where(b => b.FakultEId == id).ToListAsync();
            var bolumIds = bolumler.Select(b => b.Id).ToList();

            // 2. Fakülteye bağlı blokları ve derslikleri al
            var bloklar = await _context.Bloklar.Include(b => b.Derslikler).Where(b => b.FakultEId == id).ToListAsync();
            var derslikIds = bloklar.SelectMany(b => b.Derslikler).Select(d => d.Id).ToList();

            // 3. İlgili Ders Açımlarını Bul (Dersi veya Hocası bu fakültede olanlar)
            List<DersAcimi> silinecekDersAcimlari = new();
            if (bolumIds.Any())
            {
                silinecekDersAcimlari = await _context.DersAcimlari
                    .Include(da => da.Ders)
                    .Include(da => da.OgretimElemani)
                    .Where(da => (da.Ders != null && bolumIds.Contains(da.Ders.BolumId)) ||
                                 (da.OgretimElemani != null && bolumIds.Contains(da.OgretimElemani.BolumId)))
                    .ToListAsync();
            }
            var dersAcimiIds = silinecekDersAcimlari.Select(da => da.Id).ToList();

            // 4. Program Kayıtlarını Sil
            if (dersAcimiIds.Any() || derslikIds.Any())
            {
                var silinecekProgramKayitlari = await _context.ProgramKayitlari
                    .Where(pk => (dersAcimiIds.Count > 0 && dersAcimiIds.Contains(pk.DersAcimiId)) || 
                                 (pk.DerslikId != null && derslikIds.Count > 0 && derslikIds.Contains((int)pk.DerslikId)))
                    .ToListAsync();
                _context.ProgramKayitlari.RemoveRange(silinecekProgramKayitlari);
            }

            // 5. Ders Açımlarını Sil
            if (silinecekDersAcimlari.Any())
                _context.DersAcimlari.RemoveRange(silinecekDersAcimlari);

            // 6. Dersleri, Hocaları ve Bölüm Adminlerini Sil
            if (bolumIds.Any())
            {
                var dersler = await _context.Dersler.Where(d => bolumIds.Contains(d.BolumId)).ToListAsync();
                _context.Dersler.RemoveRange(dersler);

                var hocalar = await _context.OgretimElemanlari.Where(o => bolumIds.Contains(o.BolumId)).ToListAsync();
                _context.OgretimElemanlari.RemoveRange(hocalar);

                var bolumAdminleri = await _context.Kullanicilar.Where(k => k.BolumId != null && bolumIds.Contains((int)k.BolumId)).ToListAsync();
                _context.Kullanicilar.RemoveRange(bolumAdminleri);
            }

            // 7. Bölümleri Sil
            if (bolumler.Any())
                _context.Bolumler.RemoveRange(bolumler);

            // 8. Blokları ve Derslikleri Sil
            if (derslikIds.Any())
            {
                var derslikOzellikleri = await _context.DerslikOzellikleri.Where(doz => derslikIds.Contains(doz.DerslikId)).ToListAsync();
                _context.DerslikOzellikleri.RemoveRange(derslikOzellikleri);
            }
            foreach(var blok in bloklar) { _context.Derslikler.RemoveRange(blok.Derslikler); }
            
            if (bloklar.Any())
                _context.Bloklar.RemoveRange(bloklar);

            // 9. Fakülte Adminlerini Sil
            var fakulteAdminleri = await _context.Kullanicilar.Where(k => k.FakultEId == id).ToListAsync();
            _context.Kullanicilar.RemoveRange(fakulteAdminleri);

            // 10. Fakülteyi Sil
            _context.Fakulteler.Remove(fakulte);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Fakülte ve ait olduğu tüm veriler başarıyla silindi.";
        }
        else
        {
            if (altVeriVarMi)
            {
                // Veri var ama silme kutucuğu işaretlenmemiş -> Pasif yap
                fakulte.Aktif = false;
                _context.Fakulteler.Update(fakulte);
                await _context.SaveChangesAsync();
                TempData["Warning"] = "Fakülte altında veri bulunduğu için silinmedi, pasif duruma alındı.";
            }
            else
            {
                // Hiç veri yok -> Tamamen sil
                _context.Fakulteler.Remove(fakulte);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Bu fakülteye ait hiç veri yok, tamamen silindi.";
            }
        }

        return RedirectToAction("Index");
    }

    public async Task<IActionResult> FakulteAdminleri()
    {
        var fakulteAdminleri = await _context.Kullanicilar
            .Include(k => k.FakultE)
            .Where(k => k.Rol == Rol.FakulteAdmini && k.FakultE.Aktif)
            .ToListAsync();
        return View(fakulteAdminleri);
    }

    [HttpGet]
    public async Task<IActionResult> FakulteAdminiEkle()
    {
        ViewBag.Fakulteler = await _context.Fakulteler.Where(f => f.Aktif).ToListAsync();
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> FakulteAdminiEkle(string adSoyad, string eposta, string kullaniciAdi, string sifre, int fakulteId)
    {
        if (string.IsNullOrEmpty(adSoyad) || string.IsNullOrEmpty(eposta) || 
            string.IsNullOrEmpty(kullaniciAdi) || string.IsNullOrEmpty(sifre))
        {
            ViewBag.Error = "Tüm alanlar gereklidir.";
            ViewBag.Fakulteler = await _context.Fakulteler.Where(f => f.Aktif).ToListAsync();
            return View();
        }

        // Kullanıcı adı kontrolü
        var mevcutKullanici = await _context.Kullanicilar
            .FirstOrDefaultAsync(k => k.KullaniciAdi == kullaniciAdi);
        if (mevcutKullanici != null)
        {
            ViewBag.Error = "Bu kullanıcı adı zaten kullanılıyor.";
            ViewBag.Fakulteler = await _context.Fakulteler.Where(f => f.Aktif).ToListAsync();
            return View();
        }

        var yeniKullanici = new Kullanici
        {
            AdSoyad = adSoyad,
            Eposta = eposta,
            KullaniciAdi = kullaniciAdi,
            SifreHash = AccountController.HashPassword(sifre),
            Rol = Rol.FakulteAdmini,
            FakultEId = fakulteId
        };

        _context.Kullanicilar.Add(yeniKullanici);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Fakülte admini başarıyla eklendi.";
        return RedirectToAction("FakulteAdminleri");
    }

    [HttpPost]
    public async Task<IActionResult> FakulteAdminiSil(int id)
    {
        var kullanici = await _context.Kullanicilar.FindAsync(id);
        if (kullanici != null && kullanici.Rol == Rol.FakulteAdmini)
        {
            _context.Kullanicilar.Remove(kullanici);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Fakülte admini başarıyla silindi.";
        }
        return RedirectToAction("FakulteAdminleri");
    }

    [HttpGet]
    public IActionResult DonemBaslat()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> DonemBaslat(int donemYil, Donem donem, string aciklama, bool mevcutDonemiDevamEttir = false)
    {
        if (donemYil < 2020 || donemYil > 2030)
        {
            ViewBag.Error = "Geçerli bir yıl giriniz (2020-2030).";
            return View();
        }

        // Aynı yıl ve dönemde mevcut dönem var mı kontrol et
        var mevcutDonem = await _context.AktifDonemler
            .FirstOrDefaultAsync(d => d.DonemYil == donemYil && d.Donem == donem);

        if (mevcutDonem != null && !mevcutDonemiDevamEttir)
        {
            // Mevcut dönem var ve devam ettirilmek istenmiyor - onay iste
            ViewBag.Error = "Bu yıl ve dönemde zaten bir dönem mevcut.";
            ViewBag.MevcutDonem = mevcutDonem;
            ViewBag.DonemYil = donemYil;
            ViewBag.Donem = donem;
            ViewBag.Aciklama = aciklama;
            return View();
        }

        if (mevcutDonem != null && mevcutDonemiDevamEttir)
        {
            // Mevcut dönemi devam ettir - sadece aktif yap
            mevcutDonem.Aktif = true;
            if (string.IsNullOrEmpty(mevcutDonem.Aciklama))
            {
                mevcutDonem.Aciklama = string.IsNullOrEmpty(aciklama) ? $"{donemYil} {(donem == Donem.Guz ? "Güz" : "Bahar")} Dönemi" : aciklama;
            }
            _context.AktifDonemler.Update(mevcutDonem);
        }
        else
        {
            // Mevcut aktif dönemi kapat
            var mevcutAktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
            if (mevcutAktifDonem != null)
            {
                mevcutAktifDonem.Aktif = false;
                mevcutAktifDonem.BitisTarihi = DateTime.Now;
            }

            // Yeni dönem başlat
            var yeniDonem = new AktifDonem
            {
                DonemYil = donemYil,
                Donem = donem,
                Aktif = true,
                BaslangicTarihi = DateTime.Now,
                Aciklama = string.IsNullOrEmpty(aciklama) ? $"{donemYil} {(donem == Donem.Guz ? "Güz" : "Bahar")} Dönemi" : aciklama
            };

            _context.AktifDonemler.Add(yeniDonem);
        }

        await _context.SaveChangesAsync();
        
        var donemAdi = donem == Donem.Guz ? "Güz" : "Bahar";
        var mesaj = mevcutDonem != null && mevcutDonemiDevamEttir 
            ? $"{donemYil} {donemAdi} dönemi devam ettirildi."
            : $"{donemYil} {donemAdi} dönemi başarıyla başlatıldı.";
            
        TempData["Success"] = mesaj;
        return RedirectToAction("Index");
    }

    [HttpPost]
    public async Task<IActionResult> DonemBitir()
    {
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem != null)
        {
            aktifDonem.Aktif = false;
            aktifDonem.BitisTarihi = DateTime.Now;
            await _context.SaveChangesAsync();
            TempData["Success"] = $"{aktifDonem.Aciklama} başarıyla bitirildi.";
        }
        else
        {
            TempData["Error"] = "Aktif dönem bulunamadı.";
        }
        return RedirectToAction("Index");
    }

    public async Task<IActionResult> DonemGecmisi()
    {
        var donemler = await _context.AktifDonemler
            .OrderByDescending(d => d.DonemYil)
            .ThenByDescending(d => d.Donem)
            .ToListAsync();
        return View(donemler);
    }

    [HttpPost]
    public async Task<IActionResult> DonemSil(int id, bool silIlişkiliVeriler = false)
    {
        var donem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Id == id);
        if (donem == null)
        {
            TempData["Error"] = "Silinecek dönem bulunamadı.";
            return RedirectToAction("DonemGecmisi");
        }

        if (silIlişkiliVeriler)
        {
            // İlgili döneme ait tüm ders açımları
            var silinecekAcimIds = await _context.DersAcimlari
                .Where(da => da.DonemYil == donem.DonemYil && da.Donem == donem.Donem)
                .Select(da => da.Id)
                .ToListAsync();

            if (silinecekAcimIds.Count > 0)
            {
                // Önce program kayıtlarını sil
                var programKayitlari = await _context.ProgramKayitlari
                    .Where(pk => silinecekAcimIds.Contains(pk.DersAcimiId))
                    .ToListAsync();
                if (programKayitlari.Count > 0)
                {
                    _context.ProgramKayitlari.RemoveRange(programKayitlari);
                }

                // Sonra ders açımlarını sil
                var dersAcimlari = await _context.DersAcimlari
                    .Where(da => silinecekAcimIds.Contains(da.Id))
                    .ToListAsync();
                if (dersAcimlari.Count > 0)
                {
                    _context.DersAcimlari.RemoveRange(dersAcimlari);
                }
            }

            // Son olarak dönem kaydını sil
            _context.AktifDonemler.Remove(donem);
            await _context.SaveChangesAsync();

            TempData["Success"] = $"{donem.DonemYil} {(donem.Donem == Donem.Guz ? "Güz" : "Bahar")} dönemi ve ilişkili ders açımları/program kayıtları silindi.";
        }
        else
        {
            // Sadece dönem kaydını sil, ilişkili verileri koru
            _context.AktifDonemler.Remove(donem);
            await _context.SaveChangesAsync();

            TempData["Success"] = $"{donem.DonemYil} {(donem.Donem == Donem.Guz ? "Güz" : "Bahar")} dönemi silindi. İlişkili ders açımları ve program kayıtları korundu.";
        }

        return RedirectToAction("DonemGecmisi");
    }

    public async Task<IActionResult> PasifFakulteler()
    {
        var fakulteler = await _context.Fakulteler
            .Where(f => !f.Aktif)
            .ToListAsync();
        return View(fakulteler);
    }

    [HttpPost]
    public async Task<IActionResult> FakulteAktifEt(int id)
    {
        var fakulte = await _context.Fakulteler.FindAsync(id);
        if (fakulte == null)
        {
            TempData["Error"] = "Fakülte bulunamadı.";
            return RedirectToAction("PasifFakulteler");
        }

        fakulte.Aktif = true;
        _context.Fakulteler.Update(fakulte);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Fakülte tekrar aktif edildi.";
        return RedirectToAction("PasifFakulteler");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }
}
