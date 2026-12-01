using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Domain;

namespace SaigonBite.Web.Data;

public enum AccountType
{
    LocalCustomer,
    ForeignTourist,
    KitchenStaff,
    Shipper,
    Admin
}

/// <summary>
/// One Users table for every account (ASP.NET Core Identity). AccountType is the discriminator; customers have one
/// profile row each (LocalCustomerProfile or TouristProfile). Passwords are hashed by Identity (NFR4, BR18).
/// </summary>
public class AppUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public AccountType AccountType { get; set; }
    /// <summary>Hub of a Kitchen Staff member ("belongs to one hub").</summary>
    public int? HubId { get; set; }
    /// <summary>Soft delete / deactivation of accounts (FR25).</summary>
    public bool IsActive { get; set; } = true;
    /// <summary>Simulated OTP / email code; the account can log in only after it is cleared.</summary>
    public string? PendingVerificationCode { get; set; }

    public CustomerGroup? CustomerGroup => AccountType switch
    {
        AccountType.LocalCustomer => Core.Domain.CustomerGroup.Local,
        AccountType.ForeignTourist => Core.Domain.CustomerGroup.Tourist,
        _ => null
    };
}

public static class Roles
{
    public const string Customer = "Customer";
    public const string KitchenStaff = "KitchenStaff";
    public const string Shipper = "Shipper";
    public const string Admin = "Admin";
}

public class AppDbContext : IdentityDbContext<AppUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Hub> Hubs => Set<Hub>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<HubBrand> HubBrands => Set<HubBrand>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<LocalCustomerProfile> LocalCustomerProfiles => Set<LocalCustomerProfile>();
    public DbSet<TouristProfile> TouristProfiles => Set<TouristProfile>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Soft delete: hide deleted rows from normal screens; reports use IgnoreQueryFilters().
        b.Entity<Hub>().HasQueryFilter(x => !x.IsDeleted);
        b.Entity<Brand>().HasQueryFilter(x => !x.IsDeleted);
        b.Entity<MenuItem>().HasQueryFilter(x => !x.IsDeleted);

        b.Entity<HubBrand>().HasKey(x => new { x.HubId, x.BrandId });
        b.Entity<HubBrand>().HasOne(x => x.Hub).WithMany(h => h.HubBrands).HasForeignKey(x => x.HubId);
        b.Entity<HubBrand>().HasOne(x => x.Brand).WithMany(br => br.HubBrands).HasForeignKey(x => x.BrandId);
        b.Entity<HubBrand>().HasQueryFilter(x => !x.Hub!.IsDeleted && !x.Brand!.IsDeleted);

        b.Entity<MenuItem>().HasOne(x => x.Brand).WithMany(br => br.MenuItems).HasForeignKey(x => x.BrandId);
        b.Entity<MenuItem>().ToTable(t => t.HasCheckConstraint("CK_MenuItem_Price", "Price > 0"));
        b.Entity<Hub>().ToTable(t => t.HasCheckConstraint("CK_Hub_Capacity", "KitchenCapacity >= 1"));

        b.Entity<Voucher>().HasIndex(x => x.Code).IsUnique();
        b.Entity<LocalCustomerProfile>().HasIndex(x => x.Phone).IsUnique();
        b.Entity<TouristProfile>().HasIndex(x => x.PassportNo).IsUnique();

        b.Entity<Order>().HasOne(x => x.Hub).WithMany().HasForeignKey(x => x.HubId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Order>().HasOne(x => x.Voucher).WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Order>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId);
        b.Entity<Order>().HasMany(x => x.History).WithOne().HasForeignKey(x => x.OrderId);
        b.Entity<Order>().HasOne(x => x.Payment).WithOne().HasForeignKey<Payment>(x => x.OrderId);
        b.Entity<Order>().HasIndex(x => new { x.HubId, x.Status });
        b.Entity<OrderLine>().HasOne(x => x.MenuItem).WithMany().HasForeignKey(x => x.MenuItemId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<OrderLine>().ToTable(t => t.HasCheckConstraint("CK_OrderLine_Quantity", "Quantity BETWEEN 1 AND 20"));
        b.Entity<OrderLine>().Ignore(x => x.LineTotal);

        // decimal(14,2): VND amounts plus percentages such as the hub-load snapshot (33.33%).
        foreach (var p in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            p.SetPrecision(14);
            p.SetScale(2);
        }
    }
}
