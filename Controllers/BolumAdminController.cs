using dersprogramolusturucu.Data;
using dersprogramolusturucu.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.IO.Compression;

namespace dersprogramolusturucu.Controllers;

[Authorize(Roles = "BolumAdmini")]
public class BolumAdminController : Controller
{
    private readonly AppDbContext _context;
    private readonly ILogger<BolumAdminController> _logger;

    public BolumAdminController(AppDbContext context, ILogger<BolumAdminController> logger)
    {
        _context = context;
        _logger = logger;
    }

    // Uygunluk ölçütleri: derslik çakışması, sınıf (bolüm-seviye-öğretim türü) çakışması, hoca çakışması
    private static bool IsSlotAvailable(List<ProgramKaydi> all, int zamanId, int derslikId, DersAcimi hedef)
    {
        // 1) Derslik uygun mu?
        var derslikCakisiyor = all.Any(p => p.DerslikId == derslikId && p.ZamanDilimId == zamanId);
        if (derslikCakisiyor) return false;

        // 2) Aynı bölümde aynı sınıf seviyesi ve öğretim türü o saatte başka ders var mı?
        var bolumId = hedef.Ders!.BolumId;
        var seviye = hedef.Ders!.SinifSeviyesi;
        var ogretim = hedef.Ders!.OgretimTuru;
        // YL ve DR için öğretim türü ayrımı yok; bu seviyelerde sadece seviyeye göre çakışma kontrol edilir
        bool sinifCakisiyor;
        if (seviye == SinifSeviyesi.YL || seviye == SinifSeviyesi.DR)
        {
            sinifCakisiyor = all.Any(p =>
                p.ZamanDilimId == zamanId &&
                p.DersAcimi!.Ders!.BolumId == bolumId &&
                p.DersAcimi!.Ders!.SinifSeviyesi == seviye);
        }
        else
        {
            sinifCakisiyor = all.Any(p =>
                p.ZamanDilimId == zamanId &&
                p.DersAcimi!.Ders!.BolumId == bolumId &&
                p.DersAcimi!.Ders!.SinifSeviyesi == seviye &&
                p.DersAcimi!.Ders!.OgretimTuru == ogretim &&
                // Eğer her iki ders de seçmeli ise çakışma sayılmaz, aksi halde (biri zorunluysa) çakışır
                !(p.DersAcimi!.Ders!.Secmeli && hedef.Ders!.Secmeli));
        }
        if (sinifCakisiyor) return false;

        // 3) Hocanın o saatte başka dersi var mı?
        var hocaCakisiyor = all.Any(p => p.ZamanDilimId == zamanId && p.DersAcimi!.OgretimElemaniId == hedef.OgretimElemaniId);
        if (hocaCakisiyor) return false;

        return true;
    }

    private int GetBolumId()
    {
        var bolumIdClaim = User.FindFirst("BolumId")?.Value;
        return int.Parse(bolumIdClaim ?? "0");
    }

    public async Task<IActionResult> Index()
    {
        var bolumId = GetBolumId();
        
        // Aktif dönem kontrolü
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            TempData["Error"] = "Aktif dönem bulunamadı. Rektör tarafından dönem başlatılması gerekiyor.";
            ViewBag.AktifDonem = null;
            return View("NoActiveSemester");
        }
        
        return RedirectToAction("Teachers", new { bolumId = bolumId });
    }

    // Öğretim elemanı seçimi (fakülte ve bölüm otomatik seçili)
    public async Task<IActionResult> Teachers(int bolumId)
    {
        // Güvenlik kontrolü: sadece kendi bölümünü görebilir
        var adminBolumId = GetBolumId();
        if (bolumId != adminBolumId)
        {
            return Forbid();
        }
        
        // Aktif dönem kontrolü
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            TempData["Error"] = "Aktif dönem bulunamadı. Rektör tarafından dönem başlatılması gerekiyor.";
            return RedirectToAction("Index");
        }

        var bolum = await _context.Bolumler
            .Include(b => b.FakultE)
            .FirstOrDefaultAsync(b => b.Id == bolumId);
        if (bolum == null) return NotFound();

        // Sadece aktif dönemde ders açımı olan öğretim elemanlarını getir
        var dersAcimiOlanOgretimElemanlari = await _context.DersAcimlari
            .Include(da => da.OgretimElemani)!.ThenInclude(oe => oe!.Bolum)
            .Include(da => da.Ders)
            .Where(da => da.DonemYil == aktifDonem.DonemYil && 
                        da.Donem == aktifDonem.Donem &&
                        (da.Ders!.BolumId == bolumId || // Bu bölümün dersleri
                         (da.TransferEdildi && da.Ders!.BolumId == bolumId))) // Transfer edilmiş dersler
            .Select(da => da.OgretimElemani!)
            .Distinct()
            .ToListAsync();

        var hocalar = dersAcimiOlanOgretimElemanlari;

        // Transfer olan öğretim elemanlarının Id seti (UI'da rozet için)
        var acimlarQuery = _context.DersAcimlari
            .Include(a => a.Ders)
            .Include(a => a.OgretimElemani)!.ThenInclude(o => o!.Bolum)
            .Where(a => a.Ders!.BolumId == bolumId && a.DonemYil == aktifDonem.DonemYil && a.Donem == aktifDonem.Donem);

        var transferIds = await acimlarQuery
            .Where(a => a.TransferEdildi)
            .Select(a => a.OgretimElemaniId)
            .Distinct()
            .ToListAsync();
        ViewBag.TransferOgretimElemanIds = new HashSet<int>(transferIds);

        ViewBag.BolumId = bolumId;
        ViewBag.AktifDonem = aktifDonem;
        ViewBag.BolumAdi = bolum?.Ad;
        ViewBag.FakulteAdi = bolum?.FakultE?.Ad;
        return View(hocalar);
    }

    // Ders seçimi (öğretim elemanının ilgili dönemde açtığı dersler)
    public async Task<IActionResult> Courses(int ogretimElemaniId)
    {
        // Aktif dönem kontrolü
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            TempData["Error"] = "Aktif dönem bulunamadı. Rektör tarafından dönem başlatılması gerekiyor.";
            return RedirectToAction("Index");
        }
        
        var hoca = await _context.OgretimElemanlari
            .Include(o => o.Bolum)
            .FirstOrDefaultAsync(o => o.Id == ogretimElemaniId);

        if (hoca == null) return NotFound();

        // Güvenlik kontrolü: sadece kendi bölümünün (seçilen yıl/dönemde) ders açımı olan hocaları görebilir (transfer dahil)
        var adminBolumId = GetBolumId();
        var yetkiliMi = await _context.DersAcimlari
            .Include(a => a.Ders)
            .AnyAsync(a => a.OgretimElemaniId == ogretimElemaniId && a.Ders!.BolumId == adminBolumId && a.DonemYil == aktifDonem.DonemYil && a.Donem == aktifDonem.Donem);
        if (!yetkiliMi)
        {
            return Forbid();
        }

        // Sadece bu bölümün derslerini göster (hocanın diğer bölümlerdeki derslerini gizle)
        var dersAcimlari = await _context.DersAcimlari
            .Include(da => da.Ders)
            .Where(da => da.OgretimElemaniId == ogretimElemaniId && 
                        da.DonemYil == aktifDonem.DonemYil && 
                        da.Donem == aktifDonem.Donem &&
                        da.Ders!.BolumId == adminBolumId) // Sadece bu bölümün dersleri
            .ToListAsync();

        var acimIds = dersAcimlari.Select(a => a.Id).ToList();
        var tahsisler = await _context.ProgramKayitlari
            .Where(p => acimIds.Contains(p.DersAcimiId))
            .GroupBy(p => p.DersAcimiId)
            .Select(g => new { DersAcimiId = g.Key, Saat = g.Count() })
            .ToListAsync();
        var saatSozluk = tahsisler.ToDictionary(x => x.DersAcimiId, x => x.Saat);

        ViewBag.OgretimElemaniId = ogretimElemaniId;
        ViewBag.OgretimElemaniAdi = hoca.AdSoyad;
        ViewBag.BolumAdi = hoca.Bolum?.Ad;
        ViewBag.AktifDonem = aktifDonem;
        ViewBag.TahsisSayilari = saatSozluk;
        ViewBag.BolumId = adminBolumId;
        return View(dersAcimlari);
    }

    // Seçilen ders için planlama
    public async Task<IActionResult> Plan(int dersAcimiId)
    {
        var acim = await _context.DersAcimlari
            .Include(a => a.Ders)!.ThenInclude(d => d!.Bolum)!.ThenInclude(b => b!.FakultE)
            .Include(a => a.OgretimElemani)
            .FirstOrDefaultAsync(a => a.Id == dersAcimiId);
        if (acim == null) return NotFound();

        // Güvenlik kontrolü: sadece kendi bölümünün derslerini planlayabilir
        var adminBolumId = GetBolumId();
        if (acim.Ders!.BolumId != adminBolumId)
        {
            return Forbid();
        }

        var zamanlar = await _context.ZamanDilimleri
            .Where(z => z.Gun != DayOfWeek.Saturday && z.Gun != DayOfWeek.Sunday)
            .OrderBy(z => z.Gun).ThenBy(z => z.Baslangic)
            .ToListAsync();

        ViewBag.Zamanlar = zamanlar;
        return View(acim);
    }

    // Derslik listele: kapasite ve özellik eşleşmesi
    [HttpGet]
    public async Task<IActionResult> GetSuitableRooms(int dersAcimiId, [FromQuery] int[] secilenOzellikler = null)
    {
        var acim = await _context.DersAcimlari.Include(a => a.Ders)!.ThenInclude(d => d!.Bolum)!
            .ThenInclude(b => b!.FakultE)
            .FirstOrDefaultAsync(a => a.Id == dersAcimiId);
        if (acim == null) return NotFound();

        var fakulteId = acim.Ders!.Bolum!.FakultEId;

        var rooms = await _context.Derslikler
            .Include(d => d.Blok)
            .Include(d => d.Ozellikler)
            .Where(d => d.Blok!.FakultEId == fakulteId && d.Kapasite >= acim.Ders!.OgrenciSayisi)
            .ToListAsync();

        IEnumerable<object> uygun;

        if (secilenOzellikler != null && secilenOzellikler.Length > 0)
        {
            // Seçilen özellikler varsa, bu özelliklere sahip derslikler kontrol edilir
            var gerekenOzellikler = secilenOzellikler.Cast<DerslikOzelligi>().ToArray();
            uygun = rooms.Where(r => gerekenOzellikler.All(req => r.Ozellikler.Any(o => o.Ozellik == req)))
                .Select(r => new { r.Id, Ad = r.Ad, Blok = r.Blok!.Kod, r.Kapasite })
                .OrderBy(r => r.Blok).ThenBy(r => r.Ad)
                .ToList();
        }
        else
        {
            // Hiç özellik seçilmemişse, sadece kapasite kontrolü yapılır
            uygun = rooms
                .Select(r => new { r.Id, Ad = r.Ad, Blok = r.Blok!.Kod, r.Kapasite })
                .OrderBy(r => r.Blok).ThenBy(r => r.Ad)
                .ToList();
        }

        return Json(uygun);
    }

    // Uygunluk kontrolü: üç koşul
    [HttpGet]
    public async Task<IActionResult> GetAvailability(int dersAcimiId, int derslikId)
    {
        var acim = await _context.DersAcimlari.Include(a => a.Ders).Include(a => a.OgretimElemani).FirstOrDefaultAsync(a => a.Id == dersAcimiId);
        if (acim == null) return NotFound();

        var zamanlar = await _context.ZamanDilimleri
            .Where(z => z.Gun != DayOfWeek.Saturday && z.Gun != DayOfWeek.Sunday)
            .OrderBy(z => z.Gun).ThenBy(z => z.Baslangic)
            .ToListAsync();

        var ders = acim.Ders!;

        var dersinSinifSeviyesi = ders.SinifSeviyesi;
        var dersinOgretimTuru = ders.OgretimTuru;
        var bolumId = ders.BolumId;

        var programlar = await _context.ProgramKayitlari
            .Include(p => p.DersAcimi)!.ThenInclude(a => a!.Ders)
            .Include(p => p.DersAcimi)!.ThenInclude(a => a!.OgretimElemani)
            .Include(p => p.Derslik)!.ThenInclude(d => d!.Blok)
            .Where(p => p.DersAcimi!.DonemYil == acim.DonemYil && p.DersAcimi!.Donem == acim.Donem)
            .ToListAsync();

        var availability = zamanlar.Select(z =>
        {
            var uygun = IsSlotAvailable(programlar, z.Id, derslikId, acim);
            string? etiket = null;
            int? kayitId = null;
            if (!uygun)
            {
                var conflicts = programlar.Where(p => p.ZamanDilimId == z.Id && (
                    p.DerslikId == derslikId ||
                    p.DersAcimi!.OgretimElemaniId == acim.OgretimElemaniId ||
                    (
                        p.DersAcimi!.Ders!.BolumId == bolumId &&
                        p.DersAcimi!.Ders!.SinifSeviyesi == dersinSinifSeviyesi &&
                        (
                            // YL/DR için öğretim türünü dikkate alma (yalnızca seviyeye göre çakışır)
                            (dersinSinifSeviyesi == SinifSeviyesi.YL || dersinSinifSeviyesi == SinifSeviyesi.DR)
                            ? true
                            : p.DersAcimi!.Ders!.OgretimTuru == dersinOgretimTuru
                        ) && 
                        // Seçmeli dersler kendi aralarında çakışmaz
                        !(p.DersAcimi!.Ders!.Secmeli && acim.Ders!.Secmeli)
                    )
                ));

                var first = conflicts.FirstOrDefault();
                if (first != null)
                {
                    kayitId = first.Id;
                    var derslikAd = first.Derslik?.Ad ?? "";
                    var dersAd = first.DersAcimi?.Ders?.Ad ?? "";
                    var hocaAd = first.DersAcimi?.OgretimElemani?.AdSoyad ?? "";
                    var seviye = first.DersAcimi?.Ders?.SinifSeviyesi;
                    var ogretim = first.DersAcimi?.Ders?.OgretimTuru;
                    string sinifLabel = "";
                    if (seviye.HasValue && ogretim.HasValue)
                    {
                        if (seviye!.Value == SinifSeviyesi.YL || seviye!.Value == SinifSeviyesi.DR)
                        {
                            sinifLabel = seviye!.Value == SinifSeviyesi.YL ? "YL" : "DR";
                        }
                        else
                        {
                            var turKisa = ogretim!.Value == OgretimTuru.Normal ? "NÖ" : "İÖ";
                            sinifLabel = $"{(int)seviye!.Value}. sınıf {turKisa}";
                        }
                    }
                    etiket = string.Join(" | ", new[] { derslikAd, dersAd, hocaAd, sinifLabel }.Where(s => !string.IsNullOrWhiteSpace(s)));
                }
            }

            return new
            {
                ZamanDilimId = z.Id,
                Gun = z.Gun.ToString(),
                Saat = z.Baslangic.ToString("HH:mm"),
                Uygun = uygun,
                Etiket = etiket,
                KayitId = kayitId
            };
        });

        return Json(availability);
    }

    // Kaydet: seçilen saatleri derslik ile ilişkilendir
    [HttpPost]
    public async Task<IActionResult> SaveSelection([FromBody] SaveSelectionRequest req)
    {
        var adminBolumId = GetBolumId();
        var acim = await _context.DersAcimlari.Include(a => a.Ders).FirstOrDefaultAsync(a => a.Id == req.DersAcimiId);
        if (acim == null) return NotFound();

        // Güvenlik: yalnızca kendi bölümünün derslerine ait açımları düzenleyebilir
        if (acim.Ders?.BolumId != adminBolumId)
        {
            _logger.LogWarning("SaveSelection yetkisiz: adminBolumId={AdminBolumId}, dersBolumId={DersBolumId}, dersAcimiId={DersAcimiId}", adminBolumId, acim.Ders?.BolumId, acim.Id);
            return Json(new { success = false, message = "Yetkisiz işlem: Bu ders açımı sizin bölümünüze ait değil." });
        }

        // Mevcut kayıtları koru; sadece yeni seçilen zaman dilimleri için ekleme yap
        var mevcutKayitlar = await _context.ProgramKayitlari
            .Where(p => p.DersAcimiId == req.DersAcimiId)
            .ToListAsync();
        var mevcutZamanlar = mevcutKayitlar.Select(p => p.ZamanDilimId).ToList();

        var eklenecekler = req.ZamanDilimIds.Distinct().Except(mevcutZamanlar).ToList();

        // Teorik saat sınırı kontrolü
        var teorikSaat = acim.Ders!.TeorikSaat;
        var mevcutSayisi = mevcutKayitlar.Count;
        var kalanKapasite = Math.Max(0, teorikSaat - mevcutSayisi);
        if (kalanKapasite <= 0)
        {
            return BadRequest(new { success = false, message = "Bu ders için haftalık teorik saat sınırına ulaşıldı.", remaining = 0 });
        }
        if (eklenecekler.Count > kalanKapasite)
        {
            eklenecekler = eklenecekler.Take(kalanKapasite).ToList();
        }

        foreach (var zamanId in eklenecekler)
        {
            _context.ProgramKayitlari.Add(new ProgramKaydi
            {
                DersAcimiId = req.DersAcimiId,
                DerslikId = req.DerslikId,
                ZamanDilimId = zamanId
            });
        }

        await _context.SaveChangesAsync();
        var yeniToplam = mevcutSayisi + eklenecekler.Count;
        var yeniKalan = Math.Max(0, teorikSaat - yeniToplam);
        return Ok(new { success = true, added = eklenecekler.Count, remaining = yeniKalan });
    }

    // Bölümü tamamla
    [HttpPost]
    public async Task<IActionResult> FinalizeDepartment(int bolumId, int yil, Donem donem)
    {
        var durum = await _context.BolumPlanDurumlari.FirstOrDefaultAsync(b => b.BolumId == bolumId && b.DonemYil == yil && b.Donem == donem);
        if (durum == null)
        {
            durum = new BolumPlanDurumu { BolumId = bolumId, DonemYil = yil, Donem = donem, Tamamlandi = true };
            _context.BolumPlanDurumlari.Add(durum);
        }
        else
        {
            durum.Tamamlandi = true;
        }
        await _context.SaveChangesAsync();
        return Ok(new { success = true });
    }

    // PDF üretimi: Genel ve sınıf bazlı (NÖ/İÖ) programlar
    [HttpGet]
    public async Task<IActionResult> GenerateDepartmentPdfs(int bolumId, int yil, Donem donem)
    {
        var bolum = await _context.Bolumler.Include(b => b.FakultE).FirstOrDefaultAsync(b => b.Id == bolumId);
        if (bolum == null) return NotFound();

        var programlar = await _context.ProgramKayitlari
            .Include(p => p.DersAcimi)!.ThenInclude(a => a!.Ders)!.ThenInclude(d => d!.Bolum)
            .Include(p => p.DersAcimi)!.ThenInclude(a => a!.OgretimElemani)
            .Include(p => p.Derslik)
            .Include(p => p.ZamanDilim)
            .Where(p => p.DersAcimi!.Ders!.BolumId == bolumId && p.DersAcimi!.DonemYil == yil && p.DersAcimi!.Donem == donem)
            .AsNoTracking()
            .ToListAsync();

        var zamanlar = await _context.ZamanDilimleri
            .Where(z => z.Gun != DayOfWeek.Saturday && z.Gun != DayOfWeek.Sunday)
            .OrderBy(z => z.Baslangic).ThenBy(z => z.Gun)
            .AsNoTracking()
            .ToListAsync();

        byte[] CreateTimetablePdf(string title, IEnumerable<ProgramKaydi> items)
        {
            var days = Enum.GetValues<DayOfWeek>()
                .Where(d => d is not DayOfWeek.Saturday and not DayOfWeek.Sunday)
                .ToArray();

            var hours = zamanlar
                .GroupBy(z => z.Baslangic)
                .Select(g => g.Key)
                .OrderBy(t => t)
                .ToList();

            // hücre içerikleri: gun + saat -> birden fazla ders olabilir, satır satır yazacağız
            string CellText(DayOfWeek day, TimeOnly hour)
            {
                var cellItems = items.Where(p => p.ZamanDilim!.Gun == day && p.ZamanDilim!.Baslangic == hour)
                    .OrderBy(p => p.DersAcimi!.Ders!.SinifSeviyesi)
                    .ThenBy(p => p.DersAcimi!.Ders!.OgretimTuru)
                    .ToList();
                if (!cellItems.Any()) return string.Empty;
                var lines = cellItems.Select(p =>
                {
                    var derslik = p.Derslik!.Ad;
                    var ders = p.DersAcimi!.Ders!.Ad;
                    var hoca = p.DersAcimi!.OgretimElemani!.AdSoyad;
                    var seviyeEnum = p.DersAcimi!.Ders!.SinifSeviyesi;
                    if (seviyeEnum == SinifSeviyesi.YL || seviyeEnum == SinifSeviyesi.DR)
                    {
                        var seviyeAd = seviyeEnum == SinifSeviyesi.YL ? "YL" : "DR";
                        return $"{derslik}\n{ders}\n{hoca}\n{seviyeAd}";
                    }
                    else
                    {
                        var seviye = (int)seviyeEnum;
                        var tur = p.DersAcimi!.Ders!.OgretimTuru == OgretimTuru.Normal ? "NÖ" : "İÖ";
                        return $"{derslik}\n{ders}\n{hoca}\n{seviye}. sınıf {tur}";
                    }
                });
                return string.Join("\n\n", lines);
            }

            using var ms = new MemoryStream();
            Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Text(title).SemiBold().FontSize(16);

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(1); // Saat
                            foreach (var _ in days) cols.RelativeColumn(2); // Günler
                        });

                        // header
                        table.Header(header =>
                        {
                            header.Cell().Element(CellHeader).Text("Saat");
                            foreach (var d in days)
                                header.Cell().Element(CellHeader).Text(d.ToString());

                            static IContainer CellHeader(IContainer c) => c.Padding(4).Background("#f0f0f0").Border(1).BorderColor("#cccccc").AlignCenter().AlignMiddle();
                        });

                        foreach (var h in hours)
                        {
                            var bitisZamani = h.AddMinutes(45);
                            var saatAraligi = $"{h:HH:mm}-{bitisZamani:HH:mm}";
                            table.Cell().Element(Cell).Text(saatAraligi);
                            foreach (var d in days)
                            {
                                var txt = CellText(d, h);
                                table.Cell().Element(Cell).Text(txt);
                            }

                            static IContainer Cell(IContainer c) => c.Padding(4).Border(1).BorderColor("#cccccc");
                        }
                    });
                });
            }).GeneratePdf(ms);
            return ms.ToArray();
        }

        // Zip içi dosya adları için basit temizleyici
        static string SanitizeFileName(string input)
        {
            var invalid = System.IO.Path.GetInvalidFileNameChars();
            var cleaned = new string(input.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray());
            cleaned = cleaned.Replace('/', '-').Replace('\\', '-');
            return cleaned;
        }

        // dosyaları oluştur
        var files = new List<(string Name, byte[] Content)>();
        var genelBaslik = $"{bolum.FakultE!.Ad} {bolum.Ad} Ders Programı - {yil} {donem}";
        var genelAd = $"Bölüm Ders Programı/{SanitizeFileName(bolum.Ad)}-GENEL.pdf";
        files.Add((genelAd, CreateTimetablePdf(genelBaslik, programlar)));

        // sınıf x tür bazında
        foreach (var seviye in Enum.GetValues<SinifSeviyesi>())
        {
            // YL ve DR için sadece Normal öğretim türü kullanılır
            if (seviye == SinifSeviyesi.YL || seviye == SinifSeviyesi.DR)
            {
                var alt = programlar.Where(p => p.DersAcimi!.Ders!.SinifSeviyesi == seviye);
                var seviyeAd = seviye == SinifSeviyesi.YL ? "YL" : "DR";
                var baslik = $"{bolum.Ad} - {seviyeAd} - {yil} {donem}";
                var sinifAd = $"{SanitizeFileName(bolum.Ad)}-{seviyeAd}.pdf";
                var pathInZip = $"Sınıfların Ders Programı/{sinifAd}";
                if (alt.Any())
                {
                    files.Add((pathInZip, CreateTimetablePdf(baslik, alt)));
                }
            }
            else
            {
                // 1-4. sınıflar için NÖ ve İÖ ayrımı
                foreach (var tur in Enum.GetValues<OgretimTuru>())
                {
                    if (tur == OgretimTuru.Her_Ikisi) continue; // Her_Ikisi enum değerini atla
                    
                    var alt = programlar.Where(p => p.DersAcimi!.Ders!.SinifSeviyesi == seviye && p.DersAcimi!.Ders!.OgretimTuru == tur);
                    if (alt.Any())
                    {
                        var baslik = $"{bolum.Ad} - {(int)seviye}. sınıf {(tur == OgretimTuru.Normal ? "NÖ" : "İÖ")} - {yil} {donem}";
                        var sinifAd = $"{SanitizeFileName(bolum.Ad)}-{(int)seviye}.Sinif-{(tur == OgretimTuru.Normal ? "NO" : "IO")}.pdf";
                        var pathInZip = $"Sınıfların Ders Programı/{sinifAd}";
                        files.Add((pathInZip, CreateTimetablePdf(baslik, alt)));
                    }
                }
            }
        }

        // derslik bazında (hangi derslikte, hangi ders, hangi saatte?)
        var dersligeGoreGruplar = programlar
            .Where(p => p.Derslik != null)
            .GroupBy(p => new { p.DerslikId, DerslikAd = p.Derslik!.Ad })
            .OrderBy(g => g.Key.DerslikAd)
            .ToList();

        foreach (var grup in dersligeGoreGruplar)
        {
            var derslikAd = grup.Key.DerslikAd;
            var baslik = $"{bolum.Ad} - {derslikAd} Derslik Programı - {yil} {donem}";
            var derslikPdfAd = $"{SanitizeFileName(bolum.Ad)}-Derslik-{SanitizeFileName(derslikAd)}.pdf";
            var pathInZip = $"Derslik Programı/{derslikPdfAd}";
            files.Add((pathInZip, CreateTimetablePdf(baslik, grup)));
        }

        // öğretim elemanı bazında (hangi öğretim elemanının hangi dersi hangi saatte?)
        var ogretimElemaniGoreGruplar = programlar
            .Where(p => p.DersAcimi?.OgretimElemani != null)
            .GroupBy(p => new { 
                p.DersAcimi!.OgretimElemaniId, 
                OgretimElemaniAd = p.DersAcimi!.OgretimElemani!.AdSoyad 
            })
            .OrderBy(g => g.Key.OgretimElemaniAd)
            .ToList();

        foreach (var grup in ogretimElemaniGoreGruplar)
        {
            var ogretimElemaniAd = grup.Key.OgretimElemaniAd;
            var baslik = $"{bolum.Ad} - {ogretimElemaniAd} Ders Programı - {yil} {donem}";
            var ogretimElemaniPdfAd = $"{SanitizeFileName(bolum.Ad)}-{SanitizeFileName(ogretimElemaniAd)}.pdf";
            var pathInZip = $"Öğretim Elemanı Programı/{ogretimElemaniPdfAd}";
            files.Add((pathInZip, CreateTimetablePdf(baslik, grup)));
        }

        // zip olarak birleştir
        using var zipStream = new MemoryStream();
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, true))
        {
            foreach (var f in files)
            {
                var entry = archive.CreateEntry(f.Name, CompressionLevel.Fastest);
                using var entryStream = entry.Open();
                entryStream.Write(f.Content, 0, f.Content.Length);
            }
        }
        zipStream.Position = 0;

        var zipName = $"{bolum.Ad}-DersProgramlari-{yil}-{donem}.zip";
        return File(zipStream.ToArray(), "application/zip", zipName);
    }

    [HttpPost]
    public async Task<IActionResult> CheckAvailability(int derslikId, int zamanDilimId, int dersAcimiId)
    {
        // Check if classroom is available at this time
        var mevcutKayit = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.OgretimElemani)
            .FirstOrDefaultAsync(pk => pk.DerslikId == derslikId && pk.ZamanDilimId == zamanDilimId);

        if (mevcutKayit != null)
        {
            return Json(new { 
                available = false, 
                reason = $"Derslik dolu: {mevcutKayit.DersAcimi!.Ders!.Ad} - {mevcutKayit.DersAcimi.OgretimElemani!.AdSoyad}" 
            });
        }

        // Check if instructor is available at this time
        var dersAcimi = await _context.DersAcimlari
            .FirstOrDefaultAsync(da => da.Id == dersAcimiId);

        if (dersAcimi != null)
        {
            var hocaKayit = await _context.ProgramKayitlari
                .Include(pk => pk.DersAcimi)
                .ThenInclude(da => da!.Ders)
                .FirstOrDefaultAsync(pk => pk.DersAcimi!.OgretimElemaniId == dersAcimi.OgretimElemaniId && 
                                          pk.ZamanDilimId == zamanDilimId);

            if (hocaKayit != null)
            {
                return Json(new { 
                    available = false, 
                    reason = $"Hoca başka derste: {hocaKayit.DersAcimi!.Ders!.Ad}" 
                });
            }
        }

        return Json(new { available = true });
    }

    // Çakışma hücresinden silme işlemi (Plan.cshtml -> /BolumAdmin/DeleteReservation)
    [HttpPost]
    public async Task<IActionResult> DeleteReservation([FromBody] DeleteReservationRequest req)
    {
        var adminBolumId = GetBolumId();
        var kayit = await _context.ProgramKayitlari
            .Include(p => p.DersAcimi)!.ThenInclude(a => a!.Ders)
            .FirstOrDefaultAsync(p => p.Id == req.ProgramKaydiId);
        if (kayit == null)
        {
            return Json(new { success = false, message = "Kayıt bulunamadı." });
        }

        // Sadece kendi bölümüne ait kayıtları silebilir
        if (kayit.DersAcimi?.Ders?.BolumId != adminBolumId)
        {
            return Json(new { success = false, message = "Yetkisiz işlem: Bu kayıt sizin bölümünüze ait değil." });
        }

        _context.ProgramKayitlari.Remove(kayit);
        await _context.SaveChangesAsync();
        return Json(new { success = true });
    }

    [HttpPost]
    public async Task<IActionResult> DerslikKaldir(int dersAcimiId, int zamanDilimId)
    {
        var bolumId = GetBolumId();
        
        var kayit = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .FirstOrDefaultAsync(pk => pk.DersAcimiId == dersAcimiId && 
                                      pk.ZamanDilimId == zamanDilimId &&
                                      pk.DersAcimi!.Ders!.BolumId == bolumId);

        if (kayit == null)
        {
            return Json(new { success = false, message = "Kayıt bulunamadı." });
        }

        _context.ProgramKayitlari.Remove(kayit);
        await _context.SaveChangesAsync();

        return Json(new { success = true, message = "Derslik ataması kaldırıldı." });
    }

    [HttpPost]
    public async Task<IActionResult> PlanlamayiTamamla()
    {
        var bolumId = GetBolumId();
        var currentYear = DateTime.Now.Year;
        var currentSemester = DateTime.Now.Month >= 9 ? Donem.Guz : Donem.Bahar;

        // Check if all courses are scheduled
        var dersAcimlari = await _context.DersAcimlari
            .Include(da => da.Ders)
            .Where(da => da.Ders!.BolumId == bolumId && 
                        da.DonemYil == currentYear && 
                        da.Donem == currentSemester)
            .ToListAsync();

        var programKayitlari = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .Where(pk => pk.DersAcimi!.Ders!.BolumId == bolumId &&
                        pk.DersAcimi.DonemYil == currentYear &&
                        pk.DersAcimi.Donem == currentSemester)
            .ToListAsync();

        // Group by course offering and check if all theoretical hours are scheduled
        var eksikDersler = new List<string>();
        foreach (var dersAcimi in dersAcimlari)
        {
            var atananSaatler = programKayitlari.Count(pk => pk.DersAcimiId == dersAcimi.Id);
            if (atananSaatler < dersAcimi.Ders!.TeorikSaat)
            {
                eksikDersler.Add($"{dersAcimi.Ders.Ad} ({atananSaatler}/{dersAcimi.Ders.TeorikSaat} saat)");
            }
        }

        if (eksikDersler.Any())
        {
            return Json(new { 
                success = false, 
                message = "Tüm dersler planlanmadı. Eksik dersler: " + string.Join(", ", eksikDersler) 
            });
        }

        // Mark planning as completed
        var planDurumu = await _context.BolumPlanDurumlari
            .FirstOrDefaultAsync(bpd => bpd.BolumId == bolumId && 
                                       bpd.DonemYil == currentYear && 
                                       bpd.Donem == currentSemester);

        if (planDurumu == null)
        {
            planDurumu = new BolumPlanDurumu
            {
                BolumId = bolumId,
                DonemYil = currentYear,
                Donem = currentSemester,
                Tamamlandi = true
            };
            _context.BolumPlanDurumlari.Add(planDurumu);
        }
        else
        {
            planDurumu.Tamamlandi = true;
        }

        await _context.SaveChangesAsync();

        return Json(new { success = true, message = "Planlama başarıyla tamamlandı." });
    }

    [HttpPost]
    public async Task<IActionResult> PdfOlustur()
    {
        var bolumId = GetBolumId();
        var currentYear = DateTime.Now.Year;
        var currentSemester = DateTime.Now.Month >= 9 ? Donem.Guz : Donem.Bahar;

        var bolum = await _context.Bolumler
            .Include(b => b.FakultE)
            .FirstOrDefaultAsync(b => b.Id == bolumId);

        // Check if planning is completed
        var planDurumu = await _context.BolumPlanDurumlari
            .FirstOrDefaultAsync(bpd => bpd.BolumId == bolumId && 
                                       bpd.DonemYil == currentYear && 
                                       bpd.Donem == currentSemester);

        if (planDurumu?.Tamamlandi != true)
        {
            return Json(new { success = false, message = "Önce planlamayı tamamlamalısınız." });
        }

        // Get schedule data
        var programKayitlari = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.OgretimElemani)
            .Include(pk => pk.Derslik)
            .ThenInclude(d => d!.Blok)
            .Include(pk => pk.ZamanDilim)
            .Where(pk => pk.DersAcimi!.Ders!.BolumId == bolumId &&
                        pk.DersAcimi.DonemYil == currentYear &&
                        pk.DersAcimi.Donem == currentSemester)
            .OrderBy(pk => pk.ZamanDilim!.Gun)
            .ThenBy(pk => pk.ZamanDilim!.Baslangic)
            .ToListAsync();

        // Generate PDF
        var pdfBytes = GeneratePdf(bolum!, programKayitlari, currentYear, currentSemester);
        
        var fileName = $"{bolum!.Ad}_{currentYear}_{(currentSemester == Donem.Guz ? "Guz" : "Bahar")}_DersProgrami.pdf";
        
        return File(pdfBytes, "application/pdf", fileName);
    }

    private byte[] GeneratePdf(Bolum bolum, List<ProgramKaydi> programKayitlari, int yil, Donem donem)
    {
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(1, Unit.Centimetre);
                
                page.Header()
                    .Text($"{bolum.FakultE?.Ad} - {bolum.Ad} Ders Programı ({yil} {(donem == Donem.Guz ? "Güz" : "Bahar")} Dönemi)")
                    .SemiBold().FontSize(16).AlignCenter();

                page.Content()
                    .PaddingVertical(1, Unit.Centimetre)
                    .Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(80);
                            columns.RelativeColumn();
                            columns.RelativeColumn();
                            columns.RelativeColumn();
                            columns.RelativeColumn();
                            columns.RelativeColumn();
                        });

                        // Header
                        table.Header(header =>
                        {
                            header.Cell().Element(CellStyle).Text("Saat");
                            header.Cell().Element(CellStyle).Text("Pazartesi");
                            header.Cell().Element(CellStyle).Text("Salı");
                            header.Cell().Element(CellStyle).Text("Çarşamba");
                            header.Cell().Element(CellStyle).Text("Perşembe");
                            header.Cell().Element(CellStyle).Text("Cuma");
                        });

                        // Time slots
                        var saatler = new[] { "08:00", "09:00", "10:00", "11:00", "12:00", "13:00", "14:00", "15:00", "16:00", "17:00", "18:00", "19:00", "20:00", "21:00" };
                        
                        foreach (var saat in saatler)
                        {
                            var baslangic = TimeOnly.Parse(saat);
                            var bitis = baslangic.AddMinutes(45);
                            var saatAraligi = $"{baslangic:HH:mm}-{bitis:HH:mm}";
                            table.Cell().Element(CellStyle).Text(saatAraligi);
                            
                            for (int gun = 1; gun <= 5; gun++) // Monday to Friday
                            {
                                var kayit = programKayitlari.FirstOrDefault(pk => 
                                    pk.ZamanDilim!.Gun == (DayOfWeek)gun && 
                                    pk.ZamanDilim.Baslangic == TimeOnly.Parse(saat));
                                
                                if (kayit != null)
                                {
                                    table.Cell().Element(CellStyle).Text($"{kayit.DersAcimi!.Ders!.Ad}\n{kayit.DersAcimi.OgretimElemani!.AdSoyad}\n{kayit.Derslik!.Ad}");
                                }
                                else
                                {
                                    table.Cell().Element(CellStyle).Text("");
                                }
                            }
                        }
                    });

                page.Footer()
                    .AlignCenter()
                    .Text(x =>
                    {
                        x.Span("Oluşturulma Tarihi: ");
                        x.Span(DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
                    });
            });
        });

        return document.GeneratePdf();
    }

    private static IContainer CellStyle(IContainer container)
    {
        return container
            .Border(1)
            .BorderColor(Colors.Grey.Lighten2)
            .Padding(5)
            .AlignCenter()
            .AlignMiddle();
    }

    // API: Geçmiş dönemleri getir
    [HttpGet]
    public async Task<IActionResult> GetPreviousSemesters(int bolumId)
    {
        var bolumAdminBolumId = GetBolumId();
        if (bolumId != bolumAdminBolumId)
        {
            return Forbid();
        }

        var gecmisDonemler = await _context.AktifDonemler
            .Where(d => !d.Aktif) // Sadece bitmiş dönemler
            .OrderByDescending(d => d.DonemYil)
            .ThenByDescending(d => d.Donem)
            .Select(d => new
            {
                yil = d.DonemYil,
                donem = (int)d.Donem,
                aciklama = d.Aciklama
            })
            .ToListAsync();

        return Json(gecmisDonemler);
    }

    // API: Seçilen dönemin program detaylarını getir
    [HttpGet]
    public async Task<IActionResult> GetSemesterScheduleDetails(int bolumId, int yil, int donem)
    {
        var bolumAdminBolumId = GetBolumId();
        if (bolumId != bolumAdminBolumId)
        {
            return Forbid();
        }

        var donemEnum = (Donem)donem;

        // O dönemdeki ders açımları
        var dersAcimlari = await _context.DersAcimlari
            .Include(da => da.Ders)
            .Include(da => da.OgretimElemani)
            .Where(da => da.DonemYil == yil && da.Donem == donemEnum && da.Ders!.BolumId == bolumId)
            .ToListAsync();

        // Programlanmış dersler
        var programlanmisDersler = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .Where(pk => pk.DersAcimi!.DonemYil == yil && 
                        pk.DersAcimi!.Donem == donemEnum && 
                        pk.DersAcimi!.Ders!.BolumId == bolumId)
            .Select(pk => pk.DersAcimiId)
            .Distinct()
            .CountAsync();

        // Mevcut dönemle karşılaştırma için değişiklikleri tespit et
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        var degisiklikler = new List<string>();

        if (aktifDonem != null)
        {
            var mevcutDersAcimlari = await _context.DersAcimlari
                .Include(da => da.Ders)
                .Include(da => da.OgretimElemani)
                .Where(da => da.DonemYil == aktifDonem.DonemYil && 
                            da.Donem == aktifDonem.Donem && 
                            da.Ders!.BolumId == bolumId)
                .ToListAsync();

            // Öğretim elemanı değişikliklerini kontrol et
            foreach (var eskiAcim in dersAcimlari)
            {
                var yeniAcim = mevcutDersAcimlari.FirstOrDefault(da => 
                    da.Ders!.Ad == eskiAcim.Ders!.Ad && 
                    da.Ders!.SinifSeviyesi == eskiAcim.Ders!.SinifSeviyesi &&
                    da.Ders!.OgretimTuru == eskiAcim.Ders!.OgretimTuru);

                if (yeniAcim != null && yeniAcim.OgretimElemaniId != eskiAcim.OgretimElemaniId)
                {
                    degisiklikler.Add($"{eskiAcim.Ders!.Ad}: {eskiAcim.OgretimElemani!.AdSoyad} → {yeniAcim.OgretimElemani!.AdSoyad}");
                }
            }
        }

        var result = new
        {
            toplamDers = dersAcimlari.Count,
            programlanmisDers = programlanmisDersler,
            ogretimElemaniSayisi = dersAcimlari.Select(da => da.OgretimElemaniId).Distinct().Count(),
            degisiklikler = degisiklikler
        };

        return Json(result);
    }

    // API: Geçmiş dönem programını kopyala
    [HttpPost]
    public async Task<IActionResult> CopyPreviousSchedule([FromBody] CopyScheduleRequest request)
    {
        var bolumAdminBolumId = GetBolumId();
        if (request.BolumId != bolumAdminBolumId)
        {
            return Json(new { success = false, message = "Yetkisiz erişim" });
        }

        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null)
        {
            return Json(new { success = false, message = "Aktif dönem bulunamadı" });
        }

        try
        {
            var kaynakDonem = (Donem)request.Kaynak.Donem;

            // Kaynak dönemdeki program kayıtlarını getir
            var kaynakProgramlar = await _context.ProgramKayitlari
                .Include(pk => pk.DersAcimi)
                .ThenInclude(da => da!.Ders)
                .Include(pk => pk.DersAcimi)
                .ThenInclude(da => da!.OgretimElemani)
                .Include(pk => pk.Derslik)
                .Include(pk => pk.ZamanDilim)
                .Where(pk => pk.DersAcimi!.DonemYil == request.Kaynak.Yil && 
                            pk.DersAcimi!.Donem == kaynakDonem && 
                            pk.DersAcimi!.Ders!.BolumId == request.BolumId)
                .ToListAsync();

            if (!kaynakProgramlar.Any())
            {
                return Json(new { success = false, message = "Kaynak dönemde program bulunamadı" });
            }

            // Mevcut dönemdeki program kayıtlarını sil
            var mevcutProgramlar = await _context.ProgramKayitlari
                .Include(pk => pk.DersAcimi)
                .Where(pk => pk.DersAcimi!.DonemYil == aktifDonem.DonemYil && 
                            pk.DersAcimi!.Donem == aktifDonem.Donem && 
                            pk.DersAcimi!.Ders!.BolumId == request.BolumId)
                .ToListAsync();

            _context.ProgramKayitlari.RemoveRange(mevcutProgramlar);
            
            // Değişiklikleri hemen kaydet ki mevcut programlar silinsin
            await _context.SaveChangesAsync();

            // Mevcut dönemdeki ders açımlarını getir
            var mevcutDersAcimlari = await _context.DersAcimlari
                .Include(da => da.Ders)
                .Include(da => da.OgretimElemani)
                .Where(da => da.DonemYil == aktifDonem.DonemYil && 
                            da.Donem == aktifDonem.Donem && 
                            da.Ders!.BolumId == request.BolumId)
                .ToListAsync();

            int kopyalananSayi = 0;
            int guncellenenSayi = 0;
            var cakismalar = new List<string>();
            var basariliKopyalar = new List<ProgramKaydi>();

            // Kaynak programları mevcut döneme kopyala
            foreach (var kaynakProgram in kaynakProgramlar)
            {
                // Aynı dersi mevcut dönemde bul
                var hedefDersAcimi = mevcutDersAcimlari.FirstOrDefault(da =>
                    da.Ders!.Ad == kaynakProgram.DersAcimi!.Ders!.Ad &&
                    da.Ders!.SinifSeviyesi == kaynakProgram.DersAcimi!.Ders!.SinifSeviyesi &&
                    da.Ders!.OgretimTuru == kaynakProgram.DersAcimi!.Ders!.OgretimTuru);

                if (hedefDersAcimi != null)
                {
                    // Çakışma kontrolü yap
                    var cakismaVar = await CheckScheduleConflicts(
                        hedefDersAcimi.Id, 
                        kaynakProgram.DerslikId, 
                        kaynakProgram.ZamanDilimId, 
                        aktifDonem.DonemYil, 
                        aktifDonem.Donem);

                    if (cakismaVar.HasConflict)
                    {
                        cakismalar.Add($"{kaynakProgram.DersAcimi!.Ders!.Ad}: {cakismaVar.ConflictMessage}");
                        continue; // Bu programı kopyalama, çakışma var
                    }

                    // Öğretim elemanı değişmişse güncelleme sayacını artır
                    if (hedefDersAcimi.OgretimElemaniId != kaynakProgram.DersAcimi!.OgretimElemaniId)
                    {
                        guncellenenSayi++;
                    }

                    // Yeni program kaydı oluştur
                    var yeniProgram = new ProgramKaydi
                    {
                        DersAcimiId = hedefDersAcimi.Id,
                        DerslikId = kaynakProgram.DerslikId,
                        ZamanDilimId = kaynakProgram.ZamanDilimId
                    };

                    basariliKopyalar.Add(yeniProgram);
                    kopyalananSayi++;
                }
            }

            // Çakışması olmayan programları ekle
            _context.ProgramKayitlari.AddRange(basariliKopyalar);

            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                kopyalananSayi = kopyalananSayi,
                guncellenenSayi = guncellenenSayi,
                cakismalar = cakismalar
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Program kopyalama hatası");
            return Json(new { success = false, message = "Kopyalama sırasında hata oluştu: " + ex.Message });
        }
    }

    // Çakışma kontrolü metodu
    private async Task<ConflictResult> CheckScheduleConflicts(int dersAcimiId, int derslikId, int zamanDilimId, int donemYil, Donem donem)
    {
        var dersAcimi = await _context.DersAcimlari
            .Include(da => da.OgretimElemani)
            .Include(da => da.Ders)
            .FirstOrDefaultAsync(da => da.Id == dersAcimiId);

        if (dersAcimi == null)
        {
            return new ConflictResult { HasConflict = true, ConflictMessage = "Ders açımı bulunamadı" };
        }

        // Zaman dilimi bilgisini al
        var zamanDilim = await _context.ZamanDilimleri
            .FirstOrDefaultAsync(zd => zd.Id == zamanDilimId);

        if (zamanDilim == null)
        {
            return new ConflictResult { HasConflict = true, ConflictMessage = "Zaman dilimi bulunamadı" };
        }

        // Gün ve saat bilgisini formatla
        var gunAdi = GetGunAdi(zamanDilim.Gun);
        var saatAraligi = $"{zamanDilim.Baslangic:HH:mm}-{zamanDilim.Baslangic.AddHours(1):HH:mm}";
        var zamanBilgisi = $"{gunAdi} {saatAraligi}";

        // Derslik bilgisini al
        var derslik = await _context.Derslikler
            .Include(d => d.Blok)
            .FirstOrDefaultAsync(d => d.Id == derslikId);
        var derslikAdi = derslik != null ? $"{derslik.Blok!.Kod}-{derslik.Ad}" : "Bilinmeyen Derslik";

        // 1. Derslik çakışması kontrolü
        var derslikCakismasi = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .Where(pk => pk.DerslikId == derslikId && 
                        pk.ZamanDilimId == zamanDilimId &&
                        pk.DersAcimi!.DonemYil == donemYil &&
                        pk.DersAcimi!.Donem == donem)
            .FirstOrDefaultAsync();

        if (derslikCakismasi != null)
        {
            return new ConflictResult 
            { 
                HasConflict = true, 
                ConflictMessage = $"Derslik çakışması - {derslikAdi} dersliği {zamanBilgisi} saatinde {derslikCakismasi.DersAcimi!.Ders!.Ad} dersi tarafından kullanılıyor" 
            };
        }

        // 2. Öğretim elemanı çakışması kontrolü
        var ogretimElemaniCakismasi = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.OgretimElemani)
            .Include(pk => pk.Derslik)
            .ThenInclude(d => d!.Blok)
            .Where(pk => pk.DersAcimi!.OgretimElemaniId == dersAcimi.OgretimElemaniId && 
                        pk.ZamanDilimId == zamanDilimId &&
                        pk.DersAcimi!.DonemYil == donemYil &&
                        pk.DersAcimi!.Donem == donem)
            .FirstOrDefaultAsync();

        if (ogretimElemaniCakismasi != null)
        {
            var cakisanDerslik = $"{ogretimElemaniCakismasi.Derslik!.Blok!.Kod}-{ogretimElemaniCakismasi.Derslik!.Ad}";
            return new ConflictResult 
            { 
                HasConflict = true, 
                ConflictMessage = $"Öğretim elemanı çakışması - {dersAcimi.OgretimElemani!.AdSoyad} {zamanBilgisi} saatinde {cakisanDerslik} dersliğinde {ogretimElemaniCakismasi.DersAcimi!.Ders!.Ad} dersini veriyor" 
            };
        }

        // 3. Sınıf seviyesi çakışması kontrolü (aynı sınıf seviyesindeki dersler aynı saatte olamaz)
        var sinifCakismasi = await _context.ProgramKayitlari
            .Include(pk => pk.DersAcimi)
            .ThenInclude(da => da!.Ders)
            .Include(pk => pk.Derslik)
            .ThenInclude(d => d!.Blok)
            .Where(pk => pk.DersAcimi!.Ders!.SinifSeviyesi == dersAcimi.Ders!.SinifSeviyesi &&
                        pk.DersAcimi!.Ders!.OgretimTuru == dersAcimi.Ders!.OgretimTuru &&
                        pk.DersAcimi!.Ders!.BolumId == dersAcimi.Ders!.BolumId &&
                        pk.ZamanDilimId == zamanDilimId &&
                        pk.DersAcimi!.DonemYil == donemYil &&
                        pk.DersAcimi!.Donem == donem &&
                        // Seçmeli dersler kendi aralarında çakışmaz
                        !(pk.DersAcimi!.Ders!.Secmeli && dersAcimi.Ders!.Secmeli))
            .FirstOrDefaultAsync();

        if (sinifCakismasi != null)
        {
            var cakisanDerslik = $"{sinifCakismasi.Derslik!.Blok!.Kod}-{sinifCakismasi.Derslik!.Ad}";
            var ogretimTuru = dersAcimi.Ders!.OgretimTuru == OgretimTuru.Normal ? "NÖ" : "İÖ";
            return new ConflictResult 
            { 
                HasConflict = true, 
                ConflictMessage = $"Sınıf çakışması - {dersAcimi.Ders!.SinifSeviyesi}. sınıf {ogretimTuru} {zamanBilgisi} saatinde {cakisanDerslik} dersliğinde {sinifCakismasi.DersAcimi!.Ders!.Ad} dersinde" 
            };
        }

        return new ConflictResult { HasConflict = false, ConflictMessage = "" };
    }

    // Gün adını Türkçe olarak döndür
    private string GetGunAdi(DayOfWeek gun)
    {
        return gun switch
        {
            DayOfWeek.Monday => "Pazartesi",
            DayOfWeek.Tuesday => "Salı",
            DayOfWeek.Wednesday => "Çarşamba",
            DayOfWeek.Thursday => "Perşembe",
            DayOfWeek.Friday => "Cuma",
            DayOfWeek.Saturday => "Cumartesi",
            DayOfWeek.Sunday => "Pazar",
            _ => "Bilinmeyen Gün"
        };
    }

    [HttpGet]
    public async Task<IActionResult> GetDepartmentSchedulePartial(int bolumId)
    {
        // 1. Aktif dönemi bul
        var aktifDonem = await _context.AktifDonemler.FirstOrDefaultAsync(d => d.Aktif);
        if (aktifDonem == null) return Content("Aktif dönem bulunamadı.");

        // 2. Bölüme ve aktif döneme ait program kayıtlarını getir
        var programKayitlari = await _context.ProgramKayitlari
            .Include(p => p.DersAcimi)
                .ThenInclude(da => da.Ders)
            .Include(p => p.DersAcimi)
                .ThenInclude(da => da.OgretimElemani)
            .Include(p => p.Derslik)
            .Include(p => p.ZamanDilim)
            .Where(p => p.DersAcimi.Ders.BolumId == bolumId && 
                        p.DersAcimi.DonemYil == aktifDonem.DonemYil && 
                        p.DersAcimi.Donem == aktifDonem.Donem)
            .ToListAsync();

        // 3. Partial View'ı döndür
        return PartialView("_DepartmentSchedulePartial", programKayitlari);
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }
}

public class SaveSelectionRequest
{
    public int DersAcimiId { get; set; }
    public int DerslikId { get; set; }
    public List<int> ZamanDilimIds { get; set; } = new();
}

public class DeleteReservationRequest
{
    public int ProgramKaydiId { get; set; }
}

public class ConflictResult
{
    public bool HasConflict { get; set; }
    public string ConflictMessage { get; set; } = "";
}

public class CopyScheduleRequest
{
    public int BolumId { get; set; }
    public SemesterInfo Kaynak { get; set; } = new();
}

public class SemesterInfo
{
    public int Yil { get; set; }
    public int Donem { get; set; }
}
