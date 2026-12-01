using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

public class MenuPageModel
{
    public HubWithLoad Hub { get; set; } = default!;
    public List<MenuItem> Items { get; set; } = new();
    public Cart Cart { get; set; } = new();
    public Dictionary<int, MenuItem> CartItems { get; set; } = new();
}

public class CheckoutModel
{
    public Quote? Quote { get; set; }
    public string? ErrorMessage { get; set; }
    public Cart Cart { get; set; } = new();
    public string LocationKey { get; set; } = "nguyenhue";
    public string? VoucherCode { get; set; }
    public string? CustomAddress { get; set; }
    public double? CustomLat { get; set; }
    public double? CustomLng { get; set; }
}

/// <summary>UC3 Place and Manage Orders – customer side (FR7–FR19, FR31–FR33). Owner: 523V0007.</summary>
[Authorize(Roles = Roles.Customer)]
public class OrderController : BaseController
{
    private readonly OrderService _orders;
    private readonly HubService _hubs;
    private readonly MenuService _menu;
    private readonly UserManager<AppUser> _users;

    public OrderController(OrderService orders, HubService hubs, MenuService menu, UserManager<AppUser> users)
    {
        _orders = orders; _hubs = hubs; _menu = menu; _users = users;
    }

    private async Task<CustomerGroup> GroupAsync()
    {
        var u = await _users.GetUserAsync(User);
        return u?.CustomerGroup ?? throw new BusinessRuleException("FR36", "Only customers can order.");
    }

    // ---------- choose hub and browse menu ----------
    public async Task<IActionResult> Hubs() => View(await _hubs.ListWithLoadAsync());

    public async Task<IActionResult> Menu(int id)
    {
        var hubs = await _hubs.ListWithLoadAsync();
        var hub = hubs.FirstOrDefault(h => h.Hub.Id == id);
        if (hub == null) return RedirectToAction(nameof(Hubs));
        var cart = HttpContext.Session.GetCart();
        if (cart.HubId != id && cart.Lines.Count == 0) { cart.HubId = id; HttpContext.Session.SaveCart(cart); }
        var items = await _menu.MenuForHubAsync(id);
        return View(new MenuPageModel { Hub = hub, Items = items, Cart = cart, CartItems = items.ToDictionary(i => i.Id) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult AddToCart(int hubId, int menuItemId)
    {
        var cart = HttpContext.Session.GetCart();
        if (cart.HubId != hubId) cart = new Cart { HubId = hubId }; // one hub per order (FR7)
        cart.Lines[menuItemId] = cart.Lines.GetValueOrDefault(menuItemId) + 1;
        HttpContext.Session.SaveCart(cart);
        return RedirectToAction(nameof(Menu), new { id = hubId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult UpdateCart(int menuItemId, int quantity)
    {
        var cart = HttpContext.Session.GetCart();
        if (quantity <= 0) cart.Lines.Remove(menuItemId); else cart.Lines[menuItemId] = quantity;
        HttpContext.Session.SaveCart(cart);
        return RedirectToAction(nameof(Menu), new { id = cart.HubId });
    }

    // ---------- checkout: price breakdown and payment buttons ----------
    [HttpGet]
    public async Task<IActionResult> Checkout(string? locationKey, string? voucherCode, string? customAddress, double? customLat, double? customLng)
    {
        var cart = HttpContext.Session.GetCart();
        if (cart.HubId == null || cart.Lines.Count == 0) return RedirectToAction(nameof(Hubs));
        var model = new CheckoutModel
        {
            Cart = cart,
            LocationKey = locationKey ?? cart.LocationKey ?? "nguyenhue",
            VoucherCode = voucherCode ?? cart.VoucherCode,
            CustomAddress = customAddress, CustomLat = customLat, CustomLng = customLng
        };
        cart.LocationKey = model.LocationKey;
        cart.VoucherCode = model.VoucherCode;
        HttpContext.Session.SaveCart(cart);
        try
        {
            model.Quote = await _orders.QuoteAsync(await GroupAsync(), cart.HubId.Value, cart.ToLines(), Point(model), model.VoucherCode);
        }
        catch (BusinessRuleException ex)
        {
            model.ErrorMessage = $"[{ex.RuleCode}] {ex.Message}";
        }
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Place(string paymentMethod, string locationKey, string? voucherCode, string? customAddress, double? customLat, double? customLng)
    {
        var cart = HttpContext.Session.GetCart();
        if (cart.HubId == null) return RedirectToAction(nameof(Hubs));
        var m = new CheckoutModel { LocationKey = locationKey, CustomAddress = customAddress, CustomLat = customLat, CustomLng = customLng };
        Order? order = null;
        return await Try(async () =>
            {
                order = await _orders.PlaceOrderAsync(User.Id(), await GroupAsync(), cart.HubId.Value, cart.ToLines(), Point(m), voucherCode, paymentMethod);
                HttpContext.Session.ClearCart();
            },
            () => RedirectToAction(nameof(Track), new { id = order!.Id }),
            () => RedirectToAction(nameof(Checkout), new { locationKey, voucherCode, customAddress, customLat, customLng }),
            "Order placed.");
    }

    private static DeliveryPoint Point(CheckoutModel m)
    {
        if (m.LocationKey == "custom" && m.CustomLat.HasValue && m.CustomLng.HasValue)
            return new DeliveryPoint(string.IsNullOrWhiteSpace(m.CustomAddress) ? "Custom location" : m.CustomAddress!, m.CustomLat.Value, m.CustomLng.Value);
        var loc = DeliveryLocations.Find(m.LocationKey) ?? DeliveryLocations.All[0];
        return new DeliveryPoint(loc.Address, loc.Latitude, loc.Longitude);
    }

    // ---------- track, history, edit, cancel ----------
    public async Task<IActionResult> MyOrders() => View(await _orders.CustomerOrdersAsync(User.Id()));

    public async Task<IActionResult> Track(int id)
    {
        var order = await _orders.LoadOrderAsync(id);
        if (order.CustomerId != User.Id()) return Forbid();
        return View(order);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var order = await _orders.LoadOrderAsync(id);
        if (order.CustomerId != User.Id()) return Forbid();
        ViewBag.Menu = await _menu.MenuForHubAsync(order.HubId);
        return View(order);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Dictionary<int, int> quantities)
    {
        var lines = quantities.Where(kv => kv.Value > 0).Select(kv => new CartLine(kv.Key, kv.Value)).ToList();
        return await Try(() => _orders.EditItemsAsync(id, User.Id(), lines),
            () => RedirectToAction(nameof(Track), new { id }),
            () => RedirectToAction(nameof(Edit), new { id }),
            "Items updated. The price was recalculated with the snapshot taken at placement (BR17).");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id) =>
        await Try(() => _orders.ChangeStatusAsync(id, OrderStatus.Cancelled, User.Id(), ActorRole.Customer),
            () => RedirectToAction(nameof(Track), new { id }),
            () => RedirectToAction(nameof(Track), new { id }),
            "Order cancelled. Online payments are refunded in full (simulated).");
}
