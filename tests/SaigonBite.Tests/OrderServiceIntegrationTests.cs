using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Core.Orders;
using SaigonBite.Core.Payments;
using SaigonBite.Core.Pricing;
using SaigonBite.Web.Data;
using SaigonBite.Web.Services;

namespace SaigonBite.Tests;

/// <summary>
/// Integration tests: OrderService + HubService + ReportService on a real (in-memory) SQLite database with the
/// EF Core model of the application. They check the post-conditions written in the UC3/UC2 specifications.
/// </summary>
public sealed class OrderServiceIntegrationTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly FixedClock _clock = new(new DateTime(2026, 11, 24, 15, 0, 0));
    private readonly OrderService _orders;
    private readonly HubService _hubs;
    private readonly Hub _hub;
    private readonly MenuItem _pho, _banhMi, _tea, _unavailable;

    public OrderServiceIntegrationTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();

        var brand = new Brand { Name = "Pho Express", Category = "Noodles" };
        _pho = new MenuItem { Brand = brand, Name = "Phở bò tái", Category = "Noodles", Price = 65_000 };
        _banhMi = new MenuItem { Brand = brand, Name = "Bánh mì", Category = "Bread", Price = 35_000 };
        _tea = new MenuItem { Brand = brand, Name = "Trà đào", Category = "Drinks", Price = 35_000 };
        _unavailable = new MenuItem { Brand = brand, Name = "Sold out", Category = "Noodles", Price = 50_000, IsAvailable = false };
        _hub = new Hub { Name = "Hub D1", Address = "D1", Latitude = 10.7797, Longitude = 106.6990, KitchenCapacity = 10, HubBrands = new() { new() { Brand = brand } } };
        _db.AddRange(_pho, _banhMi, _tea, _unavailable, _hub);
        _db.SystemSettings.Add(new SystemSetting { Id = 1 });
        _db.SaveChanges();

        var settings = new SettingsService(_db);
        var vouchers = new VoucherService(_db);
        _hubs = new HubService(_db);
        var factory = new PaymentStrategyFactory(new IPaymentStrategy[] { new MoMoPayment(), new VnPayPayment(), new CodPayment(), new ApplePayPayment(), new PayPalPayment() });
        _orders = new OrderService(_db, new PricingService(), new OrderStateMachine(), factory, _hubs, vouchers, settings, _clock);
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    // A point about 3.2 km from the hub would need geocoding; this test point is ~1.6 km away (D = 15,000).
    private static readonly DeliveryPoint Near = new("Saigon Zoo", 10.7875, 106.7053);
    private List<CartLine> Cart200k => new() { new(_pho.Id, 2), new(_banhMi.Id, 1), new(_tea.Id, 1) };

    private void AddActiveOrders(int count)
    {
        for (int i = 0; i < count; i++)
            _db.Orders.Add(new Order { CustomerId = "x", HubId = _hub.Id, Status = OrderStatus.Confirmed, DeliveryAddress = "x", PaymentMethod = "MoMo", PlacedAt = _clock.Now });
        _db.SaveChanges();
    }

    [Fact(DisplayName = "I-01 UC3 post-condition: order Placed with snapshot, lines, payment and one history row")]
    public async Task PlaceOrderPostConditions()
    {
        AddActiveOrders(2); // 20% load -> Quiet Kitchen
        var o = await _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.Cod);

        var saved = await _orders.LoadOrderAsync(o.Id);
        Assert.Equal(OrderStatus.Placed, saved.Status);
        Assert.Equal(20m, saved.SnapshotLoadPercent);
        Assert.Equal(_clock.Now, saved.PlacedAt);
        Assert.Equal(3, saved.Lines.Count);
        Assert.Equal(200_000m, saved.Subtotal);
        Assert.Equal(20_000m, saved.QuietDiscount);
        Assert.Equal(15_000m, saved.DeliveryFee);
        Assert.Equal(195_000m, saved.Total);
        Assert.Single(saved.History);
        Assert.Equal(PaymentStatus.CashPending, saved.Payment!.Status);
    }

    [Fact(DisplayName = "I-02 BR8: a hub at 90% load refuses the order")]
    public async Task HubProtection()
    {
        AddActiveOrders(9);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.MoMo));
        Assert.Equal("BR8", ex.RuleCode);
        Assert.Equal(9, await _db.Orders.CountAsync());
    }

    [Fact(DisplayName = "I-03 BR12: an Unavailable item cannot be ordered")]
    public async Task UnavailableItem()
    {
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, new List<CartLine> { new(_unavailable.Id, 2) }, Near, null, PaymentMethods.MoMo));
        Assert.Equal("BR12", ex.RuleCode);
    }

    [Fact(DisplayName = "I-04 BR13: a tourist cannot pay with MoMo; no order is stored")]
    public async Task WrongGroupMethod()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _orders.PlaceOrderAsync("t", CustomerGroup.Tourist, _hub.Id, Cart200k, Near, null, PaymentMethods.MoMo));
        Assert.Equal(0, await _db.Orders.CountAsync());
    }

    [Fact(DisplayName = "I-05 BR16: cancelling an online-paid Placed order refunds it")]
    public async Task CancelRefunds()
    {
        var o = await _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.MoMo);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Cancelled, "cust", ActorRole.Customer);
        var saved = await _orders.LoadOrderAsync(o.Id);
        Assert.Equal(OrderStatus.Cancelled, saved.Status);
        Assert.Equal(PaymentStatus.Refunded, saved.Payment!.Status);
        Assert.Equal(2, saved.History.Count);
    }

    [Fact(DisplayName = "I-06 BR17: editing items reuses the snapshot even after the hub load and rain flag change")]
    public async Task EditUsesSnapshot()
    {
        AddActiveOrders(2); // 20% at placement
        var o = await _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.MoMo);
        AddActiveOrders(5);                                // load is now 70%
        (await _db.SystemSettings.FirstAsync()).HeavyRain = true;
        await _db.SaveChangesAsync();

        var edited = await _orders.EditItemsAsync(o.Id, "cust", new List<CartLine> { new(_pho.Id, 4) }); // S = 260,000
        Assert.Equal(260_000m, edited.Subtotal);
        Assert.Equal(26_000m, edited.QuietDiscount); // still 10%: snapshot load 20%
        Assert.Equal(0m, edited.RainFee);            // snapshot rain flag was off
    }

    [Fact(DisplayName = "I-07 BR17: items cannot be edited after Placed")]
    public async Task EditOnlyWhilePlaced()
    {
        var o = await _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.MoMo);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Confirmed, "k", ActorRole.KitchenStaff, _hub.Id);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => _orders.EditItemsAsync(o.Id, "cust", new List<CartLine> { new(_pho.Id, 1) }));
        Assert.Equal("BR17", ex.RuleCode);
    }

    [Fact(DisplayName = "I-08 Full lifecycle with COD: confirm, prepare, ready, pick up, deliver with cash")]
    public async Task FullLifecycleCod()
    {
        var o = await _orders.PlaceOrderAsync("cust", CustomerGroup.Tourist, _hub.Id, Cart200k, Near, null, PaymentMethods.Cod);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Confirmed, "k", ActorRole.KitchenStaff, _hub.Id);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Preparing, "k", ActorRole.KitchenStaff, _hub.Id);
        Assert.Equal(10m, await _hubs.LoadPercentAsync(_hub.Id)); // 1 active / 10
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Ready, "k", ActorRole.KitchenStaff, _hub.Id);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.OutForDelivery, "ship", ActorRole.Shipper);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Delivered, "ship", ActorRole.Shipper, cashConfirmed: true);
        var saved = await _orders.LoadOrderAsync(o.Id);
        Assert.Equal(OrderStatus.Delivered, saved.Status);
        Assert.Equal("ship", saved.ShipperId);
        Assert.Equal(PaymentStatus.CashCollected, saved.Payment!.Status);
        Assert.Equal(6, saved.History.Count); // NFR6: one row per change
    }

    [Fact(DisplayName = "I-09 UC2: a hub with active orders cannot be deleted; without them it is soft-deleted")]
    public async Task HubDelete()
    {
        AddActiveOrders(1);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _hubs.DeleteAsync(_hub.Id));
        foreach (var o in _db.Orders) o.Status = OrderStatus.Delivered;
        await _db.SaveChangesAsync();
        await _hubs.DeleteAsync(_hub.Id);
        Assert.Empty(await _db.Hubs.ToListAsync());                                // hidden by the soft-delete filter
        Assert.Single(await _db.Hubs.IgnoreQueryFilters().ToListAsync());          // still stored
    }

    [Fact(DisplayName = "I-10 R1: revenue excludes Cancelled and Failed orders")]
    public async Task RevenueExcludesCancelled()
    {
        var a = await _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.MoMo);
        var b = await _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.VnPay);
        await _orders.ChangeStatusAsync(b.Id, OrderStatus.Cancelled, "cust", ActorRole.Customer);
        var report = await new ReportService(_db, _hubs).RevenueAsync(_clock.Now.Date, _clock.Now.Date);
        Assert.Equal(1, report.OrderCount);
        Assert.Equal(a.Total, report.TotalRevenue);
        Assert.Single(report.ByPaymentMethod);
        Assert.Equal("MoMo", report.ByPaymentMethod[0].Label);
    }

    [Fact(DisplayName = "I-11 R2: prep time is measured from Confirmed to Ready")]
    public async Task HubUtilizationPrepTime()
    {
        var o = await _orders.PlaceOrderAsync("cust", CustomerGroup.Local, _hub.Id, Cart200k, Near, null, PaymentMethods.MoMo);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Confirmed, "k", ActorRole.KitchenStaff, _hub.Id);
        _clock.Now = _clock.Now.AddMinutes(18);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Preparing, "k", ActorRole.KitchenStaff, _hub.Id);
        await _orders.ChangeStatusAsync(o.Id, OrderStatus.Ready, "k", ActorRole.KitchenStaff, _hub.Id);
        var rows = await new ReportService(_db, _hubs).HubUtilizationAsync(_clock.Now.Date, _clock.Now.Date);
        Assert.Equal(1, rows[0].OrdersHandled);
        Assert.Equal(18.0, rows[0].AvgPrepMinutes);
    }
}
