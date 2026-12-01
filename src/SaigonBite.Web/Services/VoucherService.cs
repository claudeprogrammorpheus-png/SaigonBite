using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Services;

/// <summary>Manage Vouchers (FR20, FR21, BR9) – supporting module of UC2. Owner: 524V0018.</summary>
public class VoucherService
{
    private readonly AppDbContext _db;
    public VoucherService(AppDbContext db) => _db = db;

    public Task<List<Voucher>> ListAsync() => _db.Vouchers.OrderByDescending(v => v.IsActive).ThenBy(v => v.Code).ToListAsync();
    public Task<Voucher?> GetAsync(int id) => _db.Vouchers.FirstOrDefaultAsync(v => v.Id == id);

    public Task<Voucher?> FindByCodeAsync(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return Task.FromResult<Voucher?>(null);
        string c = code.Trim().ToUpperInvariant();
        return _db.Vouchers.FirstOrDefaultAsync(v => v.Code == c);
    }

    public async Task<Voucher> SaveAsync(Voucher input)
    {
        string code = (input.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) throw new BusinessRuleException("FR20", "Voucher code is required.");
        if (input.Value <= 0) throw new BusinessRuleException("FR20", "Voucher value must be greater than 0.");
        if (input.Type == VoucherType.Percent && input.Value > 100) throw new BusinessRuleException("FR20", "A percentage cannot exceed 100.");
        if (input.MaxDiscount is <= 0) throw new BusinessRuleException("FR20", "Maximum discount must be greater than 0 or empty.");
        if (input.MinSubtotal < 0) throw new BusinessRuleException("FR20", "Minimum subtotal cannot be negative.");
        if (input.ValidTo.Date < input.ValidFrom.Date) throw new BusinessRuleException("FR20", "Valid-to date must be on or after valid-from.");
        if (await _db.Vouchers.AnyAsync(v => v.Id != input.Id && v.Code == code))
            throw new BusinessRuleException("FR20", $"Voucher code {code} already exists.");

        Voucher v;
        if (input.Id == 0) { v = new Voucher(); _db.Vouchers.Add(v); }
        else v = await _db.Vouchers.FirstOrDefaultAsync(x => x.Id == input.Id) ?? throw new BusinessRuleException("FR20", "Voucher not found.");

        v.Code = code;
        v.Type = input.Type;
        v.Value = input.Value;
        v.MaxDiscount = input.Type == VoucherType.Percent ? input.MaxDiscount : null;
        v.MinSubtotal = input.MinSubtotal;
        v.ValidFrom = input.ValidFrom.Date;
        v.ValidTo = input.ValidTo.Date;
        v.IsActive = input.IsActive;
        await _db.SaveChangesAsync();
        return v;
    }

    /// <summary>Vouchers are deactivated, never deleted, because orders reference them.</summary>
    public async Task SetActiveAsync(int id, bool active)
    {
        var v = await _db.Vouchers.FirstOrDefaultAsync(x => x.Id == id) ?? throw new BusinessRuleException("FR20", "Voucher not found.");
        v.IsActive = active;
        await _db.SaveChangesAsync();
    }
}
