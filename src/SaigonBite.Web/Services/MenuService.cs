using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Services;

/// <summary>UC1 Manage Menu &amp; Brands (FR1–FR3, BR12). Owner: 524K0028.</summary>
public class MenuService
{
    private readonly AppDbContext _db;
    public MenuService(AppDbContext db) => _db = db;

    // ---------- Brands ----------
    public Task<List<Brand>> ListBrandsAsync() => _db.Brands.OrderBy(b => b.Name).ToListAsync();
    public Task<Brand?> GetBrandAsync(int id) => _db.Brands.FirstOrDefaultAsync(b => b.Id == id);

    public async Task<Brand> SaveBrandAsync(Brand input)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) throw new BusinessRuleException("FR1", "Brand name is required.");
        if (string.IsNullOrWhiteSpace(input.Category)) throw new BusinessRuleException("FR1", "Brand category is required.");
        string name = input.Name.Trim();
        if (await _db.Brands.AnyAsync(b => b.Id != input.Id && b.Name == name))
            throw new BusinessRuleException("FR1", $"A brand named '{name}' already exists.");

        Brand brand;
        if (input.Id == 0)
        {
            brand = new Brand();
            _db.Brands.Add(brand);
        }
        else
        {
            brand = await _db.Brands.FirstOrDefaultAsync(b => b.Id == input.Id)
                    ?? throw new BusinessRuleException("FR1", "Brand not found.");
        }
        brand.Name = name;
        brand.Category = input.Category.Trim();
        await _db.SaveChangesAsync();
        return brand;
    }

    /// <summary>Soft delete: past orders and Report R1 keep the brand.</summary>
    public async Task DeleteBrandAsync(int id)
    {
        var brand = await _db.Brands.FirstOrDefaultAsync(b => b.Id == id)
                    ?? throw new BusinessRuleException("FR1", "Brand not found.");
        brand.IsDeleted = true;
        await _db.SaveChangesAsync();
    }

    // ---------- Menu items ----------
    public Task<List<MenuItem>> ListItemsAsync(int? brandId, string? search)
    {
        var q = _db.MenuItems.Include(i => i.Brand).AsQueryable();
        if (brandId.HasValue) q = q.Where(i => i.BrandId == brandId);
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(i => i.Name.Contains(search));
        return q.OrderBy(i => i.Brand!.Name).ThenBy(i => i.Name).ToListAsync();
    }

    public Task<MenuItem?> GetItemAsync(int id) => _db.MenuItems.Include(i => i.Brand).FirstOrDefaultAsync(i => i.Id == id);

    public async Task<MenuItem> SaveItemAsync(MenuItem input)
    {
        string name = (input.Name ?? "").Trim();
        if (name.Length == 0) throw new BusinessRuleException("FR2", "Item name is required.");
        if (string.IsNullOrWhiteSpace(input.Category)) throw new BusinessRuleException("FR2", "Item category is required.");
        if (input.Price <= 0 || input.Price != Math.Floor(input.Price))
            throw new BusinessRuleException("FR2", "Price must be a whole VND amount greater than 0.");
        var brand = await _db.Brands.FirstOrDefaultAsync(b => b.Id == input.BrandId)
                    ?? throw new BusinessRuleException("FR2", "Choose an active brand.");
        if (await _db.MenuItems.AnyAsync(i => i.Id != input.Id && i.BrandId == brand.Id && i.Name == name))
            throw new BusinessRuleException("FR2", $"'{name}' already exists in {brand.Name}.");

        MenuItem item;
        if (input.Id == 0)
        {
            item = new MenuItem();
            _db.MenuItems.Add(item);
        }
        else
        {
            item = await _db.MenuItems.FirstOrDefaultAsync(i => i.Id == input.Id)
                   ?? throw new BusinessRuleException("FR2", "Menu item not found.");
        }
        item.BrandId = brand.Id;
        item.Name = name;
        item.Category = input.Category.Trim();
        item.Price = input.Price;
        item.IsAvailable = input.IsAvailable;
        await _db.SaveChangesAsync();
        return item;
    }

    /// <summary>FR3 / BR12: Unavailable items disappear from customer menus at once.</summary>
    public async Task SetAvailabilityAsync(int id, bool available)
    {
        var item = await _db.MenuItems.FirstOrDefaultAsync(i => i.Id == id)
                   ?? throw new BusinessRuleException("FR3", "Menu item not found.");
        item.IsAvailable = available;
        await _db.SaveChangesAsync();
    }

    public async Task DeleteItemAsync(int id)
    {
        var item = await _db.MenuItems.FirstOrDefaultAsync(i => i.Id == id)
                   ?? throw new BusinessRuleException("FR2", "Menu item not found.");
        item.IsDeleted = true;
        await _db.SaveChangesAsync();
    }

    /// <summary>Customer menu of a hub: Available items of brands the hub operates (BR12).</summary>
    public async Task<List<MenuItem>> MenuForHubAsync(int hubId)
    {
        var brandIds = await _db.HubBrands.Where(hb => hb.HubId == hubId).Select(hb => hb.BrandId).ToListAsync();
        return await _db.MenuItems.Include(i => i.Brand)
            .Where(i => brandIds.Contains(i.BrandId))
            .OrderBy(i => i.Brand!.Name).ThenBy(i => i.Name)
            .ToListAsync();
    }
}
