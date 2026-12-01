using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Controllers;

/// <summary>Reports R1 and R2 (FR34, FR35).</summary>
[Authorize(Roles = Roles.Admin)]
public class ReportsController : BaseController
{
    private readonly ReportService _reports;
    public ReportsController(ReportService reports) => _reports = reports;

    public async Task<IActionResult> Revenue(DateTime? from, DateTime? to)
    {
        var t = to ?? DateTime.Today;
        var f = from ?? t.AddDays(-14);
        return View(await _reports.RevenueAsync(f, t));
    }

    public async Task<IActionResult> HubUtilization(DateTime? from, DateTime? to)
    {
        var t = to ?? DateTime.Today;
        var f = from ?? t.AddDays(-14);
        ViewBag.From = f;
        ViewBag.To = t;
        return View(await _reports.HubUtilizationAsync(f, t));
    }
}
