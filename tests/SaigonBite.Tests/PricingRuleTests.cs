using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Core.Payments;
using SaigonBite.Core.Pricing;

namespace SaigonBite.Tests;

/// <summary>
/// EP/BVA tests T-01 … T-30 from the Team Workbook (Test Cases and EP-BVA Planner sheets).
/// Each DisplayName starts with the test ID so the run output maps to the QA report and the RTM.
/// </summary>
public class PricingRuleTests
{
    private readonly PricingService _pricing = new();
    private static readonly DateTime Afternoon = new(2026, 11, 24, 15, 0, 0); // outside rush windows

    private static PricingInput Input(decimal subtotal, decimal load = 50m, decimal km = 3.2m, DateTime? at = null,
                                      bool rain = false, VoucherTerms? voucher = null) =>
        new(new[] { new PricingLine(subtotal, 1) }, load, km, at ?? Afternoon, rain, voucher);

    // ---------- BR1 minimum order ----------
    [Fact(DisplayName = "T-01 BR1 BVA: subtotal 49,999 is rejected")]
    public void T01() => Assert.Equal("BR1", Assert.Throws<BusinessRuleException>(() => _pricing.Calculate(Input(49_999m))).RuleCode);

    [Fact(DisplayName = "T-02 BR1 BVA: subtotal 50,000 is accepted")]
    public void T02() => Assert.Equal(50_000m, _pricing.Calculate(Input(50_000m)).Subtotal);

    // ---------- BR2 coverage ----------
    [Fact(DisplayName = "T-03 BR2 BVA: distance 8.0 km is accepted")]
    public void T03() => Assert.Equal(51_000m, _pricing.Calculate(Input(100_000m, km: 8.0m)).DeliveryFee);

    [Fact(DisplayName = "T-04 BR2 BVA: distance 8.01 km is rejected")]
    public void T04() => Assert.Equal("BR2", Assert.Throws<BusinessRuleException>(() => _pricing.Calculate(Input(100_000m, km: 8.01m))).RuleCode);

    // ---------- BR3 delivery fee bands ----------
    [Fact(DisplayName = "T-05 BR3 BVA: 2.0 km costs 15,000")]
    public void T05() => Assert.Equal(15_000m, PricingService.DeliveryFee(2.0m));

    [Fact(DisplayName = "T-06 BR3 BVA: 2.01 km costs 20,000 (one started km above 2)")]
    public void T06() => Assert.Equal(20_000m, PricingService.DeliveryFee(2.01m));

    [Fact(DisplayName = "T-07 BR3 BVA: 5.0 km costs 30,000")]
    public void T07() => Assert.Equal(30_000m, PricingService.DeliveryFee(5.0m));

    [Fact(DisplayName = "T-08 BR3 BVA: 5.01 km costs 37,000")]
    public void T08() => Assert.Equal(37_000m, PricingService.DeliveryFee(5.01m));

    // ---------- BR4 rush hour (start inclusive, end exclusive), D = 25,000 at 3.2 km ----------
    [Theory(DisplayName = "T-09..T-14 BR4 BVA: rush-hour windows [11:00,13:00) and [17:30,19:30)")]
    [InlineData("T-09", 10, 59, 0)]
    [InlineData("T-10", 11, 0, 5_000)]
    [InlineData("T-11", 12, 59, 5_000)]
    [InlineData("T-12", 13, 0, 0)]
    [InlineData("T-13", 17, 30, 5_000)]
    [InlineData("T-14", 19, 30, 0)]
    public void T09_T14(string id, int hour, int minute, int expectedRush)
    {
        var p = _pricing.Calculate(Input(200_000m, at: new DateTime(2026, 11, 24, hour, minute, 0)));
        Assert.True(p.DeliveryFee == 25_000m, id);
        Assert.Equal((decimal)expectedRush, p.RushFee);
    }

    // ---------- BR6 free delivery ----------
    [Fact(DisplayName = "T-15 BR6 BVA: subtotal 299,999 pays delivery")]
    public void T15() => Assert.Equal(25_000m, _pricing.Calculate(Input(299_999m)).DeliveryFee);

    [Fact(DisplayName = "T-16 BR6 BVA: subtotal 300,000 waives D and R, R2 still applies")]
    public void T16()
    {
        var p = _pricing.Calculate(Input(300_000m, at: new DateTime(2026, 11, 24, 12, 0, 0), rain: true));
        Assert.True(p.FreeDelivery);
        Assert.Equal(0m, p.DeliveryFee);
        Assert.Equal(0m, p.RushFee);
        Assert.Equal(10_000m, p.RainFee);
    }

    // ---------- BR7 Quiet Kitchen ----------
    [Fact(DisplayName = "T-17 BR7 BVA: hub load 29% gives Q = 10% of S")]
    public void T17() => Assert.Equal(20_000m, _pricing.Calculate(Input(200_000m, load: 29m)).QuietDiscount);

    [Fact(DisplayName = "T-18 BR7 BVA: hub load 30% gives no discount")]
    public void T18() => Assert.Equal(0m, _pricing.Calculate(Input(200_000m, load: 30m)).QuietDiscount);

    // ---------- BR8 hub protection ----------
    [Fact(DisplayName = "T-19 BR8 BVA: hub load 89% accepts new orders")]
    public void T19() => Assert.True(HubLoad.AcceptsNewOrders(89m));

    [Fact(DisplayName = "T-20 BR8 BVA: hub load 90% refuses new orders")]
    public void T20()
    {
        Assert.False(HubLoad.AcceptsNewOrders(90m));
        Assert.Equal(90m, HubLoad.Percent(9, 10)); // 9 active orders, capacity 10
    }

    // ---------- BR9 vouchers ----------
    private static VoucherTerms Percent10Cap30k => new("WELCOME10", VoucherType.Percent, 10m, 30_000m, 100_000m,
        new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), true);

    [Fact(DisplayName = "T-21 BR9 EP: PERCENT voucher above its cap is capped at 30,000")]
    public void T21() => Assert.Equal(30_000m, _pricing.Calculate(Input(500_000m, voucher: Percent10Cap30k)).VoucherDiscount);

    [Fact(DisplayName = "T-22 BR9 BVA: subtotal 99,999 is below the voucher minimum, V = 0")]
    public void T22()
    {
        var p = _pricing.Calculate(Input(99_999m, voucher: Percent10Cap30k));
        Assert.Equal(0m, p.VoucherDiscount);
        Assert.NotNull(p.VoucherMessage);
    }

    [Fact(DisplayName = "X-05 BR9 BVA: subtotal 100,000 meets the voucher minimum, V = 10% of S - Q")]
    public void X05()
    {
        var p = _pricing.Calculate(Input(100_000m, voucher: Percent10Cap30k));
        Assert.Equal(10_000m, p.VoucherDiscount);
        Assert.Null(p.VoucherMessage);
    }

    // ---------- BR11 rounding ----------
    [Fact(DisplayName = "T-23 BR11 BVA: raw 64,499 rounds to 64,000")]
    public void T23() => Assert.Equal(64_000m, PricingService.RoundToThousand(64_499m));

    [Fact(DisplayName = "T-24 BR11 BVA: raw 64,500 rounds to 65,000 (half up); 64,950 → 65,000")]
    public void T24()
    {
        Assert.Equal(65_000m, PricingService.RoundToThousand(64_500m));
        Assert.Equal(65_000m, PricingService.RoundToThousand(64_950m));
    }

    // ---------- BR12 order lines ----------
    [Fact(DisplayName = "T-25 BR12 BVA: quantity 0 and 21 are rejected")]
    public void T25()
    {
        Assert.Throws<BusinessRuleException>(() => PricingService.ValidateLines(new[] { new PricingLine(60_000m, 0) }));
        Assert.Throws<BusinessRuleException>(() => PricingService.ValidateLines(new[] { new PricingLine(60_000m, 21) }));
    }

    [Fact(DisplayName = "T-26 BR12 BVA: quantity 1 and 20 are accepted")]
    public void T26()
    {
        PricingService.ValidateLines(new[] { new PricingLine(60_000m, 1) });
        PricingService.ValidateLines(new[] { new PricingLine(60_000m, 20) });
    }

    [Fact(DisplayName = "T-27 BR12 BVA: 31 lines are rejected, 30 accepted")]
    public void T27()
    {
        var thirty = Enumerable.Range(0, 30).Select(_ => new PricingLine(10_000m, 1)).ToList();
        PricingService.ValidateLines(thirty);
        var thirtyOne = thirty.Append(new PricingLine(10_000m, 1)).ToList();
        Assert.Equal("BR12", Assert.Throws<BusinessRuleException>(() => PricingService.ValidateLines(thirtyOne)).RuleCode);
    }

    // ---------- BR14 COD limit ----------
    [Fact(DisplayName = "T-28 BR14 BVA: COD allowed for 1,000,000")]
    public void T28() => Assert.True(new CodPayment().CanPay(1_000_000m));

    [Fact(DisplayName = "T-29 BR14 BVA: COD refused for 1,001,000")]
    public void T29() => Assert.False(new CodPayment().CanPay(1_001_000m));

    // ---------- BR10 worked example ----------
    [Fact(DisplayName = "T-30 BR10 Functional: worked example totals 205,000 VND")]
    public void T30()
    {
        var lines = new[] { new PricingLine(65_000m, 2), new PricingLine(35_000m, 1), new PricingLine(35_000m, 1) }; // S = 200,000
        var p = _pricing.Calculate(new PricingInput(lines, 20m, 3.2m, Afternoon, false));
        Assert.Equal(200_000m, p.Subtotal);
        Assert.Equal(20_000m, p.QuietDiscount);
        Assert.Equal(0m, p.VoucherDiscount);
        Assert.Equal(180_000m, p.FoodTotal);
        Assert.Equal(25_000m, p.DeliveryFee);
        Assert.Equal(0m, p.RushFee);
        Assert.Equal(0m, p.RainFee);
        Assert.Equal(205_000m, p.Total);
        Assert.True(new CodPayment().CanPay(p.Total));
    }

    // ---------- extra checks beyond the planned 30 ----------
    [Fact(DisplayName = "X-01 BR9 FIXED voucher is never more than S - Q")]
    public void FixedVoucherCapped()
    {
        var v = new VoucherTerms("BIG", VoucherType.Fixed, 500_000m, null, 0m, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), true);
        var p = _pricing.Calculate(Input(100_000m, load: 20m, voucher: v)); // S - Q = 90,000
        Assert.Equal(90_000m, p.VoucherDiscount);
        Assert.Equal(0m, p.FoodTotal);
    }

    [Fact(DisplayName = "X-02 BR9 expired or inactive voucher gives V = 0")]
    public void ExpiredVoucher()
    {
        var expired = Percent10Cap30k with { ValidTo = new DateTime(2026, 10, 31) };
        Assert.Equal(0m, _pricing.Calculate(Input(200_000m, voucher: expired)).VoucherDiscount);
        var inactive = Percent10Cap30k with { IsActive = false };
        Assert.Equal(0m, _pricing.Calculate(Input(200_000m, voucher: inactive)).VoucherDiscount);
    }

    [Fact(DisplayName = "X-03 BR10 order matters: voucher % applies to S - Q, not S")]
    public void VoucherAfterQuiet()
    {
        var v = Percent10Cap30k with { MaxDiscount = null };
        var p = _pricing.Calculate(Input(200_000m, load: 20m, voucher: v)); // Q = 20,000; V = 10% of 180,000
        Assert.Equal(18_000m, p.VoucherDiscount);
    }

    [Fact(DisplayName = "X-04 BR11 rounding happens once at the end (rush fee 7,400 kept exact)")]
    public void RoundOnlyAtEnd()
    {
        // S 100,000, load 25% (Q 10,000), 5.5 km (D 37,000), 18:00 (R 7,400) -> raw 134,400 -> 134,000
        var p = _pricing.Calculate(Input(100_000m, load: 25m, km: 5.5m, at: new DateTime(2026, 11, 24, 18, 0, 0)));
        Assert.Equal(7_400m, p.RushFee);
        Assert.Equal(134_400m, p.RawTotal);
        Assert.Equal(134_000m, p.Total);
    }
}
