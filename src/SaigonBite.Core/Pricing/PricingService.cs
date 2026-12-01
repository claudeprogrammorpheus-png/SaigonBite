using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;

namespace SaigonBite.Core.Pricing;

public record PricingLine(decimal UnitPrice, int Quantity);

/// <summary>Voucher data the pricing rules need (BR9).</summary>
public record VoucherTerms(string Code, VoucherType Type, decimal Value, decimal? MaxDiscount, decimal MinSubtotal,
                           DateTime ValidFrom, DateTime ValidTo, bool IsActive)
{
    public static VoucherTerms From(Voucher v) =>
        new(v.Code, v.Type, v.Value, v.MaxDiscount, v.MinSubtotal, v.ValidFrom, v.ValidTo, v.IsActive);
}

/// <summary>Everything the price depends on. Edits reuse the stored snapshot values (BR17).</summary>
public record PricingInput(
    IReadOnlyList<PricingLine> Lines,
    decimal HubLoadPercent,
    decimal DistanceKm,
    DateTime PlacedAt,
    bool HeavyRain,
    VoucherTerms? Voucher = null);

public record PriceBreakdown(
    decimal Subtotal,        // S
    decimal QuietDiscount,   // Q
    decimal VoucherDiscount, // V
    decimal FoodTotal,       // F = S - Q - V
    decimal DeliveryFee,     // D
    decimal RushFee,         // R
    decimal RainFee,         // R2
    decimal RawTotal,        // F + D + R + R2
    decimal Total,           // rounded once to the nearest 1,000 (BR11)
    bool FreeDelivery,
    string? VoucherMessage);

public interface IPricingService
{
    /// <summary>Validates BR1, BR2 and BR12 and calculates the total in the BR10 order.</summary>
    PriceBreakdown Calculate(PricingInput input);
}

/// <summary>
/// All pricing rules BR1–BR12 live here (business layer). Pure: no database, no UI, so it is fast (NFR1)
/// and easy to unit-test with EP/BVA (NFR7). Owner: 523V0007.
/// </summary>
public class PricingService : IPricingService
{
    public const decimal MinimumSubtotal = 50_000m;     // BR1
    public const decimal MaxDistanceKm = 8.0m;          // BR2
    public const decimal FreeDeliveryFrom = 300_000m;   // BR6
    public const decimal QuietDiscountRate = 0.10m;     // BR7
    public const decimal RushRate = 0.20m;              // BR4
    public const decimal RainSurcharge = 10_000m;       // BR5
    public const int MinQuantity = 1, MaxQuantity = 20; // BR12
    public const int MinLines = 1, MaxLines = 30;       // BR12

    private static readonly (TimeSpan Start, TimeSpan End)[] RushWindows =
    {
        (new TimeSpan(11, 0, 0), new TimeSpan(13, 0, 0)),  // [11:00, 13:00)
        (new TimeSpan(17, 30, 0), new TimeSpan(19, 30, 0)) // [17:30, 19:30)
    };

    public PriceBreakdown Calculate(PricingInput input)
    {
        ValidateLines(input.Lines);                                                     // BR12
        if (input.DistanceKm > MaxDistanceKm)                                           // BR2
            throw new BusinessRuleException("BR2", $"Delivery distance {input.DistanceKm:0.##} km is outside the 8.0 km coverage.");

        // (1) S = sum of price × quantity
        decimal s = input.Lines.Sum(l => l.UnitPrice * l.Quantity);
        if (s < MinimumSubtotal)                                                        // BR1
            throw new BusinessRuleException("BR1", $"The item subtotal must be at least {MinimumSubtotal:#,0} VND.");

        // (2) Q per BR7
        decimal q = HubLoad.IsQuiet(input.HubLoadPercent) ? s * QuietDiscountRate : 0m;

        // (3) V per BR9
        var (v, voucherMessage) = VoucherDiscount(input.Voucher, s, q, input.PlacedAt);

        // (4) F = S - Q - V
        decimal f = s - q - v;

        // (5) D per BR3, waived per BR6
        bool free = s >= FreeDeliveryFrom;
        decimal d = free ? 0m : DeliveryFee(input.DistanceKm);

        // (6) R per BR4, only if D is not waived
        decimal r = !free && IsRushHour(input.PlacedAt) ? d * RushRate : 0m;

        // (7) R2 per BR5 (applies even with free delivery)
        decimal r2 = input.HeavyRain ? RainSurcharge : 0m;

        // (8) raw total, (9) round once per BR11
        decimal raw = f + d + r + r2;
        decimal total = RoundToThousand(raw);

        return new PriceBreakdown(s, q, v, f, d, r, r2, raw, total, free, voucherMessage);
    }

    public static void ValidateLines(IReadOnlyList<PricingLine> lines)
    {
        if (lines == null || lines.Count < MinLines)
            throw new BusinessRuleException("BR12", "An order needs at least one line.");
        if (lines.Count > MaxLines)
            throw new BusinessRuleException("BR12", $"An order can have at most {MaxLines} lines.");
        foreach (var l in lines)
        {
            if (l.Quantity < MinQuantity || l.Quantity > MaxQuantity)
                throw new BusinessRuleException("BR12", $"Each line needs a quantity from {MinQuantity} to {MaxQuantity}.");
            if (l.UnitPrice <= 0)
                throw new BusinessRuleException("BR12", "Menu item prices must be greater than 0.");
        }
    }

    /// <summary>BR3: 15,000 up to 2.0 km; then +5,000 per started km up to 5.0 km; then 30,000 + 7,000 per started km up to 8.0 km.</summary>
    public static decimal DeliveryFee(decimal km)
    {
        if (km < 0) throw new BusinessRuleException("BR3", "Distance cannot be negative.");
        if (km <= 2.0m) return 15_000m;
        if (km <= 5.0m) return 15_000m + 5_000m * Math.Ceiling(km - 2.0m);
        return 30_000m + 7_000m * Math.Ceiling(km - 5.0m);
    }

    /// <summary>BR4: start inclusive, end exclusive, based on the placement time.</summary>
    public static bool IsRushHour(DateTime placedAt)
    {
        var t = placedAt.TimeOfDay;
        return RushWindows.Any(w => t >= w.Start && t < w.End);
    }

    /// <summary>BR11: nearest 1,000, half rounds up.</summary>
    public static decimal RoundToThousand(decimal raw) =>
        Math.Round(raw / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;

    /// <summary>BR9: at most one voucher; active and within its dates; minimum subtotal checked against S.</summary>
    public static (decimal Discount, string? Message) VoucherDiscount(VoucherTerms? voucher, decimal s, decimal q, DateTime at)
    {
        if (voucher == null) return (0m, null);
        if (!voucher.IsActive) return (0m, $"Voucher {voucher.Code} is not active.");
        if (at.Date < voucher.ValidFrom.Date || at.Date > voucher.ValidTo.Date)
            return (0m, $"Voucher {voucher.Code} is outside its validity dates.");
        if (s < voucher.MinSubtotal)
            return (0m, $"Voucher {voucher.Code} needs a subtotal of at least {voucher.MinSubtotal:#,0} VND.");

        decimal baseAmount = s - q;
        decimal discount = voucher.Type == VoucherType.Percent
            ? baseAmount * voucher.Value / 100m
            : voucher.Value;
        if (voucher.Type == VoucherType.Percent && voucher.MaxDiscount is decimal cap)
            discount = Math.Min(discount, cap);
        discount = Math.Min(discount, baseAmount); // never more than (S - Q)
        return (discount, null);
    }
}
