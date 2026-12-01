using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Core.Orders;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Services;

public record HubWithLoad(Hub Hub, int ActiveOrders, decimal LoadPercent)
{
    public bool IsQuiet => HubLoad.IsQuiet(LoadPercent);
    public bool AcceptsOrders => HubLoad.AcceptsNewOrders(LoadPercent);
}

/// <summary>UC2 Manage Hubs &amp; Capacity (FR4–FR6, BR7, BR8). Owner: 524V0018.</summary>
public class HubService
{
    private static readonly OrderStatus[] ActiveForLoad = { OrderStatus.Confirmed, OrderStatus.Preparing };
    private readonly AppDbContext _db;
    public HubService(AppDbContext db) => _db = db;

    /// <summary>BR8: orders in Confirmed or Preparing ÷ kitchen capacity. A new order is not counted.</summary>
    public async Task<decimal> LoadPercentAsync(int hubId)
    {
        var hub = await _db.Hubs.FirstOrDefaultAsync(h => h.Id == hubId)
                  ?? throw new BusinessRuleException("BR8", "Hub not found.");
        int active = await _db.Orders.CountAsync(o => o.HubId == hubId && ActiveForLoad.Contains(o.Status));
        return HubLoad.Percent(active, hub.KitchenCapacity);
    }

    public async Task<List<HubWithLoad>> ListWithLoadAsync()
    {
        var hubs = await _db.Hubs.Include(h => h.HubBrands).ThenInclude(hb => hb.Brand).OrderBy(h => h.Name).ToListAsync();
        var counts = await _db.Orders.Where(o => ActiveForLoad.Contains(o.Status))
            .GroupBy(o => o.HubId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        return hubs.Select(h =>
        {
            int active = counts.GetValueOrDefault(h.Id);
            return new HubWithLoad(h, active, HubLoad.Percent(active, h.KitchenCapacity));
        }).ToList();
    }

    public Task<Hub?> GetAsync(int id) =>
        _db.Hubs.Include(h => h.HubBrands).FirstOrDefaultAsync(h => h.Id == id);

    public async Task<Hub> CreateAsync(Hub hub, IEnumerable<int> brandIds)
    {
        var ids = brandIds.Distinct().ToList();
        Validate(hub, ids);
        hub.HubBrands = ids.Select(id => new HubBrand { BrandId = id }).ToList();
        _db.Hubs.Add(hub);
        await _db.SaveChangesAsync();
        return hub;
    }

    public async Task UpdateAsync(Hub input, IEnumerable<int> brandIds)
    {
        var ids = brandIds.Distinct().ToList();
        Validate(input, ids);
        var hub = await _db.Hubs.Include(h => h.HubBrands).FirstOrDefaultAsync(h => h.Id == input.Id)
                  ?? throw new BusinessRuleException("FR4", "Hub not found.");
        hub.Name = input.Name.Trim();
        hub.Address = input.Address.Trim();
        hub.Latitude = input.Latitude;
        hub.Longitude = input.Longitude;
        hub.KitchenCapacity = input.KitchenCapacity; // load is recalculated from the new capacity automatically
        var existing = await _db.HubBrands.IgnoreQueryFilters().Where(x => x.HubId == hub.Id).ToListAsync();
        _db.HubBrands.RemoveRange(existing);
        foreach (var id in ids) _db.HubBrands.Add(new HubBrand { HubId = hub.Id, BrandId = id });
        await _db.SaveChangesAsync();
    }

    /// <summary>Soft delete; refused while the hub still has orders that are not finished (UC2 E2).</summary>
    public async Task DeleteAsync(int id)
    {
        var hub = await _db.Hubs.FirstOrDefaultAsync(h => h.Id == id)
                  ?? throw new BusinessRuleException("FR4", "Hub not found.");
        bool hasActive = await _db.Orders.AnyAsync(o => o.HubId == id && !OrderStateMachine.TerminalStates.Contains(o.Status));
        if (hasActive)
            throw new BusinessRuleException("FR4", "This hub still has active orders. Finish them before deleting the hub.");
        hub.IsDeleted = true;
        await _db.SaveChangesAsync();
    }

    private static void Validate(Hub hub, List<int> brandIds)
    {
        if (string.IsNullOrWhiteSpace(hub.Name)) throw new BusinessRuleException("FR4", "Hub name is required.");
        if (string.IsNullOrWhiteSpace(hub.Address)) throw new BusinessRuleException("FR4", "Hub address is required.");
        if (hub.KitchenCapacity < 1) throw new BusinessRuleException("BR8", "Kitchen capacity must be a whole number of at least 1.");
        if (hub.Latitude is < -90 or > 90 || hub.Longitude is < -180 or > 180)
            throw new BusinessRuleException("FR4", "Latitude or longitude is not valid.");
        if (brandIds.Count == 0) throw new BusinessRuleException("FR4", "Select at least one brand for the hub.");
    }
}
