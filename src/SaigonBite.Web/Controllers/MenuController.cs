using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>UC1 Manage Menu &amp; Brands (FR1–FR3). Owner: 524K0028.</summary>
[Authorize(Roles = Roles.Admin)]
public class MenuController : BaseController
{
    private readonly MenuService _menu;
    public MenuController(MenuService menu) => _menu = menu;

    public async Task<IActionResult> Index(int? brandId, string? search)
    {
        ViewBag.Brands = await _menu.ListBrandsAsync();
        ViewBag.BrandId = brandId;
        ViewBag.Search = search;
        return View(await _menu.ListItemsAsync(brandId, search));
    }

    [HttpGet]
    public async Task<IActionResult> EditItem(int? id)
    {
        ViewBag.Brands = await _menu.ListBrandsAsync();
        var item = id.HasValue ? await _menu.GetItemAsync(id.Value) : new MenuItem { IsAvailable = true };
        return item == null ? NotFound() : View(item);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditItem(MenuItem input) =>
        await Try(() => _menu.SaveItemAsync(input), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(EditItem), new { id = input.Id == 0 ? (int?)null : input.Id }), "Menu item saved.");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Availability(int id, bool available) =>
        await Try(() => _menu.SetAvailabilityAsync(id, available), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(Index)), available ? "Item is Available." : "Item is Unavailable and hidden from ordering (BR12).");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteItem(int id) =>
        await Try(() => _menu.DeleteItemAsync(id), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(Index)), "Menu item deleted (soft delete; past orders keep it).");

    [HttpGet]
    public async Task<IActionResult> EditBrand(int? id)
    {
        var b = id.HasValue ? await _menu.GetBrandAsync(id.Value) : new Brand();
        return b == null ? NotFound() : View(b);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditBrand(Brand input) =>
        await Try(() => _menu.SaveBrandAsync(input), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(EditBrand), new { id = input.Id == 0 ? (int?)null : input.Id }), "Brand saved.");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteBrand(int id) =>
        await Try(() => _menu.DeleteBrandAsync(id), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(Index)), "Brand deleted (soft delete).");
}
