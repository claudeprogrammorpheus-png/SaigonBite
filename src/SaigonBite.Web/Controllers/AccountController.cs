using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Web.Data;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

public class LoginInput
{
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}

/// <summary>Login and registration of Local Customers and Foreign Tourists (FR22–FR24, BR18).</summary>
public class AccountController : BaseController
{
    private readonly SignInManager<AppUser> _signIn;
    private readonly UserManager<AppUser> _users;
    private readonly AccountService _accounts;

    public AccountController(SignInManager<AppUser> signIn, UserManager<AppUser> users, AccountService accounts)
    {
        _signIn = signIn; _users = users; _accounts = accounts;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl) => View(new LoginInput { ReturnUrl = returnUrl });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginInput input)
    {
        var user = await _users.FindByNameAsync((input.UserName ?? "").Trim());
        if (user == null || !user.IsActive)
        {
            Error("Wrong phone/email or password, or the account is deactivated.");
            return View(input);
        }
        if (user.PendingVerificationCode != null)
            return RedirectToAction(nameof(Verify), new { id = user.Id });

        var result = await _signIn.PasswordSignInAsync(user, input.Password ?? "", isPersistent: false, lockoutOnFailure: false);
        if (!result.Succeeded)
        {
            Error("Wrong phone/email or password, or the account is deactivated.");
            return View(input);
        }
        if (!string.IsNullOrEmpty(input.ReturnUrl) && Url.IsLocalUrl(input.ReturnUrl)) return LocalRedirect(input.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        HttpContext.Session.Clear();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet] public IActionResult RegisterLocal() => View(new LocalRegistration("", "", ""));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterLocal(LocalRegistration input)
    {
        AppUser? user = null;
        return await Try(async () => user = await _accounts.RegisterLocalAsync(input),
            () => RedirectToAction(nameof(Verify), new { id = user!.Id }),
            () => View(input));
    }

    [HttpGet] public IActionResult RegisterTourist() => View(new TouristRegistration("", "", "", "", "", null, null));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterTourist(TouristRegistration input)
    {
        AppUser? user = null;
        return await Try(async () => user = await _accounts.RegisterTouristAsync(input),
            () => RedirectToAction(nameof(Verify), new { id = user!.Id }),
            () => View(input));
    }

    /// <summary>Simulated OTP (local) or email code (tourist): the code is shown on screen instead of being sent.</summary>
    [HttpGet]
    public async Task<IActionResult> Verify(string id)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null || user.PendingVerificationCode == null) return RedirectToAction(nameof(Login));
        return View(user);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(string id, string code)
    {
        if (await _accounts.VerifyAsync(id, code))
        {
            Success("Account verified. You can log in now.");
            return RedirectToAction(nameof(Login));
        }
        Error("The code is not correct.");
        return RedirectToAction(nameof(Verify), new { id });
    }

    public IActionResult AccessDenied() => View();
}
