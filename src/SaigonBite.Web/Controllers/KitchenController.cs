using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>Kitchen Staff side of the lifecycle (FR18, FR26) – UC3 supporting module "Deliveries". Owner: 523V0007.</summary>
[Authorize(Roles = Roles.KitchenStaff)]
public class KitchenController : BaseController
{
    private readonly OrderService _orders;
    private readonly HubService _hubs;
    private readonly UserManager<AppUser> _users;

    public KitchenController(OrderService orders, HubService hubs, UserManager<AppUser> users) { _orders = orders; _hubs = hubs; _users = users; }

    private async Task<int> HubIdAsync() => (await _users.GetUserAsync(User))?.HubId ?? 0;

    public async Task<IActionResult> Index()
    {
        int hubId = await HubIdAsync();
        ViewBag.Hub = await _hubs.GetAsync(hubId);
        ViewBag.Load = await _hubs.LoadPercentAsync(hubId);
        return View(await _orders.KitchenBoardAsync(hubId));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int id, OrderStatus to, string? reason)
    {
        int hubId = await HubIdAsync();
        return await Try(() => _orders.ChangeStatusAsync(id, to, User.Id(), ActorRole.KitchenStaff, hubId, reason),
            () => RedirectToAction(nameof(Index)), () => RedirectToAction(nameof(Index)),
            $"Order #{id} moved to {UiText.StatusText(to)}.");
    }
}
