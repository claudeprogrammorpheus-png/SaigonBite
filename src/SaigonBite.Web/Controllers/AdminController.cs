using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>Admin dashboard, settings (rain flag, demo clock) and admin cancellation of Confirmed orders.</summary>
[Authorize(Roles = Roles.Admin)]
public class AdminController : BaseController
{
    private readonly HubService _hubs;
    private readonly SettingsService _settings;
    private readonly OrderService _orders;
    private readonly ReportService _reports;

    public AdminController(HubService hubs, SettingsService settings, OrderService orders, ReportService reports)
    {
        _hubs = hubs; _settings = settings; _orders = orders; _reports = reports;
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.Settings = await _settings.GetAsync();
        ViewBag.Confirmed = await _orders.ConfirmedOrdersAsync();
        var today = DateTime.Today;
        ViewBag.Revenue = await _reports.RevenueAsync(today.AddDays(-14), today);
        return View(await _hubs.ListWithLoadAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetRain(bool on)
    {
        await _settings.SetHeavyRainAsync(on);
        Success(on ? "Heavy-rain flag is ON: new orders get +10,000 (BR5)." : "Heavy-rain flag is OFF.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetClock(DateTime? simulatedNow, bool reset = false)
    {
        await _settings.SetSimulatedNowAsync(reset ? null : simulatedNow);
        Success(reset || simulatedNow == null ? "Clock uses real Vietnam time." : $"Demo clock set to {simulatedNow:dd/MM/yyyy HH:mm}.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelOrder(int id) =>
        await Try(() => _orders.ChangeStatusAsync(id, OrderStatus.Cancelled, User.Id(), ActorRole.Admin),
            () => RedirectToAction(nameof(Index)), () => RedirectToAction(nameof(Index)), $"Order #{id} cancelled by Admin.");
}
