using SaigonBite.Core.Domain;
using SaigonBite.Core.Orders;

namespace SaigonBite.Core.Payments;

public record PaymentResult(bool Success, PaymentStatus Status, string? TransactionRef, string? Message = null);

/// <summary>
/// Strategy pattern for payments (BR13, NFR2). One class per method. A new method = one new class
/// registered in Program.cs; the existing classes are not edited. Owner: 523V0007.
/// </summary>
public interface IPaymentStrategy
{
    string Method { get; }
    string DisplayName { get; }
    CustomerGroup Group { get; }
    bool CanPay(decimal total);
    PaymentResult Pay(Order order);
    PaymentResult Refund(Payment payment);
}

/// <summary>Shared behaviour of the simulated online gateways (standard tiers may simulate payments).</summary>
public abstract class OnlinePaymentStrategy : IPaymentStrategy
{
    public abstract string Method { get; }
    public abstract string DisplayName { get; }
    public abstract CustomerGroup Group { get; }
    protected abstract string RefPrefix { get; }

    public virtual bool CanPay(decimal total) => total > 0;

    public virtual PaymentResult Pay(Order order) =>
        CanPay(order.Total)
            ? new PaymentResult(true, PaymentStatus.Paid, $"{RefPrefix}-{Guid.NewGuid():N}"[..20])
            : new PaymentResult(false, PaymentStatus.Voided, null, $"{DisplayName} cannot pay this amount.");

    public virtual PaymentResult Refund(Payment payment) =>
        new(true, PaymentStatus.Refunded, payment.TransactionRef, $"Refunded {payment.Amount:#,0} VND via {DisplayName} (simulated).");
}

public class MoMoPayment : OnlinePaymentStrategy
{
    public override string Method => PaymentMethods.MoMo;
    public override string DisplayName => "MoMo";
    public override CustomerGroup Group => CustomerGroup.Local;
    protected override string RefPrefix => "MOMO";
}

public class VnPayPayment : OnlinePaymentStrategy
{
    public override string Method => PaymentMethods.VnPay;
    public override string DisplayName => "VNPay";
    public override CustomerGroup Group => CustomerGroup.Local;
    protected override string RefPrefix => "VNPAY";
}

public class ApplePayPayment : OnlinePaymentStrategy
{
    public override string Method => PaymentMethods.ApplePay;
    public override string DisplayName => "Apple Pay";
    public override CustomerGroup Group => CustomerGroup.Tourist;
    protected override string RefPrefix => "APPLE";
}

public class PayPalPayment : OnlinePaymentStrategy
{
    public override string Method => PaymentMethods.PayPal;
    public override string DisplayName => "PayPal";
    public override CustomerGroup Group => CustomerGroup.Tourist;
    protected override string RefPrefix => "PAYPAL";
}

/// <summary>Cash on delivery for both groups; only up to 1,000,000 VND (BR14). Cash is collected by the shipper.</summary>
public class CodPayment : IPaymentStrategy
{
    public const decimal Limit = 1_000_000m;
    public string Method => PaymentMethods.Cod;
    public string DisplayName => "Cash on delivery";
    public CustomerGroup Group => CustomerGroup.Both;

    public bool CanPay(decimal total) => total > 0 && total <= Limit;

    public PaymentResult Pay(Order order) =>
        CanPay(order.Total)
            ? new PaymentResult(true, PaymentStatus.CashPending, null)
            : new PaymentResult(false, PaymentStatus.Voided, null, "Cash on delivery is only allowed up to 1,000,000 VND (BR14).");

    public PaymentResult Refund(Payment payment) =>
        new(true, PaymentStatus.Voided, null, "No cash was collected, nothing to refund.");
}

/// <summary>Selects strategies by customer type (BR13). Strategies come from dependency injection.</summary>
public class PaymentStrategyFactory
{
    private readonly IReadOnlyList<IPaymentStrategy> _strategies;

    public PaymentStrategyFactory(IEnumerable<IPaymentStrategy> strategies) => _strategies = strategies.ToList();

    public IReadOnlyList<IPaymentStrategy> AllowedFor(CustomerGroup group) =>
        _strategies.Where(s => s.Group == group || s.Group == CustomerGroup.Both).ToList();

    public IReadOnlyList<IPaymentStrategy> All => _strategies;

    /// <summary>Returns the strategy only if the customer's group may use it; otherwise throws (BR13).</summary>
    public IPaymentStrategy GetFor(string method, CustomerGroup group)
    {
        var s = AllowedFor(group).FirstOrDefault(x => x.Method.Equals(method, StringComparison.OrdinalIgnoreCase));
        return s ?? throw new Common.BusinessRuleException("BR13", $"Payment method '{method}' is not available for {group} customers.");
    }

    public IPaymentStrategy Get(string method) =>
        _strategies.FirstOrDefault(x => x.Method.Equals(method, StringComparison.OrdinalIgnoreCase))
        ?? throw new Common.BusinessRuleException("BR13", $"Unknown payment method '{method}'.");
}
