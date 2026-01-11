using dersprogramolusturucu.Data;
using dersprogramolusturucu.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace dersprogramolusturucu.Controllers;

public class AccountController : Controller
{
    private readonly AppDbContext _context;

    public AccountController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public IActionResult Login()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Login(string kullaniciAdi, string sifre)
    {
        if (string.IsNullOrEmpty(kullaniciAdi) || string.IsNullOrEmpty(sifre))
        {
            ViewBag.Error = "Kullanıcı adı ve şifre gereklidir.";
            return View();
        }

        var sifreHash = HashPassword(sifre);
        var kullanici = await _context.Kullanicilar
            .Include(k => k.FakultE)
            .Include(k => k.Bolum)
            .FirstOrDefaultAsync(k => k.KullaniciAdi == kullaniciAdi && k.SifreHash == sifreHash);

        if (kullanici == null)
        {
            ViewBag.Error = "Geçersiz kullanıcı adı veya şifre.";
            return View();
        }

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, kullanici.Id.ToString()),
            new Claim(ClaimTypes.Name, kullanici.AdSoyad),
            new Claim(ClaimTypes.Role, kullanici.Rol.ToString())
        };

        if (kullanici.FakultEId.HasValue)
        {
            claims.Add(new Claim("FakultEId", kullanici.FakultEId.Value.ToString()));
        }

        if (kullanici.BolumId.HasValue)
        {
            claims.Add(new Claim("BolumId", kullanici.BolumId.Value.ToString()));
        }

        var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var authProperties = new AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
        };

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(claimsIdentity), authProperties);

        // Rol bazlı yönlendirme
        return kullanici.Rol switch
        {
            Rol.Rektor => RedirectToAction("Index", "Rektor"),
            Rol.FakulteAdmini => RedirectToAction("Index", "FakulteAdmin"),
            Rol.BolumAdmini => RedirectToAction("Index", "BolumAdmin"),
            _ => RedirectToAction("Index", "Home")
        };
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    public static string HashPassword(string password)
    {
        using var sha256 = SHA256.Create();
        var hashedBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
        return Convert.ToBase64String(hashedBytes);
    }
}
