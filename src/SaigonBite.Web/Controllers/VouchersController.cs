using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>Manage Vouchers (FR20, FR21) – supporting module of UC2. Owner: 524V0018.</summary>
[Authorize(Roles = Roles.Admin)]
public class VouchersController : BaseController
{
    private readonly VoucherService _vouchers;
    public VouchersController(VoucherService vouchers) => _vouchers = vouchers;

    public async Task<IActionResult> Index() => View(await _vouchers.ListAsync());

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        var v = id.HasValue ? await _vouchers.GetAsync(id.Value)
            : new Voucher { Type = VoucherType.Percent, ValidFrom = DateTime.Today, ValidTo = DateTime.Today.AddDays(30), IsActive = true };
        return v == null ? NotFound() : View(v);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Voucher input) =>
        await Try(() => _vouchers.SaveAsync(input), () => RedirectToAction(nameof(Index)),
            () => RedirectToAction(nameof(Edit), new { id = input.Id == 0 ? (int?)null : input.Id }), "Voucher saved.");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int id, bool active) =>
        await Try(() => _vouchers.SetActiveAsync(id, active), () => RedirectToAction(nameof(Index)), () => RedirectToAction(nameof(Index)),
            active ? "Voucher activated." : "Voucher deactivated.");
}
