using SaigonBite.Core.Domain;

namespace SaigonBite.Web.Infrastructure;

public static class ViewHelpers
{
    public static string Vnd(decimal amount) => $"{amount:#,0} ₫";

    public static string Signed(decimal amount, bool negative) =>
        amount == 0 ? "0 ₫" : (negative ? "− " : "+ ") + Vnd(amount);

    public static string StatusClass(OrderStatus s) => s switch
    {
        OrderStatus.Placed => "bg-secondary",
        OrderStatus.Confirmed => "bg-info text-dark",
        OrderStatus.Preparing => "bg-warning text-dark",
        OrderStatus.Ready => "bg-primary",
        OrderStatus.OutForDelivery => "bg-dark",
        OrderStatus.Delivered => "bg-success",
        OrderStatus.Cancelled => "bg-danger",
        _ => "bg-danger-subtle text-danger"
    };

    public static string LoadClass(decimal load) => load < 30 ? "bg-success" : load < 90 ? "bg-warning" : "bg-danger";

    public static string MethodName(string method) => method switch
    {
        "ApplePay" => "Apple Pay",
        "COD" => "Cash on delivery",
        _ => method
    };
}
