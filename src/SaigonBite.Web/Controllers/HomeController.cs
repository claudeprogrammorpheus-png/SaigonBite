using Microsoft.AspNetCore.Mvc;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

public class HomeController : BaseController
{
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated != true) return View();
        if (User.IsInRole(Roles.Admin)) return RedirectToAction("Index", "Admin");
        if (User.IsInRole(Roles.KitchenStaff)) return RedirectToAction("Index", "Kitchen");
        if (User.IsInRole(Roles.Shipper)) return RedirectToAction("Index", "Delivery");
        return RedirectToAction("Hubs", "Order");
    }

    /// <summary>English / Vietnamese toggle (NFR3).</summary>
    public IActionResult Language(string lang, string? returnUrl)
    {
        Response.Cookies.Append(UiText.Cookie, lang == "vi" ? "vi" : "en",
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true });
        return LocalRedirect(string.IsNullOrEmpty(returnUrl) || !Url.IsLocalUrl(returnUrl) ? "/" : returnUrl);
    }

    public IActionResult Error() => View();
}
