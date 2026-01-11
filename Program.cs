using dersprogramolusturucu.Data;
using dersprogramolusturucu.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews().AddRazorRuntimeCompilation();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DersProgramiConnection"))
);

// Add authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/Login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// QuestPDF lisans ayarı
QuestPDF.Settings.License = LicenseType.Community;

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}");

// Initialize database and create default admin user
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await context.Database.EnsureCreatedAsync();
    
    // Create default rector admin if not exists
    var defaultAdmin = await context.Kullanicilar
        .FirstOrDefaultAsync(k => k.KullaniciAdi == "rektor");
    
    if (defaultAdmin == null)
    {
        var rektorAdmin = new Kullanici
        {
            AdSoyad = "Sistem Rektörü",
            Eposta = "rektor@universite.edu.tr",
            KullaniciAdi = "rektor",
            SifreHash = HashPassword("admin123"),
            Rol = Rol.Rektor
        };
        
        context.Kullanicilar.Add(rektorAdmin);
        await context.SaveChangesAsync();
    }
    
    // Initialize time slots if not exists
    if (!await context.ZamanDilimleri.AnyAsync())
    {
        var zamanDilimleri = new List<ZamanDilim>();
        var saatler = new[] { "08:00", "09:00", "10:00", "11:00", "12:00", "13:00", "14:00", "15:00", "16:00", "17:00", "18:00", "19:00", "20:00", "21:00" };
        
        for (int gun = 1; gun <= 5; gun++) // Monday to Friday
        {
            foreach (var saat in saatler)
            {
                zamanDilimleri.Add(new ZamanDilim
                {
                    Gun = (DayOfWeek)gun,
                    Baslangic = TimeOnly.Parse(saat)
                });
            }
        }
        
        context.ZamanDilimleri.AddRange(zamanDilimleri);
        await context.SaveChangesAsync();
    }
}

static string HashPassword(string password)
{
    using var sha256 = SHA256.Create();
    var hashedBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
    return Convert.ToBase64String(hashedBytes);
}

app.Run();


