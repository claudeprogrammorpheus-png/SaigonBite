using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;

namespace SaigonBite.Core.Orders;

/// <summary>
/// Order lifecycle (section C, BR15). Any transition not listed is invalid and is rejected here, in the business
/// layer, not only hidden in the UI. Owner: 523V0007.
/// </summary>
public class OrderStateMachine
{
    private static readonly Dictionary<(OrderStatus From, OrderStatus To), ActorRole[]> Allowed = new()
    {
        [(OrderStatus.Placed, OrderStatus.Confirmed)] = new[] { ActorRole.KitchenStaff },
        [(OrderStatus.Placed, OrderStatus.Cancelled)] = new[] { ActorRole.Customer, ActorRole.KitchenStaff },
        [(OrderStatus.Confirmed, OrderStatus.Preparing)] = new[] { ActorRole.KitchenStaff },
        [(OrderStatus.Confirmed, OrderStatus.Cancelled)] = new[] { ActorRole.Customer, ActorRole.Admin },
        [(OrderStatus.Preparing, OrderStatus.Ready)] = new[] { ActorRole.KitchenStaff },
        [(OrderStatus.Ready, OrderStatus.OutForDelivery)] = new[] { ActorRole.Shipper },
        [(OrderStatus.OutForDelivery, OrderStatus.Delivered)] = new[] { ActorRole.Shipper },
        [(OrderStatus.OutForDelivery, OrderStatus.Failed)] = new[] { ActorRole.Shipper },
    };

    public static readonly OrderStatus[] TerminalStates = { OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Failed };

    public bool CanMove(OrderStatus from, OrderStatus to, ActorRole role) =>
        Allowed.TryGetValue((from, to), out var roles) && roles.Contains(role);

    public IEnumerable<OrderStatus> NextStates(OrderStatus from, ActorRole role) =>
        Allowed.Where(kv => kv.Key.From == from && kv.Value.Contains(role)).Select(kv => kv.Key.To);

    /// <summary>Throws when the move is not in the state machine for this actor.</summary>
    public void EnsureCanMove(OrderStatus from, OrderStatus to, ActorRole role)
    {
        if (!CanMove(from, to, role))
            throw new BusinessRuleException("BR15", $"{role} cannot move an order from {from} to {to}.");
    }

    /// <summary>
    /// Checks the guard conditions of the transitions (who exactly may act) and records the change.
    /// </summary>
    public OrderStatusHistory Move(Order order, OrderStatus to, TransitionContext ctx)
    {
        EnsureCanMove(order.Status, to, ctx.Role);

        switch (ctx.Role)
        {
            case ActorRole.KitchenStaff when ctx.StaffHubId != order.HubId:
                throw new BusinessRuleException("BR15", "Kitchen Staff can only act on orders of their own hub.");
            case ActorRole.Customer when ctx.ActorId != order.CustomerId:
                throw new BusinessRuleException("BR15", "Customers can only act on their own orders.");
        }

        if (order.Status == OrderStatus.Placed && to == OrderStatus.Cancelled && ctx.Role == ActorRole.KitchenStaff
            && string.IsNullOrWhiteSpace(ctx.Reason))
            throw new BusinessRuleException("BR16", "Kitchen Staff must give a reason to reject an order.");

        if (to == OrderStatus.OutForDelivery)
        {
            if (!string.IsNullOrEmpty(order.ShipperId) && order.ShipperId != ctx.ActorId)
                throw new BusinessRuleException("BR15", "This order is already assigned to another shipper.");
            order.ShipperId = ctx.ActorId; // a shipper is assigned (assumption A-01: first come, first served)
        }

        if (to is OrderStatus.Delivered or OrderStatus.Failed && order.ShipperId != ctx.ActorId)
            throw new BusinessRuleException("BR15", "Only the assigned shipper can complete this delivery.");

        if (to == OrderStatus.Delivered && order.PaymentMethod == PaymentMethods.Cod && !ctx.CashConfirmed)
            throw new BusinessRuleException("BR14", "Confirm that the cash was collected before marking the order Delivered.");

        var history = new OrderStatusHistory
        {
            OrderId = order.Id,
            FromStatus = order.Status,
            ToStatus = to,
            ActorId = ctx.ActorId,
            ActorRole = ctx.Role,
            ChangedAt = ctx.At,
            Reason = ctx.Reason
        };
        order.Status = to;
        if (!string.IsNullOrWhiteSpace(ctx.Reason)) order.Reason = ctx.Reason;
        order.History.Add(history);
        return history;
    }
}

public record TransitionContext(string ActorId, ActorRole Role, DateTime At, int? StaffHubId = null,
                                string? Reason = null, bool CashConfirmed = false);

public static class PaymentMethods
{
    public const string MoMo = "MoMo";
    public const string VnPay = "VNPay";
    public const string Cod = "COD";
    public const string ApplePay = "ApplePay";
    public const string PayPal = "PayPal";
}
