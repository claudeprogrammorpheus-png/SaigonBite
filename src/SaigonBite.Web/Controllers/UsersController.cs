using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>Manage User Accounts (FR25) – supporting module of UC1. Owner: 524K0028.</summary>
[Authorize(Roles = Roles.Admin)]
public class UsersController : BaseController
{
    private readonly AccountService _accounts;
    private readonly HubService _hubs;
    public UsersController(AccountService accounts, HubService hubs) { _accounts = accounts; _hubs = hubs; }

    public async Task<IActionResult> Index()
    {
        ViewBag.Hubs = await _hubs.ListWithLoadAsync();
        return View(await _accounts.ListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string fullName, string email, string password, AccountType type, int? hubId) =>
        await Try(() => _accounts.CreateStaffAsync(new StaffAccount(fullName, email, password, type, hubId)),
            () => RedirectToAction(nameof(Index)), () => RedirectToAction(nameof(Index)), "Staff account created.");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(string id, string fullName, int? hubId) =>
        await Try(() => _accounts.UpdateAsync(id, fullName, hubId), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(Index)), "Account updated.");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(string id, bool active) =>
        await Try(() => _accounts.SetActiveAsync(id, active, User.Id()), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(Index)), active ? "Account activated." : "Account deactivated.");
}
