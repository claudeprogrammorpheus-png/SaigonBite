namespace SaigonBite.Core.Domain;

/// <summary>Order lifecycle states (section C of the specification, BR15).</summary>
public enum OrderStatus
{
    Placed = 0,
    Confirmed = 1,
    Preparing = 2,
    Ready = 3,
    OutForDelivery = 4,
    Delivered = 5,
    Cancelled = 6,
    Failed = 7
}

/// <summary>Who performs an action. Used by the state machine (BR15) and authorisation (FR36).</summary>
public enum ActorRole
{
    Customer,
    KitchenStaff,
    Shipper,
    Admin
}

/// <summary>Customer generalization: Local Customer and Foreign Tourist (BR13, BR18).</summary>
public enum CustomerGroup
{
    Local,
    Tourist,
    Both
}

public enum VoucherType
{
    Percent,
    Fixed
}

public enum PaymentStatus
{
    Paid,          // online payment captured (simulated)
    CashPending,   // COD: cash not collected yet
    CashCollected, // COD: shipper confirmed cash (BR14)
    Refunded,      // online payment refunded after cancellation (BR16)
    Voided         // COD order cancelled or failed: nothing to collect
}
