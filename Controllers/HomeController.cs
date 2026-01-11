using Microsoft.AspNetCore.Mvc;

namespace dersprogramolusturucu.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        return RedirectToAction("Login", "Account");
    }
}



