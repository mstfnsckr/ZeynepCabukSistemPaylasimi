namespace dersprogramolusturucu.Models;

public enum OgretimTuru
{
    Normal = 0, // NÖ
    Ikinci = 1, // İÖ
    Her_Ikisi = 2 // NÖ ve İÖ (Her İkisi)
}

public enum SinifSeviyesi
{
    Bir = 1,
    Iki = 2,
    Uc = 3,
    Dort = 4,
    YL = 5,  // Yüksek Lisans
    DR = 6   // Doktora
}

public enum Donem
{
    Guz = 0,
    Bahar = 1
}

public enum DerslikOzelligi
{
    AkilliTahta = 0,
    Projeksiyon = 1,
    Internet = 2,
    HDMI = 3,
    BilgisayarBaglantisi = 4
}

public enum Rol
{
    Rektor = 0,
    FakulteAdmini = 1,
    BolumAdmini = 2
}



