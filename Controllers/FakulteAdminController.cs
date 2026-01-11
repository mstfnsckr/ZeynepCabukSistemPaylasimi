using dersprogramolusturucu.Data;
using dersprogramolusturucu.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace dersprogramolusturucu.Controllers;

[Authorize(Roles = "FakulteAdmini")]
public class FakulteAdminController : Controller
{
    private readonly AppDbContext _context;

    public FakulteAdminController(AppDbContext context)
    {
        _context = context;
    }

    // API: Aktif dönem için bu fakültede zaten açılmış ders Id'leri
    [HttpGet]
    public async Task<IActionResult> GetZatenAcikDersIds()
    {
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            return Json(new List<int>());
        }

        var fakulteId = GetFakulteId();
        var ids = await _context.DersAcimlari
            .Include(da => da.Ders)!.ThenInclude(d => d!.Bolum)
            .Where(da => da.DonemYil == aktifDonem.DonemYil && da.Donem == aktifDonem.Donem && da.Ders!.Bolum!.FakultEId == fakulteId)
            .Select(da => da.DersId)
            .Distinct()
            .ToListAsync();
        return Json(ids);
    }

    private int GetFakulteId()
    {
        var fakulteIdClaim = User.FindFirst("FakultEId")?.Value;
        return int.Parse(fakulteIdClaim ?? "0");
    }

    public async Task<IActionResult> Index()
    {
        var fakulteId = GetFakulteId();
        var fakulte = await _context.Fakulteler
            .Include(f => f.Bloklar)
            .Include(f => f.Bolumler)
            .FirstOrDefaultAsync(f => f.Id == fakulteId);
        
        ViewBag.FakulteName = fakulte?.Ad;
        return View(fakulte);
    }

    // Blok Yönetimi
    public async Task<IActionResult> Bloklar()
    {
        var fakulteId = GetFakulteId();
        var bloklar = await _context.Bloklar
            .Where(b => b.FakultEId == fakulteId)
            .ToListAsync();
        return View(bloklar);
    }

    [HttpGet]
    public IActionResult BlokEkle()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> BlokEkle(Blok blok)
    {
        blok.FakultEId = GetFakulteId();
        if (ModelState.IsValid)
        {
            _context.Bloklar.Add(blok);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Blok başarıyla eklendi.";
            return RedirectToAction("Bloklar");
        }
        return View(blok);
    }

    [HttpGet]
    public async Task<IActionResult> GetBlokSilmeDurumu(int id)
    {
        var hasData = await _context.Derslikler.AnyAsync(d => d.BlokId == id);
        return Json(new { hasData });
    }

    [HttpPost]
    public async Task<IActionResult> BlokSil(int id, bool silIliskiliVeriler = false)
    {
        var blok = await _context.Bloklar.FindAsync(id);
        if (blok != null && blok.FakultEId == GetFakulteId())
        {
            var hasData = await _context.Derslikler.AnyAsync(d => d.BlokId == blok.Id);

            if (silIliskiliVeriler)
            {
                // Cascade Delete: Blok -> Derslikler -> (Özellikler, Program Kayıtları)
                var derslikler = await _context.Derslikler.Where(d => d.BlokId == blok.Id).ToListAsync();
                var derslikIds = derslikler.Select(d => d.Id).ToList();

                if (derslikIds.Any())
                {
                    var ozellikler = await _context.DerslikOzellikleri.Where(o => derslikIds.Contains(o.DerslikId)).ToListAsync();
                    _context.DerslikOzellikleri.RemoveRange(ozellikler);

                    var programlar = await _context.ProgramKayitlari.Where(p => p.DerslikId != null && derslikIds.Contains((int)p.DerslikId)).ToListAsync();
                    _context.ProgramKayitlari.RemoveRange(programlar);

                    _context.Derslikler.RemoveRange(derslikler);
                }
                _context.Bloklar.Remove(blok);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Blok ve bağlı tüm derslikler silindi.";
            }
            else if (hasData)
            {
                TempData["Error"] = "Bu blokta derslikler var. Silmek için 'Tüm verileri sil' seçeneğini kullanmalısınız.";
            }
            else
            {
                _context.Bloklar.Remove(blok);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Blok başarıyla silindi.";
            }
        }
        return RedirectToAction("Bloklar");
    }

    // Derslik Yönetimi
    public async Task<IActionResult> Derslikler()
    {
        var fakulteId = GetFakulteId();
        var derslikler = await _context.Derslikler
            .Include(d => d.Blok)
            .Include(d => d.Ozellikler)
            .Where(d => d.Blok!.FakultEId == fakulteId && d.Aktif)
            .ToListAsync();
        return View(derslikler);
    }

    [HttpGet]
    public async Task<IActionResult> DerslikEkle()
    {
        var fakulteId = GetFakulteId();
        ViewBag.Bloklar = await _context.Bloklar
            .Where(b => b.FakultEId == fakulteId)
            .ToListAsync();
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> DerslikEkle(Derslik derslik, List<DerslikOzelligi> ozellikler)
    {
        var fakulteId = GetFakulteId();
        var blok = await _context.Bloklar.FindAsync(derslik.BlokId);
        
        if (blok == null || blok.FakultEId != fakulteId)
        {
            ViewBag.Error = "Geçersiz blok seçimi.";
            ViewBag.Bloklar = await _context.Bloklar.Where(b => b.FakultEId == fakulteId).ToListAsync();
            return View(derslik);
        }

        if (ModelState.IsValid)
        {
            _context.Derslikler.Add(derslik);
            await _context.SaveChangesAsync();

            // Özellikleri ekle
            foreach (var ozellik in ozellikler)
            {
                _context.DerslikOzellikleri.Add(new DerslikOzellik
                {
                    DerslikId = derslik.Id,
                    Ozellik = ozellik
                });
            }
            await _context.SaveChangesAsync();

            TempData["Success"] = "Derslik başarıyla eklendi.";
            return RedirectToAction("Derslikler");
        }

        ViewBag.Bloklar = await _context.Bloklar.Where(b => b.FakultEId == fakulteId).ToListAsync();
        return View(derslik);
    }

    // Bölüm Yönetimi
    public async Task<IActionResult> Bolumler()
    {
        var fakulteId = GetFakulteId();
        var bolumler = await _context.Bolumler
            .Where(b => b.FakultEId == fakulteId && b.Aktif)
            .ToListAsync();
        return View(bolumler);
    }

    [HttpGet]
    public IActionResult BolumEkle()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> BolumEkle(Bolum bolum)
    {
        bolum.FakultEId = GetFakulteId();
        if (ModelState.IsValid)
        {
            _context.Bolumler.Add(bolum);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Bölüm başarıyla eklendi.";
            return RedirectToAction("Bolumler");
        }
        return View(bolum);
    }

    // Öğretim Elemanı Yönetimi
    public async Task<IActionResult> OgretimElemanlari()
    {
        var fakulteId = GetFakulteId();
        var ogretimElemanlari = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .Where(o => o.Bolum!.FakultEId == fakulteId && o.Aktif)
            .ToListAsync();
        return View(ogretimElemanlari);
    }

    [HttpGet]
    public async Task<IActionResult> OgretimElemaniEkle()
    {
        var fakulteId = GetFakulteId();
        ViewBag.Bolumler = await _context.Bolumler
            .Where(b => b.FakultEId == fakulteId && b.Aktif)
            .ToListAsync();
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> OgretimElemaniEkle(OgretimElemani ogretimElemani)
    {
        var fakulteId = GetFakulteId();
        var bolum = await _context.Bolumler.FindAsync(ogretimElemani.BolumId);
        
        if (bolum == null || bolum.FakultEId != fakulteId)
        {
            ViewBag.Error = "Geçersiz bölüm seçimi.";
            ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId && b.Aktif).ToListAsync();
            return View(ogretimElemani);
        }

        if (ModelState.IsValid)
        {
            _context.OgretimElemanlari.Add(ogretimElemani);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Öğretim elemanı başarıyla eklendi.";
            return RedirectToAction("OgretimElemanlari");
        }

        ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId && b.Aktif).ToListAsync();
        return View(ogretimElemani);
    }

    // Ders Yönetimi
    public async Task<IActionResult> Dersler()
    {
        var fakulteId = GetFakulteId();
        var dersler = await _context.Dersler
            .Include(d => d.Bolum)
            .Where(d => d.Bolum!.FakultEId == fakulteId && d.Aktif)
            .ToListAsync();
        return View(dersler);
    }

    [HttpGet]
    public async Task<IActionResult> DersEkle()
    {
        var fakulteId = GetFakulteId();
        ViewBag.Bolumler = await _context.Bolumler
            .Where(b => b.FakultEId == fakulteId && b.Aktif)
            .ToListAsync();
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> DersEkle(Ders ders)
    {
        var fakulteId = GetFakulteId();
        var bolum = await _context.Bolumler.FindAsync(ders.BolumId);
        
        if (bolum == null || bolum.FakultEId != fakulteId)
        {
            ViewBag.Error = "Geçersiz bölüm seçimi.";
            ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId && b.Aktif).ToListAsync();
            return View(ders);
        }

        if (ModelState.IsValid)
        {
            // YL/DR seviyeleri için öğretim türü ayrımı yoktur: tek kayıt, Normal olarak kaydet
            if (ders.SinifSeviyesi == SinifSeviyesi.YL || ders.SinifSeviyesi == SinifSeviyesi.DR)
            {
                ders.OgretimTuru = OgretimTuru.Normal; // güvence
                _context.Dersler.Add(ders);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Ders (YL/DR) başarıyla eklendi.";
            }
            else
            {
                // Eğer "Her İkisi" seçilmişse, hem NÖ hem İÖ için ayrı kayıtlar oluştur
                if (ders.OgretimTuru == OgretimTuru.Her_Ikisi)
                {
                    // Normal Öğretim için kayıt
                    var normalDers = new Ders
                    {
                        Ad = ders.Ad,
                        Kredi = ders.Kredi,
                        TeorikSaat = ders.TeorikSaat,
                        OgrenciSayisi = ders.OgrenciSayisi,
                        SinifSeviyesi = ders.SinifSeviyesi,
                        OgretimTuru = OgretimTuru.Normal,
                        Secmeli = ders.Secmeli,
                        BolumId = ders.BolumId
                    };
                    _context.Dersler.Add(normalDers);

                    // İkinci Öğretim için kayıt
                    var ikinciDers = new Ders
                    {
                        Ad = ders.Ad,
                        Kredi = ders.Kredi,
                        TeorikSaat = ders.TeorikSaat,
                        OgrenciSayisi = ders.OgrenciSayisi,
                        SinifSeviyesi = ders.SinifSeviyesi,
                        OgretimTuru = OgretimTuru.Ikinci,
                        Secmeli = ders.Secmeli,
                        BolumId = ders.BolumId
                    };
                    _context.Dersler.Add(ikinciDers);

                    await _context.SaveChangesAsync();
                    TempData["Success"] = "Ders hem Normal Öğretim hem de İkinci Öğretim için başarıyla eklendi.";
                }
                else
                {
                    // Tek öğretim türü için normal işlem
                    _context.Dersler.Add(ders);
                    await _context.SaveChangesAsync();
                    TempData["Success"] = "Ders başarıyla eklendi.";
                }
            }
            
            return RedirectToAction("Dersler");
        }

        ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId && b.Aktif).ToListAsync();
        return View(ders);
    }

    [HttpGet]
    public async Task<IActionResult> DersGuncelle(int id)
    {
        var fakulteId = GetFakulteId();
        var ders = await _context.Dersler
            .Include(d => d.Bolum)
            .FirstOrDefaultAsync(d => d.Id == id && d.Bolum!.FakultEId == fakulteId && d.Aktif);

        if (ders == null)
        {
            TempData["Error"] = "Ders bulunamadı.";
            return RedirectToAction("Dersler");
        }

        ViewBag.Bolumler = await _context.Bolumler
            .Where(b => b.FakultEId == fakulteId && b.Aktif)
            .ToListAsync();
        return View(ders);
    }

    [HttpPost]
    public async Task<IActionResult> DersGuncelle(Ders ders)
    {
        var fakulteId = GetFakulteId();
        var mevcutDers = await _context.Dersler
            .Include(d => d.Bolum)
            .FirstOrDefaultAsync(d => d.Id == ders.Id && d.Bolum!.FakultEId == fakulteId);

        if (mevcutDers == null)
        {
            TempData["Error"] = "Ders bulunamadı.";
            return RedirectToAction("Dersler");
        }

        var bolum = await _context.Bolumler.FindAsync(ders.BolumId);
        if (bolum == null || bolum.FakultEId != fakulteId)
        {
            ViewBag.Error = "Geçersiz bölüm seçimi.";
            ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId && b.Aktif).ToListAsync();
            return View(ders);
        }

        if (ModelState.IsValid)
        {
            mevcutDers.Ad = ders.Ad;
            mevcutDers.Kredi = ders.Kredi;
            mevcutDers.TeorikSaat = ders.TeorikSaat;
            mevcutDers.OgrenciSayisi = ders.OgrenciSayisi;
            mevcutDers.SinifSeviyesi = ders.SinifSeviyesi;
            mevcutDers.Secmeli = ders.Secmeli;
            mevcutDers.BolumId = ders.BolumId;
            
            // Öğretim türü sadece YL/DR değilse güncellenebilir
            if (mevcutDers.SinifSeviyesi != SinifSeviyesi.YL && mevcutDers.SinifSeviyesi != SinifSeviyesi.DR)
            {
                mevcutDers.OgretimTuru = ders.OgretimTuru;
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = "Ders başarıyla güncellendi.";
            return RedirectToAction("Dersler");
        }

        ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId && b.Aktif).ToListAsync();
        return View(ders);
    }

    // Ders Açımı Yönetimi
    public async Task<IActionResult> DersAcimlari()
    {
        var fakulteId = GetFakulteId();
        var dersAcimlari = await _context.DersAcimlari
            .Include(da => da.Ders)
            .ThenInclude(d => d!.Bolum)
            .Include(da => da.OgretimElemani)
            .Include(da => da.AsalFakulte)
            .Where(da => da.Ders!.Bolum!.FakultEId == fakulteId)
            .ToListAsync();
        
        // Aktif dönem bilgisini ViewBag'e ekle
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        ViewBag.AktifDonem = aktifDonem;
        
        return View(dersAcimlari);
    }

    [HttpGet]
    public async Task<IActionResult> DersAcimiEkle()
    {
        var fakulteId = GetFakulteId();
        
        // Aktif dönem kontrolü
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            TempData["Error"] = "Aktif dönem bulunamadı. Rektör tarafından dönem başlatılması gerekiyor.";
            return RedirectToAction("Index");
        }
        
        ViewBag.AktifDonem = aktifDonem;
        ViewBag.Dersler = await _context.Dersler
            .Include(d => d.Bolum)
            .Where(d => d.Bolum!.FakultEId == fakulteId && d.Aktif)
            .ToListAsync();
        ViewBag.OgretimElemanlari = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .Where(o => o.Bolum!.FakultEId == fakulteId && o.Aktif)
            .ToListAsync();
        // Diğer fakülteleri transfer için sun
        ViewBag.TumFakulteler = await _context.Fakulteler
            .Where(f => f.Id != fakulteId)
            .ToListAsync();
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> DersAcimiEkle(int[] DersIds, int OgretimElemaniId, bool transferMi = false)
    {
        var fakulteId = GetFakulteId();
        
        // Aktif dönem kontrolü
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            TempData["Error"] = "Aktif dönem bulunamadı. Rektör tarafından dönem başlatılması gerekiyor.";
            return RedirectToAction("Index");
        }
        
        if (DersIds == null || DersIds.Length == 0)
        {
            ViewBag.Error = "En az bir ders seçmelisiniz.";
            await LoadDersAcimiEkleViewBag(fakulteId, aktifDonem);
            return View();
        }

        // Öğretim elemanını kontrol et
        var ogretimElemani = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .FirstOrDefaultAsync(o => o.Id == OgretimElemaniId);

        if (ogretimElemani == null)
        {
            ViewBag.Error = "Geçersiz öğretim elemanı seçimi.";
            await LoadDersAcimiEkleViewBag(fakulteId, aktifDonem);
            return View();
        }

        // Transfer değilse öğretim elemanının bu fakülteye ait olduğunu kontrol et
        if (!transferMi && ogretimElemani.Bolum!.FakultEId != fakulteId)
        {
            ViewBag.Error = "Seçilen öğretim elemanı bu fakülteye ait değil.";
            await LoadDersAcimiEkleViewBag(fakulteId, aktifDonem);
            return View();
        }

        // Seçilen derslerin bu fakülteye ait olduğunu kontrol et
        var dersler = await _context.Dersler
            .Include(d => d.Bolum)
            .Where(d => DersIds.Contains(d.Id) && d.Bolum!.FakultEId == fakulteId)
            .ToListAsync();

        if (dersler.Count != DersIds.Length)
        {
            ViewBag.Error = "Geçersiz ders seçimi.";
            await LoadDersAcimiEkleViewBag(fakulteId, aktifDonem);
            return View();
        }

        // Her ders için ayrı ders açımı oluştur
        var eklenenDersler = new List<string>();
        var atlananZatenAcik = new List<string>();
        foreach (var ders in dersler)
        {
            // Bu derse ait herhangi bir açım zaten var mı? (yıl/dönem bazında tekil olsun)
            var dersZatenAcikMi = await _context.DersAcimlari
                .AnyAsync(da => da.DersId == ders.Id && da.DonemYil == aktifDonem.DonemYil && da.Donem == aktifDonem.Donem);

            if (dersZatenAcikMi)
            {
                atlananZatenAcik.Add($"{ders.Ad} ({(ders.OgretimTuru == OgretimTuru.Normal ? "NÖ" : "İÖ")})");
                continue;
            }

            // Aynı kombinasyon zaten var mı (tekrar güvenlik)
            var mevcutAcim = await _context.DersAcimlari
                .FirstOrDefaultAsync(da => da.DersId == ders.Id &&
                                          da.OgretimElemaniId == OgretimElemaniId &&
                                          da.DonemYil == aktifDonem.DonemYil &&
                                          da.Donem == aktifDonem.Donem);

            if (mevcutAcim == null)
            {
                var yeniDersAcimi = new DersAcimi
                {
                    DersId = ders.Id,
                    OgretimElemaniId = OgretimElemaniId,
                    DonemYil = aktifDonem.DonemYil,
                    Donem = aktifDonem.Donem,
                    TransferEdildi = transferMi,
                    AsalFakulteId = transferMi ? ogretimElemani.Bolum!.FakultEId : null
                };
                _context.DersAcimlari.Add(yeniDersAcimi);
                
                eklenenDersler.Add($"{ders.Ad} ({(ders.OgretimTuru == OgretimTuru.Normal ? "NÖ" : "İÖ")})");
            }
        }

        if (eklenenDersler.Count > 0)
        {
            await _context.SaveChangesAsync();
            TempData["Success"] = $"{eklenenDersler.Count} ders açımı başarıyla eklendi: {string.Join(", ", eklenenDersler)}";
        }
        else
        {
            TempData["Warning"] = "Hiçbir ders eklenmedi.";
        }

        if (atlananZatenAcik.Count > 0)
        {
            TempData["Warning2"] = $"Zaten açılmış olduğu için atlanan dersler: {string.Join(", ", atlananZatenAcik)}";
        }

        return RedirectToAction("DersAcimlari");
    }

    private async Task LoadDersAcimiEkleViewBag(int fakulteId, AktifDonem aktifDonem)
    {
        ViewBag.AktifDonem = aktifDonem;
        ViewBag.Dersler = await _context.Dersler.Include(d => d.Bolum).Where(d => d.Bolum!.FakultEId == fakulteId && d.Aktif).ToListAsync();
        ViewBag.OgretimElemanlari = await _context.OgretimElemanlari.Include(o => o.Bolum).Where(o => o.Bolum!.FakultEId == fakulteId && o.Aktif).ToListAsync();
        ViewBag.TumFakulteler = await _context.Fakulteler.Where(f => f.Id != fakulteId).ToListAsync();
    }

    // Bölüm Admini Yönetimi
    public async Task<IActionResult> BolumAdminleri()
    {
        var fakulteId = GetFakulteId();
        var bolumAdminleri = await _context.Kullanicilar
            .Include(k => k.Bolum)
            .Where(k => k.Rol == Rol.BolumAdmini && k.Bolum!.FakultEId == fakulteId)
            .ToListAsync();
        return View(bolumAdminleri);
    }

    [HttpGet]
    public async Task<IActionResult> BolumAdminiEkle()
    {
        var fakulteId = GetFakulteId();
        ViewBag.Bolumler = await _context.Bolumler
            .Where(b => b.FakultEId == fakulteId)
            .ToListAsync();
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> BolumAdminiEkle(string adSoyad, string eposta, string kullaniciAdi, string sifre, int bolumId)
    {
        var fakulteId = GetFakulteId();
        var bolum = await _context.Bolumler.FindAsync(bolumId);
        
        if (bolum == null || bolum.FakultEId != fakulteId)
        {
            ViewBag.Error = "Geçersiz bölüm seçimi.";
            ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId).ToListAsync();
            return View();
        }

        if (string.IsNullOrEmpty(adSoyad) || string.IsNullOrEmpty(eposta) || 
            string.IsNullOrEmpty(kullaniciAdi) || string.IsNullOrEmpty(sifre))
        {
            ViewBag.Error = "Tüm alanlar gereklidir.";
            ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId).ToListAsync();
            return View();
        }

        var mevcutKullanici = await _context.Kullanicilar
            .FirstOrDefaultAsync(k => k.KullaniciAdi == kullaniciAdi);
        if (mevcutKullanici != null)
        {
            ViewBag.Error = "Bu kullanıcı adı zaten kullanılıyor.";
            ViewBag.Bolumler = await _context.Bolumler.Where(b => b.FakultEId == fakulteId).ToListAsync();
            return View();
        }

        var yeniKullanici = new Kullanici
        {
            AdSoyad = adSoyad,
            Eposta = eposta,
            KullaniciAdi = kullaniciAdi,
            SifreHash = AccountController.HashPassword(sifre),
            Rol = Rol.BolumAdmini,
            BolumId = bolumId
        };

        _context.Kullanicilar.Add(yeniKullanici);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Bölüm admini başarıyla eklendi.";
        return RedirectToAction("BolumAdminleri");
    }

    [HttpGet]
    public async Task<IActionResult> GetDerslikSilmeDurumu(int id)
    {
        var hasData = await _context.ProgramKayitlari.AnyAsync(pk => pk.DerslikId == id);
        return Json(new { hasData });
    }

    [HttpPost]
    public async Task<IActionResult> DerslikSil(int id, bool silIliskiliVeriler = false)
    {
        var fakulteId = GetFakulteId();
        var derslik = await _context.Derslikler
            .Include(d => d.Blok)
            .FirstOrDefaultAsync(d => d.Id == id && d.Blok!.FakultEId == fakulteId);

        if (derslik != null)
        {
            // Bu derslik herhangi bir program kaydında (aktif veya geçmiş) kullanılmış mı?
            var kullanildiMi = await _context.ProgramKayitlari.AnyAsync(pk => pk.DerslikId == derslik.Id);

            if (silIliskiliVeriler)
            {
                // Hard Delete
                var programlar = await _context.ProgramKayitlari.Where(pk => pk.DerslikId == derslik.Id).ToListAsync();
                _context.ProgramKayitlari.RemoveRange(programlar);

                var ozellikler = await _context.DerslikOzellikleri.Where(o => o.DerslikId == derslik.Id).ToListAsync();
                _context.DerslikOzellikleri.RemoveRange(ozellikler);

                _context.Derslikler.Remove(derslik);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Derslik ve ilişkili tüm kayıtlar silindi.";
            }
            else if (kullanildiMi)
            {
                // Soft delete: pasif yap
                derslik.Aktif = false;
                _context.Derslikler.Update(derslik);
                await _context.SaveChangesAsync();
                TempData["Warning"] = "Derslik geçmiş veya aktif programlarda kullanıldığı için pasif edildi.";
            }
            else
            {
                // Hiç kullanılmadıysa tamamen sil
                var ozellikler = await _context.DerslikOzellikleri.Where(o => o.DerslikId == derslik.Id).ToListAsync();
                _context.DerslikOzellikleri.RemoveRange(ozellikler);

                _context.Derslikler.Remove(derslik);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Derslik tamamen silindi.";
            }
        }
        return RedirectToAction("Derslikler");
    }

    [HttpGet]
    public async Task<IActionResult> GetBolumSilmeDurumu(int id)
    {
        var hasData = await _context.Dersler.AnyAsync(d => d.BolumId == id) ||
                      await _context.OgretimElemanlari.AnyAsync(o => o.BolumId == id) ||
                      await _context.Kullanicilar.AnyAsync(k => k.BolumId == id);
        return Json(new { hasData });
    }

    [HttpPost]
    public async Task<IActionResult> BolumSil(int id, bool silIliskiliVeriler = false)
    {
        var fakulteId = GetFakulteId();
        var bolum = await _context.Bolumler
            .FirstOrDefaultAsync(b => b.Id == id && b.FakultEId == fakulteId);

        if (bolum != null)
        {
            var hasData = await _context.Dersler.AnyAsync(d => d.BolumId == id) ||
                          await _context.OgretimElemanlari.AnyAsync(o => o.BolumId == id) ||
                          await _context.Kullanicilar.AnyAsync(k => k.BolumId == id);

            if (silIliskiliVeriler)
            {
                // Cascade Delete: Bölüm -> Dersler, Hocalar, Adminler -> Ders Açımları -> Program Kayıtları
                var dersler = await _context.Dersler.Where(d => d.BolumId == id).ToListAsync();
                var dersIds = dersler.Select(d => d.Id).ToList();
                
                var hocalar = await _context.OgretimElemanlari.Where(o => o.BolumId == id).ToListAsync();
                var hocaIds = hocalar.Select(h => h.Id).ToList();

                List<DersAcimi> dersAcimlari = new();
                if (dersIds.Any() || hocaIds.Any())
                {
                    dersAcimlari = await _context.DersAcimlari
                        .Where(da => (dersIds.Count > 0 && dersIds.Contains(da.DersId)) || (hocaIds.Count > 0 && hocaIds.Contains(da.OgretimElemaniId)))
                        .ToListAsync();
                }
                var acimIds = dersAcimlari.Select(da => da.Id).ToList();

                if (acimIds.Any())
                {
                    var programlar = await _context.ProgramKayitlari.Where(pk => acimIds.Contains(pk.DersAcimiId)).ToListAsync();
                    _context.ProgramKayitlari.RemoveRange(programlar);
                }
                
                if (dersAcimlari.Any())
                    _context.DersAcimlari.RemoveRange(dersAcimlari);

                if (dersler.Any())
                    _context.Dersler.RemoveRange(dersler);
                
                if (hocalar.Any())
                    _context.OgretimElemanlari.RemoveRange(hocalar);
                
                var adminler = await _context.Kullanicilar.Where(k => k.BolumId == id).ToListAsync();
                if (adminler.Any())
                    _context.Kullanicilar.RemoveRange(adminler);

                _context.Bolumler.Remove(bolum);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Bölüm ve tüm alt verileri silindi.";
            }
            else if (hasData)
            {
                bolum.Aktif = false;
                _context.Bolumler.Update(bolum);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Bölüm pasif hale getirildi. Alt veriler korunmuştur.";
            }
            else
            {
                _context.Bolumler.Remove(bolum);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Bölüm tamamen silindi.";
            }
        }
        return RedirectToAction("Bolumler");
    }

    [HttpGet]
    public async Task<IActionResult> GetOgretimElemaniSilmeDurumu(int id)
    {
        var hasData = await _context.DersAcimlari.AnyAsync(da => da.OgretimElemaniId == id);
        return Json(new { hasData });
    }

    [HttpPost]
    public async Task<IActionResult> OgretimElemaniSil(int id, bool silIliskiliVeriler = false)
    {
        var fakulteId = GetFakulteId();
        var ogretimElemani = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .FirstOrDefaultAsync(o => o.Id == id && o.Bolum!.FakultEId == fakulteId);

        if (ogretimElemani != null)
        {
            var hasData = await _context.DersAcimlari.AnyAsync(da => da.OgretimElemaniId == id);

            if (silIliskiliVeriler)
            {
                // Cascade Delete
                var acimlar = await _context.DersAcimlari.Where(da => da.OgretimElemaniId == id).ToListAsync();
                var acimIds = acimlar.Select(da => da.Id).ToList();

                if (acimIds.Any())
                {
                    var programlar = await _context.ProgramKayitlari.Where(pk => acimIds.Contains(pk.DersAcimiId)).ToListAsync();
                    _context.ProgramKayitlari.RemoveRange(programlar);
                }

                if (acimlar.Any())
                    _context.DersAcimlari.RemoveRange(acimlar);
                
                _context.OgretimElemanlari.Remove(ogretimElemani);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Öğretim elemanı ve tüm geçmiş kayıtları silindi.";
            }
            else if (!hasData)
            {
                // Tamamen sil
                _context.OgretimElemanlari.Remove(ogretimElemani);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Öğretim elemanı geçmişte hiç kullanılmadığı için tamamen silindi.";
            }
            else
            {
                // Öğretim elemanını pasif yap (soft delete)
                ogretimElemani.Aktif = false;
                _context.OgretimElemanlari.Update(ogretimElemani);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Öğretim elemanı pasif edildi.";
            }
        }
        return RedirectToAction("OgretimElemanlari");
    }

    [HttpGet]
    public async Task<IActionResult> GetDersSilmeDurumu(int id)
    {
        var hasData = await _context.DersAcimlari.AnyAsync(da => da.DersId == id);
        return Json(new { hasData });
    }

    [HttpPost]
    public async Task<IActionResult> DersSil(int id, bool silIliskiliVeriler = false)
    {
        var fakulteId = GetFakulteId();
        var ders = await _context.Dersler
            .Include(d => d.Bolum)
            .FirstOrDefaultAsync(d => d.Id == id && d.Bolum!.FakultEId == fakulteId);

        if (ders != null)
        {
            // Bu derse ait herhangi bir ders açımı var mı?
            var acimVarMi = await _context.DersAcimlari.AnyAsync(da => da.DersId == ders.Id);

            if (silIliskiliVeriler)
            {
                // Cascade Delete
                var acimlar = await _context.DersAcimlari.Where(da => da.DersId == id).ToListAsync();
                var acimIds = acimlar.Select(da => da.Id).ToList();

                if (acimIds.Any())
                {
                    var programlar = await _context.ProgramKayitlari.Where(pk => acimIds.Contains(pk.DersAcimiId)).ToListAsync();
                    _context.ProgramKayitlari.RemoveRange(programlar);
                }

                if (acimlar.Any())
                    _context.DersAcimlari.RemoveRange(acimlar);
                
                _context.Dersler.Remove(ders);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Ders ve tüm geçmiş kayıtları silindi.";
            }
            else if (acimVarMi)
            {
                // Soft delete: pasif yap
                ders.Aktif = false;
                _context.Dersler.Update(ders);
                await _context.SaveChangesAsync();
                TempData["Warning"] = "Derse ait kullanım bulunduğu için ders pasif edildi.";
            }
            else
            {
                _context.Dersler.Remove(ders);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Ders tamamen silindi.";
            }
        }
        return RedirectToAction("Dersler");
    }

    [HttpPost]
    public async Task<IActionResult> BolumAdminiSil(int id)
    {
        var fakulteId = GetFakulteId();
        var kullanici = await _context.Kullanicilar
            .Include(k => k.Bolum)
            .FirstOrDefaultAsync(k => k.Id == id && k.Rol == Rol.BolumAdmini && k.Bolum!.FakultEId == fakulteId);

        if (kullanici != null)
        {
            _context.Kullanicilar.Remove(kullanici);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Bölüm admini başarıyla silindi.";
        }
        return RedirectToAction("BolumAdminleri");
    }

    [HttpPost]
    public async Task<IActionResult> DersAcimiSil(int id)
    {
        var fakulteId = GetFakulteId();
        // Sadece aktif dönem silinebilir
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            TempData["Error"] = "Aktif dönem bulunamadı. Sadece aktif dönem ders açımı silinebilir.";
            return RedirectToAction("DersAcimlari");
        }
        var dersAcimi = await _context.DersAcimlari
            .Include(da => da.Ders)
            .ThenInclude(d => d!.Bolum)
            .FirstOrDefaultAsync(da => da.Id == id && da.Ders!.Bolum!.FakultEId == fakulteId && da.DonemYil == aktifDonem.DonemYil && da.Donem == aktifDonem.Donem);

        if (dersAcimi != null)
        {
            _context.DersAcimlari.Remove(dersAcimi);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Ders açımı başarıyla silindi.";
        }
        else
        {
            TempData["Error"] = "Sadece aktif döneme ait ders açımları silinebilir.";
        }
        return RedirectToAction("DersAcimlari");
    }

    // API endpoint for loading departments by faculty
    [HttpGet]
    public async Task<IActionResult> GetBolumler(int fakulteId)
    {
        var bolumler = await _context.Bolumler
            .Where(b => b.FakultEId == fakulteId && b.Aktif)
            .Select(b => new {
                id = b.Id,
                ad = b.Ad
            })
            .ToListAsync();

        return Json(bolumler);
    }

    // API endpoint for loading instructors by department
    [HttpGet]
    public async Task<IActionResult> GetOgretimElemanlariByBolum(int bolumId)
    {
        var ogretimElemanlari = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .Where(o => o.BolumId == bolumId && o.Aktif)
            .Select(o => new {
                id = o.Id,
                adSoyad = o.AdSoyad,
                bolumAd = o.Bolum!.Ad
            })
            .ToListAsync();

        return Json(ogretimElemanlari);
    }

    // API endpoint for loading instructors from other faculties (legacy - kept for compatibility)
    [HttpGet]
    public async Task<IActionResult> GetOgretimElemanlari(int fakulteId)
    {
        var ogretimElemanlari = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .Where(o => o.Bolum!.FakultEId == fakulteId && o.Aktif)
            .Select(o => new {
                id = o.Id,
                adSoyad = o.AdSoyad,
                bolumAd = o.Bolum!.Ad
            })
            .ToListAsync();

        return Json(ogretimElemanlari);
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }

    [HttpGet]
    public async Task<IActionResult> DerslikGuncelle(int id)
    {
        var fakulteId = GetFakulteId();
        var derslik = await _context.Derslikler
            .Include(d => d.Blok)
            .Include(d => d.Ozellikler)
            .FirstOrDefaultAsync(d => d.Id == id && d.Blok!.FakultEId == fakulteId);

        if (derslik == null)
        {
            TempData["Error"] = "Derslik bulunamadı.";
            return RedirectToAction("Derslikler");
        }

        ViewBag.Bloklar = await _context.Bloklar
            .Where(b => b.FakultEId == fakulteId)
            .ToListAsync();
        return View(derslik);
    }

    [HttpPost]
    public async Task<IActionResult> DerslikGuncelle(Derslik derslik, List<DerslikOzelligi> ozellikler)
    {
        var fakulteId = GetFakulteId();
        var mevcut = await _context.Derslikler
            .Include(d => d.Blok)
            .Include(d => d.Ozellikler)
            .FirstOrDefaultAsync(d => d.Id == derslik.Id && d.Blok!.FakultEId == fakulteId);

        if (mevcut == null)
        {
            TempData["Error"] = "Derslik bulunamadı.";
            return RedirectToAction("Derslikler");
        }

        var blok = await _context.Bloklar.FindAsync(derslik.BlokId);
        if (blok == null || blok.FakultEId != fakulteId)
        {
            ViewBag.Error = "Geçersiz blok seçimi.";
            ViewBag.Bloklar = await _context.Bloklar.Where(b => b.FakultEId == fakulteId).ToListAsync();
            return View(derslik);
        }

        if (ModelState.IsValid)
        {
            mevcut.Ad = derslik.Ad;
            mevcut.Kapasite = derslik.Kapasite;
            mevcut.BlokId = derslik.BlokId;

            // Özellikleri güncelle: önce mevcutları sil, sonra gelenleri ekle
            var mevcutOzellikler = await _context.DerslikOzellikleri
                .Where(o => o.DerslikId == mevcut.Id)
                .ToListAsync();
            if (mevcutOzellikler.Count > 0)
            {
                _context.DerslikOzellikleri.RemoveRange(mevcutOzellikler);
            }
            foreach (var ozellik in ozellikler ?? new List<DerslikOzelligi>())
            {
                _context.DerslikOzellikleri.Add(new DerslikOzellik
                {
                    DerslikId = mevcut.Id,
                    Ozellik = ozellik
                });
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = "Derslik başarıyla güncellendi.";
            return RedirectToAction("Derslikler");
        }

        ViewBag.Bloklar = await _context.Bloklar.Where(b => b.FakultEId == fakulteId).ToListAsync();
        return View(derslik);
    }

    public async Task<IActionResult> PasifDerslikler()
    {
        var fakulteId = GetFakulteId();
        var derslikler = await _context.Derslikler
            .Include(d => d.Blok)
            .Include(d => d.Ozellikler)
            .Where(d => d.Blok!.FakultEId == fakulteId && !d.Aktif)
            .ToListAsync();
        return View(derslikler);
    }

    [HttpPost]
    public async Task<IActionResult> DerslikAktifEt(int id)
    {
        var fakulteId = GetFakulteId();
        var derslik = await _context.Derslikler
            .Include(d => d.Blok)
            .FirstOrDefaultAsync(d => d.Id == id && d.Blok!.FakultEId == fakulteId);

        if (derslik == null)
        {
            TempData["Error"] = "Derslik bulunamadı.";
            return RedirectToAction("PasifDerslikler");
        }

        derslik.Aktif = true;
        _context.Derslikler.Update(derslik);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Derslik tekrar aktif edildi.";
        return RedirectToAction("PasifDerslikler");
    }

    public async Task<IActionResult> PasifOgretimElemanlari()
    {
        var fakulteId = GetFakulteId();
        var ogretimElemanlari = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .Where(o => o.Bolum!.FakultEId == fakulteId && !o.Aktif)
            .ToListAsync();
        return View(ogretimElemanlari);
    }

    [HttpPost]
    public async Task<IActionResult> OgretimElemaniAktifEt(int id)
    {
        var fakulteId = GetFakulteId();
        var ogretimElemani = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .FirstOrDefaultAsync(o => o.Id == id && o.Bolum!.FakultEId == fakulteId);

        if (ogretimElemani == null)
        {
            TempData["Error"] = "Öğretim elemanı bulunamadı.";
            return RedirectToAction("PasifOgretimElemanlari");
        }

        ogretimElemani.Aktif = true;
        _context.OgretimElemanlari.Update(ogretimElemani);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Öğretim elemanı tekrar aktif edildi.";
        return RedirectToAction("PasifOgretimElemanlari");
    }

    public async Task<IActionResult> PasifBolumler()
    {
        var fakulteId = GetFakulteId();
        var bolumler = await _context.Bolumler
            .Where(b => b.FakultEId == fakulteId && !b.Aktif)
            .ToListAsync();
        return View(bolumler);
    }

    [HttpPost]
    public async Task<IActionResult> BolumAktifEt(int id)
    {
        var fakulteId = GetFakulteId();
        var bolum = await _context.Bolumler
            .FirstOrDefaultAsync(b => b.Id == id && b.FakultEId == fakulteId);

        if (bolum == null)
        {
            TempData["Error"] = "Bölüm bulunamadı.";
            return RedirectToAction("PasifBolumler");
        }

        bolum.Aktif = true;
        _context.Bolumler.Update(bolum);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Bölüm tekrar aktif edildi.";
        return RedirectToAction("PasifBolumler");
    }

    public async Task<IActionResult> PasifDersler()
    {
        var fakulteId = GetFakulteId();
        var dersler = await _context.Dersler
            .Include(d => d.Bolum)
            .Where(d => d.Bolum!.FakultEId == fakulteId && !d.Aktif)
            .ToListAsync();
        return View(dersler);
    }

    [HttpPost]
    public async Task<IActionResult> DersAktifEt(int id)
    {
        var fakulteId = GetFakulteId();
        var ders = await _context.Dersler
            .Include(d => d.Bolum)
            .FirstOrDefaultAsync(d => d.Id == id && d.Bolum!.FakultEId == fakulteId);

        if (ders == null)
        {
            TempData["Error"] = "Ders bulunamadı.";
            return RedirectToAction("PasifDersler");
        }

        ders.Aktif = true;
        _context.Dersler.Update(ders);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Ders tekrar aktif edildi.";
        return RedirectToAction("PasifDersler");
    }
}
