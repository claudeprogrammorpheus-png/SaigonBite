using System.ComponentModel.DataAnnotations;

namespace SaigonBite.Core.Domain;

/// <summary>Entities referenced by orders are soft-deleted so history and reports stay correct.</summary>
public interface ISoftDelete
{
    bool IsDeleted { get; set; }
}

// ---------------- UC2: hubs (owner 524V0018) ----------------
public class Hub : ISoftDelete
{
    public int Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, StringLength(200)] public string Address { get; set; } = "";
    [Range(-90, 90)] public double Latitude { get; set; }
    [Range(-180, 180)] public double Longitude { get; set; }
    /// <summary>Whole number of concurrent orders, at least 1 (BR8, assumption A-07).</summary>
    [Range(1, 1000)] public int KitchenCapacity { get; set; } = 10;
    public bool IsDeleted { get; set; }
    public List<HubBrand> HubBrands { get; set; } = new();
}

public class HubBrand
{
    public int HubId { get; set; }
    public Hub? Hub { get; set; }
    public int BrandId { get; set; }
    public Brand? Brand { get; set; }
}

// ---------------- UC1: brands and menu items (owner 524K0028) ----------------
public class Brand : ISoftDelete
{
    public int Id { get; set; }
    [Required, StringLength(80)] public string Name { get; set; } = "";
    /// <summary>Brand category used by Report R1, e.g. Noodles, Bread, Salad.</summary>
    [Required, StringLength(40)] public string Category { get; set; } = "";
    public bool IsDeleted { get; set; }
    public List<MenuItem> MenuItems { get; set; } = new();
    public List<HubBrand> HubBrands { get; set; } = new();
}

public class MenuItem : ISoftDelete
{
    public int Id { get; set; }
    public int BrandId { get; set; }
    public Brand? Brand { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, StringLength(40)] public string Category { get; set; } = "";
    /// <summary>Whole VND amount greater than 0 (FR2).</summary>
    [Range(1, 100_000_000)] public decimal Price { get; set; }
    /// <summary>Only Available items can be ordered (BR12).</summary>
    public bool IsAvailable { get; set; } = true;
    public bool IsDeleted { get; set; }
}

// ---------------- Vouchers (supporting module of UC2) ----------------
public class Voucher
{
    public int Id { get; set; }
    [Required, StringLength(30)] public string Code { get; set; } = "";
    public VoucherType Type { get; set; }
    /// <summary>Percent (e.g. 10 = 10%) for PERCENT, or a VND amount for FIXED.</summary>
    [Range(0.01, 100_000_000)] public decimal Value { get; set; }
    /// <summary>Cap for PERCENT vouchers (BR9). Null = no cap.</summary>
    public decimal? MaxDiscount { get; set; }
    [Range(0, 100_000_000)] public decimal MinSubtotal { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    public bool IsActive { get; set; } = true;
}

// ---------------- Customer profiles (generalization in one schema, BR18) ----------------
public class LocalCustomerProfile
{
    [Key] public string UserId { get; set; } = "";
    /// <summary>10 digits starting with 03, 05, 07, 08 or 09; unique.</summary>
    [Required, StringLength(10)] public string Phone { get; set; } = "";
}

public class TouristProfile
{
    [Key] public string UserId { get; set; } = "";
    /// <summary>6 to 9 letters or digits; unique.</summary>
    [Required, StringLength(9)] public string PassportNo { get; set; } = "";
    [Required, StringLength(60)] public string Nationality { get; set; } = "";
    [Required, EmailAddress, StringLength(120)] public string Email { get; set; } = "";
    [StringLength(100)] public string? HotelName { get; set; }
    [StringLength(20)] public string? Room { get; set; }
}

// ---------------- UC3: orders (owner 523V0007) ----------------
public class Order
{
    public int Id { get; set; }
    public string CustomerId { get; set; } = "";
    public CustomerGroup CustomerGroup { get; set; }
    public int HubId { get; set; }
    public Hub? Hub { get; set; }
    public string? ShipperId { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Placed;

    [Required, StringLength(200)] public string DeliveryAddress { get; set; } = "";
    public double DeliveryLatitude { get; set; }
    public double DeliveryLongitude { get; set; }
    public decimal DistanceKm { get; set; }

    // Price snapshot taken at placement (BR17)
    public DateTime PlacedAt { get; set; }
    public decimal SnapshotLoadPercent { get; set; }
    public bool SnapshotHeavyRain { get; set; }
    public int? VoucherId { get; set; }
    public Voucher? Voucher { get; set; }

    // Price breakdown (BR10), stored so reports never recalculate past prices
    public decimal Subtotal { get; set; }
    public decimal QuietDiscount { get; set; }
    public decimal VoucherDiscount { get; set; }
    public decimal FoodTotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal RushFee { get; set; }
    public decimal RainFee { get; set; }
    public decimal RawTotal { get; set; }
    public decimal Total { get; set; }

    [StringLength(30)] public string PaymentMethod { get; set; } = "";
    [StringLength(300)] public string? Reason { get; set; }

    public List<OrderLine> Lines { get; set; } = new();
    public List<OrderStatusHistory> History { get; set; } = new();
    public Payment? Payment { get; set; }
}

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int MenuItemId { get; set; }
    public MenuItem? MenuItem { get; set; }
    [StringLength(100)] public string ItemName { get; set; } = "";
    public decimal UnitPrice { get; set; }
    /// <summary>1 to 20 (BR12).</summary>
    public int Quantity { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

/// <summary>One row per status change (NFR6 auditability).</summary>
public class OrderStatusHistory
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public OrderStatus? FromStatus { get; set; }
    public OrderStatus ToStatus { get; set; }
    public string ActorId { get; set; } = "";
    public ActorRole ActorRole { get; set; }
    public DateTime ChangedAt { get; set; }
    [StringLength(300)] public string? Reason { get; set; }
}

public class Payment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    [StringLength(30)] public string Method { get; set; } = "";
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    [StringLength(60)] public string? TransactionRef { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Single row of system-wide settings (assumption A-06: one global rain flag).</summary>
public class SystemSetting
{
    public int Id { get; set; } = 1;
    public bool HeavyRain { get; set; }
    /// <summary>Optional clock override for demonstrations (e.g. to show rush-hour pricing). Null = real time.</summary>
    public DateTime? SimulatedNow { get; set; }
}
