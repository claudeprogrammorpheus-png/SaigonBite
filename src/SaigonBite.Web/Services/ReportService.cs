using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Services;

public record RevenueRow(string Label, int Orders, decimal Amount);

public record RevenueReport(DateTime From, DateTime To, int OrderCount, decimal TotalRevenue,
                            List<RevenueRow> ByCategory, List<RevenueRow> ByBrand, List<RevenueRow> ByPaymentMethod);

public record HubUtilizationRow(string Hub, int Capacity, int OrdersHandled, double? AvgPrepMinutes,
                                decimal CurrentLoadPercent, int QuietDiscounts);

/// <summary>Reports R1 and R2 (FR34, FR35). R1 owner: 524K0028, R2 owner: 524V0018.</summary>
public class ReportService
{
    private static readonly OrderStatus[] Excluded = { OrderStatus.Cancelled, OrderStatus.Failed };
    private readonly AppDbContext _db;
    private readonly HubService _hubs;

    public ReportService(AppDbContext db, HubService hubs) { _db = db; _hubs = hubs; }

    /// <summary>
    /// R1 Revenue for a date range. Cancelled and Failed orders are excluded. Revenue by payment method uses the
    /// order total; revenue by brand category and by brand uses item sales (price × quantity) of the lines.
    /// </summary>
    public async Task<RevenueReport> RevenueAsync(DateTime from, DateTime to)
    {
        var start = from.Date;
        var end = to.Date.AddDays(1);
        // Amounts are aggregated in memory: SQLite cannot sum decimals server-side.
        var orders = await _db.Orders.IgnoreQueryFilters().Include(o => o.Lines).ThenInclude(l => l.MenuItem!).ThenInclude(m => m.Brand)
            .Where(o => o.PlacedAt >= start && o.PlacedAt < end && !Excluded.Contains(o.Status))
            .AsNoTracking().ToListAsync();

        var lines = orders.SelectMany(o => o.Lines.Select(l => new { o.Id, l, Brand = l.MenuItem?.Brand })).ToList();
        var byCategory = lines.GroupBy(x => x.Brand?.Category ?? "Other")
            .Select(g => new RevenueRow(g.Key, g.Select(x => x.Id).Distinct().Count(), g.Sum(x => x.l.UnitPrice * x.l.Quantity)))
            .OrderByDescending(r => r.Amount).ToList();
        var byBrand = lines.GroupBy(x => x.Brand?.Name ?? "Other")
            .Select(g => new RevenueRow(g.Key, g.Select(x => x.Id).Distinct().Count(), g.Sum(x => x.l.UnitPrice * x.l.Quantity)))
            .OrderByDescending(r => r.Amount).ToList();
        var byMethod = orders.GroupBy(o => o.PaymentMethod)
            .Select(g => new RevenueRow(g.Key, g.Count(), g.Sum(o => o.Total)))
            .OrderByDescending(r => r.Amount).ToList();

        return new RevenueReport(start, to.Date, orders.Count, orders.Sum(o => o.Total), byCategory, byBrand, byMethod);
    }

    /// <summary>
    /// R2 Hub Utilization: orders handled (confirmed by the kitchen), average preparation time (Confirmed → Ready),
    /// current load %, and Quiet Kitchen discounts granted in the period.
    /// </summary>
    public async Task<List<HubUtilizationRow>> HubUtilizationAsync(DateTime from, DateTime to)
    {
        var start = from.Date;
        var end = to.Date.AddDays(1);
        var hubs = await _hubs.ListWithLoadAsync();
        var orders = await _db.Orders.Include(o => o.History)
            .Where(o => o.PlacedAt >= start && o.PlacedAt < end).AsNoTracking().ToListAsync();

        var rows = new List<HubUtilizationRow>();
        foreach (var h in hubs)
        {
            var mine = orders.Where(o => o.HubId == h.Hub.Id).ToList();
            var handled = mine.Where(o => o.History.Any(x => x.ToStatus == OrderStatus.Confirmed)).ToList();
            var prep = handled
                .Select(o => new
                {
                    C = o.History.FirstOrDefault(x => x.ToStatus == OrderStatus.Confirmed)?.ChangedAt,
                    R = o.History.FirstOrDefault(x => x.ToStatus == OrderStatus.Ready)?.ChangedAt
                })
                .Where(x => x.C.HasValue && x.R.HasValue)
                .Select(x => (x.R!.Value - x.C!.Value).TotalMinutes).ToList();
            rows.Add(new HubUtilizationRow(h.Hub.Name, h.Hub.KitchenCapacity, handled.Count,
                prep.Count > 0 ? Math.Round(prep.Average(), 1) : null,
                h.LoadPercent, mine.Count(o => o.QuietDiscount > 0)));
        }
        return rows;
    }
}
