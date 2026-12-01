using System.Diagnostics;
using SaigonBite.Core.Accounts;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Core.Orders;
using SaigonBite.Core.Payments;
using SaigonBite.Core.Pricing;

namespace SaigonBite.Tests;

/// <summary>Order state machine (BR15): S-01 … S-05 = T-31 … T-35, plus every allowed transition.</summary>
public class OrderStateMachineTests
{
    private readonly OrderStateMachine _sm = new();

    [Theory(DisplayName = "T-31..T-35 (S-01..S-05) BR15: invalid transitions are rejected by the business layer")]
    [InlineData("T-31 S-01", OrderStatus.Delivered, OrderStatus.Preparing, ActorRole.KitchenStaff)]
    [InlineData("T-32 S-02", OrderStatus.Cancelled, OrderStatus.Confirmed, ActorRole.KitchenStaff)]
    [InlineData("T-33 S-03", OrderStatus.Preparing, OrderStatus.Cancelled, ActorRole.Customer)]
    [InlineData("T-34 S-04", OrderStatus.Ready, OrderStatus.Delivered, ActorRole.Shipper)]
    [InlineData("T-35 S-05", OrderStatus.Placed, OrderStatus.Ready, ActorRole.KitchenStaff)]
    public void InvalidTransitions(string id, OrderStatus from, OrderStatus to, ActorRole role)
    {
        Assert.False(_sm.CanMove(from, to, role), id);
        var order = new Order { Id = 1, Status = from, CustomerId = "c1", HubId = 1, ShipperId = "s1" };
        var ex = Assert.Throws<BusinessRuleException>(() => _sm.Move(order, to, new TransitionContext("a", role, DateTime.Now, 1)));
        Assert.Equal("BR15", ex.RuleCode);
        Assert.Equal(from, order.Status);   // status unchanged
        Assert.Empty(order.History);         // no history row
    }

    [Theory(DisplayName = "S-06 BR15: all 8 allowed transitions with the right actor succeed")]
    [InlineData(OrderStatus.Placed, OrderStatus.Confirmed, ActorRole.KitchenStaff)]
    [InlineData(OrderStatus.Placed, OrderStatus.Cancelled, ActorRole.Customer)]
    [InlineData(OrderStatus.Confirmed, OrderStatus.Preparing, ActorRole.KitchenStaff)]
    [InlineData(OrderStatus.Confirmed, OrderStatus.Cancelled, ActorRole.Admin)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Ready, ActorRole.KitchenStaff)]
    [InlineData(OrderStatus.Ready, OrderStatus.OutForDelivery, ActorRole.Shipper)]
    [InlineData(OrderStatus.OutForDelivery, OrderStatus.Delivered, ActorRole.Shipper)]
    [InlineData(OrderStatus.OutForDelivery, OrderStatus.Failed, ActorRole.Shipper)]
    public void AllowedTransitions(OrderStatus from, OrderStatus to, ActorRole role)
    {
        var actor = role switch { ActorRole.Customer => "c1", ActorRole.Shipper => "s1", _ => "a1" };
        var order = new Order { Id = 7, Status = from, CustomerId = "c1", HubId = 1, ShipperId = from == OrderStatus.OutForDelivery ? "s1" : null, PaymentMethod = PaymentMethods.MoMo };
        var h = _sm.Move(order, to, new TransitionContext(actor, role, DateTime.Now, StaffHubId: 1));
        Assert.Equal(to, order.Status);
        Assert.Equal(from, h.FromStatus);
        Assert.Single(order.History);
    }

    [Fact(DisplayName = "S-07 BR15: Kitchen Staff of another hub cannot confirm")]
    public void OtherHubKitchen()
    {
        var order = new Order { Status = OrderStatus.Placed, HubId = 1 };
        Assert.Throws<BusinessRuleException>(() => _sm.Move(order, OrderStatus.Confirmed, new TransitionContext("k2", ActorRole.KitchenStaff, DateTime.Now, StaffHubId: 2)));
    }

    [Fact(DisplayName = "S-08 BR16: Kitchen must give a reason to reject a Placed order")]
    public void RejectNeedsReason()
    {
        var order = new Order { Status = OrderStatus.Placed, HubId = 1 };
        Assert.Equal("BR16", Assert.Throws<BusinessRuleException>(() =>
            _sm.Move(order, OrderStatus.Cancelled, new TransitionContext("k", ActorRole.KitchenStaff, DateTime.Now, 1))).RuleCode);
        _sm.Move(order, OrderStatus.Cancelled, new TransitionContext("k", ActorRole.KitchenStaff, DateTime.Now, 1, "Out of ingredients"));
        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact(DisplayName = "S-09 BR14: COD order cannot be Delivered before cash is confirmed")]
    public void CodNeedsCash()
    {
        var order = new Order { Status = OrderStatus.OutForDelivery, ShipperId = "s1", PaymentMethod = PaymentMethods.Cod };
        Assert.Equal("BR14", Assert.Throws<BusinessRuleException>(() =>
            _sm.Move(order, OrderStatus.Delivered, new TransitionContext("s1", ActorRole.Shipper, DateTime.Now))).RuleCode);
        _sm.Move(order, OrderStatus.Delivered, new TransitionContext("s1", ActorRole.Shipper, DateTime.Now, CashConfirmed: true));
        Assert.Equal(OrderStatus.Delivered, order.Status);
    }

    [Fact(DisplayName = "S-10 BR15: a customer cannot cancel someone else's order")]
    public void CustomerOwnOrderOnly()
    {
        var order = new Order { Status = OrderStatus.Placed, CustomerId = "owner" };
        Assert.Throws<BusinessRuleException>(() => _sm.Move(order, OrderStatus.Cancelled, new TransitionContext("other", ActorRole.Customer, DateTime.Now)));
    }
}

/// <summary>Strategy pattern for payments (BR13, BR14, NFR2).</summary>
public class PaymentStrategyTests
{
    private static PaymentStrategyFactory Factory(params IPaymentStrategy[] extra) => new(new IPaymentStrategy[]
        { new MoMoPayment(), new VnPayPayment(), new CodPayment(), new ApplePayPayment(), new PayPalPayment() }.Concat(extra));

    [Fact(DisplayName = "P-01 BR13: Local Customers get MoMo, VNPay and COD")]
    public void LocalMethods() =>
        Assert.Equal(new[] { "MoMo", "VNPay", "COD" }, Factory().AllowedFor(CustomerGroup.Local).Select(s => s.Method));

    [Fact(DisplayName = "P-02 BR13: Foreign Tourists get COD, Apple Pay and PayPal")]
    public void TouristMethods() =>
        Assert.Equal(new[] { "COD", "ApplePay", "PayPal" }, Factory().AllowedFor(CustomerGroup.Tourist).Select(s => s.Method));

    [Fact(DisplayName = "P-03 BR13: a tourist cannot use MoMo; a local customer cannot use PayPal")]
    public void CrossGroupRefused()
    {
        Assert.Equal("BR13", Assert.Throws<BusinessRuleException>(() => Factory().GetFor("MoMo", CustomerGroup.Tourist)).RuleCode);
        Assert.Throws<BusinessRuleException>(() => Factory().GetFor("PayPal", CustomerGroup.Local));
    }

    [Fact(DisplayName = "P-04 BR16: online refund returns Refunded; COD has nothing to refund")]
    public void Refunds()
    {
        Assert.Equal(PaymentStatus.Refunded, new MoMoPayment().Refund(new Payment { Amount = 100_000 }).Status);
        Assert.Equal(PaymentStatus.Voided, new CodPayment().Refund(new Payment { Amount = 100_000 }).Status);
    }

    [Fact(DisplayName = "P-05 Change Request: ZaloPay is a new class only; offered to Local Customers, not to Tourists (NFR2)")]
    public void NewMethodByExtension()
    {
        var f = Factory(new ZaloPayPayment());
        Assert.Contains(f.AllowedFor(CustomerGroup.Local), s => s.Method == "ZaloPay");
        Assert.DoesNotContain(f.AllowedFor(CustomerGroup.Tourist), s => s.Method == "ZaloPay");
        Assert.True(f.GetFor("ZaloPay", CustomerGroup.Local).Pay(new Order { Total = 100_000 }).Success);
    }
}

/// <summary>Registration rules (BR18) with boundary values.</summary>
public class RegistrationRuleTests
{
    [Theory(DisplayName = "R-01 BR18: Vietnamese phone numbers")]
    [InlineData("0312345678", true)]
    [InlineData("0512345678", true)]
    [InlineData("0712345678", true)]
    [InlineData("0812345678", true)]
    [InlineData("0912345678", true)]
    [InlineData("0212345678", false)]  // wrong prefix
    [InlineData("091234567", false)]   // 9 digits
    [InlineData("09123456789", false)] // 11 digits
    [InlineData("09a2345678", false)]
    public void Phone(string phone, bool valid) => Assert.Equal(valid, RegistrationRules.IsValidVietnamesePhone(phone));

    [Theory(DisplayName = "R-02 BR18: passport 6 to 9 letters or digits (BVA 5/6, 9/10)")]
    [InlineData("AB123", false)]
    [InlineData("AB1234", true)]
    [InlineData("AB1234567", true)]
    [InlineData("AB12345678", false)]
    [InlineData("AB-1234", false)]
    public void Passport(string p, bool valid) => Assert.Equal(valid, RegistrationRules.IsValidPassport(p));

    [Theory(DisplayName = "R-03 BR18: password at least 8 characters (BVA 7/8)")]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    public void Password(string p, bool valid) => Assert.Equal(valid, RegistrationRules.IsValidPassword(p));

    [Theory(DisplayName = "R-04 BR18: email format")]
    [InlineData("emma@example.com", true)]
    [InlineData("emma.example.com", false)]
    [InlineData("", false)]
    public void Email(string e, bool valid) => Assert.Equal(valid, RegistrationRules.IsValidEmail(e));
}

/// <summary>NFR1: price calculation for 30 lines in under 1.5 seconds (mean of 20 runs).</summary>
public class PerformanceTests
{
    [Fact(DisplayName = "N-01 NFR1: pricing an order of 30 lines takes far less than 1.5 s (mean of 20 runs)")]
    public void ThirtyLinesUnderLimit()
    {
        var pricing = new PricingService();
        var lines = Enumerable.Range(1, 30).Select(i => new PricingLine(10_000m + i * 1_000m, 1 + i % 20)).ToList();
        var input = new PricingInput(lines, 25m, 6.4m, new DateTime(2026, 11, 24, 18, 0, 0), true);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) pricing.Calculate(input);
        sw.Stop();
        double meanMs = sw.Elapsed.TotalMilliseconds / 20;
        Assert.True(meanMs < 1500, $"mean {meanMs:0.000} ms");
    }
}
