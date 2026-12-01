using SaigonBite.Core.Domain;

namespace SaigonBite.Core.Payments;

/// <summary>
/// Change Request (Week 5): ZaloPay for Local Customers (BR13 extended). Added as one new strategy plus one
/// registration line in Program.cs; no existing payment class was edited (NFR2). Owner: 523V0007.
/// </summary>
public class ZaloPayPayment : OnlinePaymentStrategy
{
    public override string Method => "ZaloPay";
    public override string DisplayName => "ZaloPay";
    public override CustomerGroup Group => CustomerGroup.Local;
    protected override string RefPrefix => "ZALO";
}
