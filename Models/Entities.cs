using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace dersprogramolusturucu.Models;

public class FakultE
{
    public int Id { get; set; }
    [Required, MaxLength(200)]
    public string Ad { get; set; } = string.Empty;
    public bool Aktif { get; set; } = true;
    public ICollection<Blok> Bloklar { get; set; } = new List<Blok>();
    public ICollection<Bolum> Bolumler { get; set; } = new List<Bolum>();
}

public class Blok
{
    public int Id { get; set; }
    [Required, MaxLength(50)]
    public string Kod { get; set; } = string.Empty; // A, B, C

    public int FakultEId { get; set; }
    public FakultE? FakultE { get; set; }

    public ICollection<Derslik> Derslikler { get; set; } = new List<Derslik>();
}

public class Derslik
{
    public int Id { get; set; }
    [Required, MaxLength(50)]
    public string Ad { get; set; } = string.Empty; // A-101, B-25
    public int Kapasite { get; set; }

    public int BlokId { get; set; }
    public Blok? Blok { get; set; }

    public bool Aktif { get; set; } = true;

    public ICollection<DerslikOzellik> Ozellikler { get; set; } = new List<DerslikOzellik>();
}

public class DerslikOzellik
{
    public int Id { get; set; }
    public DerslikOzelligi Ozellik { get; set; }

    public int DerslikId { get; set; }
    public Derslik? Derslik { get; set; }
}

public class Bolum
{
    public int Id { get; set; }
    [Required, MaxLength(200)]
    public string Ad { get; set; } = string.Empty;

    public int FakultEId { get; set; }
    public FakultE? FakultE { get; set; }

    public bool Aktif { get; set; } = true;

    public ICollection<Ders> Dersler { get; set; } = new List<Ders>();
    public ICollection<OgretimElemani> OgretimElemanlari { get; set; } = new List<OgretimElemani>();
}

public class OgretimElemani
{
    public int Id { get; set; }
    [Required, MaxLength(200)]
    public string AdSoyad { get; set; } = string.Empty;

    public int BolumId { get; set; }
    public Bolum? Bolum { get; set; }

    public bool Aktif { get; set; } = true;
}

public class Ders
{
    public int Id { get; set; }
    [Required, MaxLength(200)]
    public string Ad { get; set; } = string.Empty;
    public int Kredi { get; set; }
    public int TeorikSaat { get; set; } // haftalik ders sayisi
    public int OgrenciSayisi { get; set; }

    public SinifSeviyesi SinifSeviyesi { get; set; }
    public OgretimTuru OgretimTuru { get; set; }
    public bool Secmeli { get; set; } = false; // Varsayılan: Zorunlu

    public int BolumId { get; set; }
    public Bolum? Bolum { get; set; }

    public bool Aktif { get; set; } = true;
}

public class DersAcimi
{
    public int Id { get; set; }
    public int DersId { get; set; }
    public Ders? Ders { get; set; }

    public int OgretimElemaniId { get; set; }
    public OgretimElemani? OgretimElemani { get; set; }

    public int DonemYil { get; set; } // 2025
    public Donem Donem { get; set; } // Guz/Bahar
    
    // Transfer özellikleri
    public bool TransferEdildi { get; set; } = false;
    public int? AsalFakulteId { get; set; } // Öğretim elemanının asıl fakültesi
    public FakultE? AsalFakulte { get; set; }
}

public class ZamanDilim
{
    public int Id { get; set; }
    public DayOfWeek Gun { get; set; }
    public TimeOnly Baslangic { get; set; } // 08:00, 09:00 ... 21:00
}

public class ProgramKaydi
{
    public int Id { get; set; }

    public int DersAcimiId { get; set; }
    public DersAcimi? DersAcimi { get; set; }

    public int DerslikId { get; set; }
    public Derslik? Derslik { get; set; }

    public int ZamanDilimId { get; set; }
    public ZamanDilim? ZamanDilim { get; set; }
}

public class BolumPlanDurumu
{
    public int Id { get; set; }
    public int BolumId { get; set; }
    public Bolum? Bolum { get; set; }
    public int DonemYil { get; set; }
    public Donem Donem { get; set; }
    public bool Tamamlandi { get; set; }
}

public class AktifDonem
{
    public int Id { get; set; }
    public int DonemYil { get; set; } // 2025
    public Donem Donem { get; set; } // Guz/Bahar
    public bool Aktif { get; set; } = true;
    public DateTime BaslangicTarihi { get; set; }
    public DateTime? BitisTarihi { get; set; }
    public string Aciklama { get; set; } = string.Empty; // "2025 Güz Dönemi"
}

public class Kullanici
{
    public int Id { get; set; }
    [Required, MaxLength(200)]
    public string AdSoyad { get; set; } = string.Empty;
    [Required, MaxLength(100)]
    public string Eposta { get; set; } = string.Empty;
    [Required, MaxLength(50)]
    public string KullaniciAdi { get; set; } = string.Empty;
    [Required, MaxLength(255)]
    public string SifreHash { get; set; } = string.Empty;
    public Rol Rol { get; set; }
    
    // FakulteAdmini için
    public int? FakultEId { get; set; }
    public FakultE? FakultE { get; set; }
    
    // BolumAdmini için
    public int? BolumId { get; set; }
    public Bolum? Bolum { get; set; }
}
