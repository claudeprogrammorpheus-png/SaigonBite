using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>Shipper side: accept Ready orders, deliver, confirm cash, report failure (FR27–FR29, BR14).</summary>
[Authorize(Roles = Roles.Shipper)]
public class DeliveryController : BaseController
{
    private readonly OrderService _orders;
    public DeliveryController(OrderService orders) => _orders = orders;

    public async Task<IActionResult> Index()
    {
        ViewBag.Mine = await _orders.ShipperOrdersAsync(User.Id());
        return View(await _orders.ReadyForPickupAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int id, OrderStatus to, bool cashConfirmed = false, string? reason = null) =>
        await Try(() => _orders.ChangeStatusAsync(id, to, User.Id(), ActorRole.Shipper, reason: reason, cashConfirmed: cashConfirmed),
            () => RedirectToAction(nameof(Index)), () => RedirectToAction(nameof(Index)),
            $"Order #{id} moved to {UiText.StatusText(to)}.");
}
