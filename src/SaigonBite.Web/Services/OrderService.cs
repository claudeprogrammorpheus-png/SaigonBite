using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Core.Orders;
using SaigonBite.Core.Payments;
using SaigonBite.Core.Pricing;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Services;

public record CartLine(int MenuItemId, int Quantity);

public record DeliveryPoint(string Address, double Latitude, double Longitude);

public record PaymentOption(string Method, string DisplayName, bool Enabled, string? Note);

public record Quote(Hub Hub, decimal LoadPercent, decimal DistanceKm, bool HeavyRain, DateTime At,
                    PriceBreakdown Price, IReadOnlyList<(MenuItem Item, int Quantity)> Lines,
                    IReadOnlyList<PaymentOption> PaymentOptions, Voucher? Voucher);

/// <summary>
/// UC3 Place and Manage Orders (FR7–FR19, FR26–FR33). Coordinates the business rules that live in Core:
/// PricingService (BR1–BR12), OrderStateMachine (BR15) and the payment strategies (BR13–BR14). Owner: 523V0007.
/// </summary>
public class OrderService
{
    private readonly AppDbContext _db;
    private readonly IPricingService _pricing;
    private readonly OrderStateMachine _states;
    private readonly PaymentStrategyFactory _payments;
    private readonly HubService _hubs;
    private readonly VoucherService _vouchers;
    private readonly SettingsService _settings;
    private readonly IClock _clock;

    public OrderService(AppDbContext db, IPricingService pricing, OrderStateMachine states, PaymentStrategyFactory payments,
                        HubService hubs, VoucherService vouchers, SettingsService settings, IClock clock)
    {
        _db = db; _pricing = pricing; _states = states; _payments = payments;
        _hubs = hubs; _vouchers = vouchers; _settings = settings; _clock = clock;
    }

    // ---------------------------------------------------------------- quote and place (FR7–FR15, FR31–FR33)

    public async Task<Quote> QuoteAsync(CustomerGroup group, int hubId, IReadOnlyList<CartLine> cart, DeliveryPoint to, string? voucherCode)
    {
        var hub = await _db.Hubs.FirstOrDefaultAsync(h => h.Id == hubId)
                  ?? throw new BusinessRuleException("FR7", "Please choose a hub.");
        decimal load = await _hubs.LoadPercentAsync(hubId);
        if (!HubLoad.AcceptsNewOrders(load))                                                     // BR8
            throw new BusinessRuleException("BR8", $"{hub.Name} is at {load:0.#}% load and is not accepting new orders. Please choose another hub.");

        var lines = await ResolveLinesAsync(hubId, cart);
        var settings = await _settings.GetAsync();
        var at = _clock.Now;
        decimal km = Geo.HaversineKm(hub.Latitude, hub.Longitude, to.Latitude, to.Longitude);
        var voucher = await _vouchers.FindByCodeAsync(voucherCode);
        if (!string.IsNullOrWhiteSpace(voucherCode) && voucher == null)
            voucher = new Voucher { Code = voucherCode.Trim().ToUpperInvariant(), IsActive = false }; // unknown code -> "not active" message

        var price = _pricing.Calculate(new PricingInput(
            lines.Select(l => new PricingLine(l.Item.Price, l.Quantity)).ToList(),
            load, km, at, settings.HeavyRain, voucher == null ? null : VoucherTerms.From(voucher)));

        // Every registered strategy is listed (a new payment class appears without any view change);
        // only the customer's group is enabled (BR13) and COD only up to 1,000,000 (BR14).
        var allowed = _payments.AllowedFor(group).Select(s => s.Method).ToHashSet();
        var options = _payments.All.Select(s =>
        {
            bool groupOk = allowed.Contains(s.Method);
            bool canPay = groupOk && s.CanPay(price.Total);
            string? note = !groupOk ? (s.Group == CustomerGroup.Local ? "Local customers only" : "Tourists only")
                         : canPay ? null : "Only up to 1,000,000 VND (BR14)";
            return new PaymentOption(s.Method, s.DisplayName, canPay, note);
        }).ToList();
        return new Quote(hub, load, km, settings.HeavyRain, at, price, lines, options, voucher?.Id > 0 ? voucher : null);
    }

    public async Task<Order> PlaceOrderAsync(string customerId, CustomerGroup group, int hubId, IReadOnlyList<CartLine> cart,
                                             DeliveryPoint to, string? voucherCode, string paymentMethod)
    {
        var strategy = _payments.GetFor(paymentMethod, group);                                   // BR13
        var quote = await QuoteAsync(group, hubId, cart, to, voucherCode);                       // BR1–BR12, BR8
        if (!strategy.CanPay(quote.Price.Total))                                                 // BR14
            throw new BusinessRuleException("BR14", "Cash on delivery is only allowed up to 1,000,000 VND.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var order = new Order
        {
            CustomerId = customerId,
            CustomerGroup = group,
            HubId = hubId,
            Status = OrderStatus.Placed,
            DeliveryAddress = to.Address.Trim(),
            DeliveryLatitude = to.Latitude,
            DeliveryLongitude = to.Longitude,
            DistanceKm = quote.DistanceKm,
            PlacedAt = quote.At,                       // snapshot (BR17)
            SnapshotLoadPercent = quote.LoadPercent,   // snapshot (BR17)
            SnapshotHeavyRain = quote.HeavyRain,       // snapshot (BR17)
            VoucherId = quote.Voucher != null && quote.Price.VoucherDiscount > 0 ? quote.Voucher.Id : null,
            PaymentMethod = strategy.Method,
            Lines = quote.Lines.Select(l => new OrderLine
            {
                MenuItemId = l.Item.Id, ItemName = l.Item.Name, UnitPrice = l.Item.Price, Quantity = l.Quantity
            }).ToList()
        };
        ApplyPrice(order, quote.Price);

        var result = strategy.Pay(order);
        if (!result.Success) throw new BusinessRuleException("FR33", result.Message ?? "Payment failed. No order was created.");

        order.Payment = new Payment
        {
            Method = strategy.Method, Amount = order.Total, Status = result.Status,
            TransactionRef = result.TransactionRef, CreatedAt = quote.At
        };
        order.History.Add(new OrderStatusHistory
        {
            FromStatus = null, ToStatus = OrderStatus.Placed, ActorId = customerId,
            ActorRole = ActorRole.Customer, ChangedAt = quote.At
        });
        _db.Orders.Add(order);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return order;
    }

    // ---------------------------------------------------------------- edit and cancel (FR16, FR17)

    /// <summary>Items can be edited only while Placed; the price uses the stored snapshot, not current conditions (BR17).</summary>
    public async Task<Order> EditItemsAsync(int orderId, string customerId, IReadOnlyList<CartLine> cart)
    {
        var order = await LoadOrderAsync(orderId);
        if (order.CustomerId != customerId) throw new BusinessRuleException("BR15", "You can only edit your own orders.");
        if (order.Status != OrderStatus.Placed) throw new BusinessRuleException("BR17", "Items can be edited only while the order is Placed.");

        var lines = await ResolveLinesAsync(order.HubId, cart);
        var voucher = order.VoucherId.HasValue ? await _db.Vouchers.FirstOrDefaultAsync(v => v.Id == order.VoucherId) : null;
        var price = _pricing.Calculate(new PricingInput(
            lines.Select(l => new PricingLine(l.Item.Price, l.Quantity)).ToList(),
            order.SnapshotLoadPercent, order.DistanceKm, order.PlacedAt, order.SnapshotHeavyRain,
            voucher == null ? null : VoucherTerms.From(voucher)));

        var strategy = _payments.Get(order.PaymentMethod);
        if (!strategy.CanPay(price.Total))
            throw new BusinessRuleException("BR14", "The new total is above the 1,000,000 VND cash-on-delivery limit.");

        _db.OrderLines.RemoveRange(order.Lines);
        order.Lines = lines.Select(l => new OrderLine
        {
            OrderId = order.Id, MenuItemId = l.Item.Id, ItemName = l.Item.Name, UnitPrice = l.Item.Price, Quantity = l.Quantity
        }).ToList();
        ApplyPrice(order, price);
        if (order.Payment != null)
        {
            order.Payment.Amount = order.Total; // online difference settled with the gateway (simulated)
            order.Payment.UpdatedAt = _clock.Now;
        }
        await _db.SaveChangesAsync();
        return order;
    }

    // ---------------------------------------------------------------- lifecycle (FR17–FR19, FR26–FR30)

    public async Task<Order> ChangeStatusAsync(int orderId, OrderStatus to, string actorId, ActorRole role,
                                               int? staffHubId = null, string? reason = null, bool cashConfirmed = false)
    {
        var order = await LoadOrderAsync(orderId);
        var now = _clock.Now;
        _states.Move(order, to, new TransitionContext(actorId, role, now, staffHubId, reason, cashConfirmed)); // BR15, BR16, BR14

        if (order.Payment != null)
        {
            var strategy = _payments.Get(order.PaymentMethod);
            if (to == OrderStatus.Cancelled)
            {
                // BR16: an online-paid order that is cancelled is refunded in full (simulated); COD has nothing to refund.
                var refund = strategy.Refund(order.Payment);
                order.Payment.Status = refund.Status;
                order.Payment.UpdatedAt = now;
            }
            else if (to == OrderStatus.Delivered && order.PaymentMethod == PaymentMethods.Cod)
            {
                order.Payment.Status = PaymentStatus.CashCollected;
                order.Payment.UpdatedAt = now;
            }
            else if (to == OrderStatus.Failed && order.PaymentMethod == PaymentMethods.Cod)
            {
                order.Payment.Status = PaymentStatus.Voided; // assumption A-02: no cash to collect, no automatic refund online
                order.Payment.UpdatedAt = now;
            }
        }
        await _db.SaveChangesAsync();
        return order;
    }

    // ---------------------------------------------------------------- queries

    public async Task<Order> LoadOrderAsync(int id) =>
        await _db.Orders.Include(o => o.Lines).Include(o => o.History).Include(o => o.Payment)
            .Include(o => o.Hub).Include(o => o.Voucher)
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Id == id)
        ?? throw new BusinessRuleException("FR19", "Order not found.");

    public Task<List<Order>> CustomerOrdersAsync(string customerId) =>
        _db.Orders.IgnoreQueryFilters().Include(o => o.Hub).Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.Id).ToListAsync();

    public Task<List<Order>> KitchenBoardAsync(int hubId)
    {
        var states = new[] { OrderStatus.Placed, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready };
        return _db.Orders.Include(o => o.Lines).Where(o => o.HubId == hubId && states.Contains(o.Status))
            .OrderBy(o => o.Id).ToListAsync();
    }

    public Task<List<Order>> ReadyForPickupAsync() =>
        _db.Orders.Include(o => o.Hub).Include(o => o.Lines).Where(o => o.Status == OrderStatus.Ready)
            .OrderBy(o => o.Id).ToListAsync();

    public Task<List<Order>> ShipperOrdersAsync(string shipperId) =>
        _db.Orders.Include(o => o.Hub).Include(o => o.Lines).Include(o => o.Payment)
            .Where(o => o.ShipperId == shipperId).OrderByDescending(o => o.Id).ToListAsync();

    public Task<List<Order>> ConfirmedOrdersAsync() =>
        _db.Orders.Include(o => o.Hub).Where(o => o.Status == OrderStatus.Confirmed).OrderBy(o => o.Id).ToListAsync();

    // ---------------------------------------------------------------- helpers

    private async Task<List<(MenuItem Item, int Quantity)>> ResolveLinesAsync(int hubId, IReadOnlyList<CartLine> cart)
    {
        var merged = cart.GroupBy(c => c.MenuItemId).Select(g => new CartLine(g.Key, g.Sum(x => x.Quantity))).ToList();
        PricingService.ValidateLines(merged.Select(c => new PricingLine(1, c.Quantity)).ToList());   // BR12 counts first

        var brandIds = await _db.HubBrands.Where(hb => hb.HubId == hubId).Select(hb => hb.BrandId).ToListAsync();
        var ids = merged.Select(c => c.MenuItemId).ToList();
        var items = await _db.MenuItems.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);

        var result = new List<(MenuItem, int)>();
        foreach (var c in merged)
        {
            if (!items.TryGetValue(c.MenuItemId, out var item))
                throw new BusinessRuleException("BR12", "An item in the cart no longer exists.");
            if (!item.IsAvailable)
                throw new BusinessRuleException("BR12", $"{item.Name} is unavailable and cannot be ordered.");
            if (!brandIds.Contains(item.BrandId))
                throw new BusinessRuleException("BR12", $"{item.Name} does not belong to a brand operated by this hub.");
            result.Add((item, c.Quantity));
        }
        return result;
    }

    private static void ApplyPrice(Order o, PriceBreakdown p)
    {
        o.Subtotal = p.Subtotal;
        o.QuietDiscount = p.QuietDiscount;
        o.VoucherDiscount = p.VoucherDiscount;
        o.FoodTotal = p.FoodTotal;
        o.DeliveryFee = p.DeliveryFee;
        o.RushFee = p.RushFee;
        o.RainFee = p.RainFee;
        o.RawTotal = p.RawTotal;
        o.Total = p.Total;
    }
}
