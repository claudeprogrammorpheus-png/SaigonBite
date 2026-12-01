using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>UC2 Manage Hubs &amp; Capacity (FR4–FR6). Owner: 524V0018.</summary>
[Authorize(Roles = Roles.Admin)]
public class HubsController : BaseController
{
    private readonly HubService _hubs;
    private readonly MenuService _menu;
    public HubsController(HubService hubs, MenuService menu) { _hubs = hubs; _menu = menu; }

    public async Task<IActionResult> Index() => View(await _hubs.ListWithLoadAsync());

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        ViewBag.Brands = await _menu.ListBrandsAsync();
        var hub = id.HasValue ? await _hubs.GetAsync(id.Value) : new Hub { KitchenCapacity = 10, Latitude = 10.7769, Longitude = 106.7009 };
        return hub == null ? NotFound() : View(hub);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Hub input, List<int> brandIds) =>
        await Try(async () => { if (input.Id == 0) await _hubs.CreateAsync(input, brandIds); else await _hubs.UpdateAsync(input, brandIds); },
            () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(Edit), new { id = input.Id == 0 ? (int?)null : input.Id }), "Hub saved.");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id) =>
        await Try(() => _hubs.DeleteAsync(id), () => RedirectToAction(nameof(Index)), () => RedirectToAction(nameof(Index)),
            "Hub deleted (soft delete; Report R2 keeps its history).");
}
