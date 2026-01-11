using dersprogramolusturucu.Models;
using Microsoft.EntityFrameworkCore;

namespace dersprogramolusturucu.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<FakultE> Fakulteler => Set<FakultE>();
    public DbSet<Blok> Bloklar => Set<Blok>();
    public DbSet<Derslik> Derslikler => Set<Derslik>();
    public DbSet<DerslikOzellik> DerslikOzellikleri => Set<DerslikOzellik>();
    public DbSet<Bolum> Bolumler => Set<Bolum>();
    public DbSet<OgretimElemani> OgretimElemanlari => Set<OgretimElemani>();
    public DbSet<Ders> Dersler => Set<Ders>();
    public DbSet<DersAcimi> DersAcimlari => Set<DersAcimi>();
    public DbSet<ZamanDilim> ZamanDilimleri => Set<ZamanDilim>();
    public DbSet<ProgramKaydi> ProgramKayitlari => Set<ProgramKaydi>();
    public DbSet<BolumPlanDurumu> BolumPlanDurumlari => Set<BolumPlanDurumu>();
    public DbSet<Kullanici> Kullanicilar => Set<Kullanici>();
    public DbSet<AktifDonem> AktifDonemler => Set<AktifDonem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<FakultE>()
            .HasMany(f => f.Bloklar)
            .WithOne(b => b.FakultE!)
            .HasForeignKey(b => b.FakultEId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FakultE>()
            .HasMany(f => f.Bolumler)
            .WithOne(b => b.FakultE!)
            .HasForeignKey(b => b.FakultEId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Blok>()
            .HasMany(b => b.Derslikler)
            .WithOne(d => d.Blok!)
            .HasForeignKey(d => d.BlokId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Derslik>()
            .HasMany(d => d.Ozellikler)
            .WithOne(o => o.Derslik!)
            .HasForeignKey(o => o.DerslikId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Bolum>()
            .HasMany(b => b.Dersler)
            .WithOne(d => d.Bolum!)
            .HasForeignKey(d => d.BolumId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Bolum>()
            .HasMany(b => b.OgretimElemanlari)
            .WithOne(o => o.Bolum!)
            .HasForeignKey(o => o.BolumId)
            .OnDelete(DeleteBehavior.Cascade);

        // DersAcimi -> Ders, OgretimElemani: Restrict ile cascadelari engelle
        modelBuilder.Entity<DersAcimi>()
            .HasOne(a => a.Ders)
            .WithMany()
            .HasForeignKey(a => a.DersId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DersAcimi>()
            .HasOne(a => a.OgretimElemani)
            .WithMany()
            .HasForeignKey(a => a.OgretimElemaniId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ProgramKaydi>()
            .HasIndex(p => new { p.DerslikId, p.ZamanDilimId })
            .IsUnique(false);

        modelBuilder.Entity<ProgramKaydi>()
            .HasIndex(p => new { p.DersAcimiId, p.ZamanDilimId })
            .IsUnique(true);

        // ProgramKaydi -> Derslik: Derslik silinince ProgramKaydi silinmesin (kısıtla)
        modelBuilder.Entity<ProgramKaydi>()
            .HasOne(p => p.Derslik)
            .WithMany()
            .HasForeignKey(p => p.DerslikId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ZamanDilim>()
            .HasIndex(z => new { z.Gun, z.Baslangic })
            .IsUnique();

        // Kullanici relationships
        modelBuilder.Entity<Kullanici>()
            .HasOne(k => k.FakultE)
            .WithMany()
            .HasForeignKey(k => k.FakultEId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Kullanici>()
            .HasOne(k => k.Bolum)
            .WithMany()
            .HasForeignKey(k => k.BolumId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Kullanici>()
            .HasIndex(k => k.KullaniciAdi)
            .IsUnique();

        modelBuilder.Entity<Kullanici>()
            .HasIndex(k => k.Eposta)
            .IsUnique();
    }
}


