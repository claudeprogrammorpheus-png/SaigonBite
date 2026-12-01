using System.Security.Claims;
using System.Text.Json;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;
using SaigonBite.Web.Services;

namespace SaigonBite.Web.Infrastructure;

/// <summary>Cart kept in the session: one hub per cart (FR7).</summary>
public class Cart
{
    public int? HubId { get; set; }
    public Dictionary<int, int> Lines { get; set; } = new();
    public string? VoucherCode { get; set; }
    public string? LocationKey { get; set; }

    public List<CartLine> ToLines() => Lines.Select(kv => new CartLine(kv.Key, kv.Value)).ToList();
    public int Count => Lines.Values.Sum();
}

public static class CartSession
{
    private const string Key = "sb_cart";

    public static Cart GetCart(this ISession session)
    {
        var json = session.GetString(Key);
        return string.IsNullOrEmpty(json) ? new Cart() : JsonSerializer.Deserialize<Cart>(json) ?? new Cart();
    }

    public static void SaveCart(this ISession session, Cart cart) => session.SetString(Key, JsonSerializer.Serialize(cart));
    public static void ClearCart(this ISession session) => session.Remove(Key);
}

public static class UserExtensions
{
    public static string Id(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
}

/// <summary>English / Vietnamese UI text (NFR3). The language is kept in a cookie and switched from the navbar.</summary>
public class UiText
{
    public const string Cookie = "sb_lang";
    private readonly IHttpContextAccessor _http;
    public UiText(IHttpContextAccessor http) => _http = http;

    public string Lang => _http.HttpContext?.Request.Cookies[Cookie] == "vi" ? "vi" : "en";

    public string this[string key] => Texts.TryGetValue(key, out var t) ? (Lang == "vi" ? t.Vi : t.En) : key;

    public static string StatusText(OrderStatus s) => s == OrderStatus.OutForDelivery ? "Out for Delivery" : s.ToString();

    private static readonly Dictionary<string, (string En, string Vi)> Texts = new()
    {
        ["OrderFood"] = ("Order food", "Đặt món"),
        ["MyOrders"] = ("My orders", "Đơn của tôi"),
        ["KitchenBoard"] = ("Kitchen board", "Bảng bếp"),
        ["Deliveries"] = ("Deliveries", "Giao hàng"),
        ["Dashboard"] = ("Dashboard", "Tổng quan"),
        ["MenuBrands"] = ("Menu & Brands", "Thực đơn & Thương hiệu"),
        ["Hubs"] = ("Hubs", "Hub"),
        ["Vouchers"] = ("Vouchers", "Voucher"),
        ["Users"] = ("Users", "Người dùng"),
        ["Reports"] = ("Reports", "Báo cáo"),
        ["Settings"] = ("Settings", "Cài đặt"),
        ["Orders"] = ("Orders", "Đơn hàng"),
        ["Login"] = ("Log in", "Đăng nhập"),
        ["Logout"] = ("Log out", "Đăng xuất"),
        ["Register"] = ("Register", "Đăng ký"),
        ["RegisterLocal"] = ("Register (Vietnamese phone)", "Đăng ký (số điện thoại Việt Nam)"),
        ["RegisterTourist"] = ("Register (tourist, passport)", "Đăng ký (khách du lịch, hộ chiếu)"),
        ["ChooseHub"] = ("Choose a hub and order", "Chọn hub và đặt món"),
        ["Quiet"] = ("Quiet · 10% off", "Vắng · giảm 10%"),
        ["Busy"] = ("Normal", "Bình thường"),
        ["Full"] = ("Full · not accepting orders", "Đầy · tạm ngưng nhận đơn"),
        ["Load"] = ("Load", "Tải"),
        ["Add"] = ("Add", "Thêm"),
        ["Unavailable"] = ("Unavailable", "Tạm hết"),
        ["YourCart"] = ("Your cart", "Giỏ hàng"),
        ["Subtotal"] = ("Subtotal S", "Tạm tính S"),
        ["Checkout"] = ("Go to checkout", "Thanh toán"),
        ["DeliveryAddress"] = ("Delivery address", "Địa chỉ giao hàng"),
        ["Voucher"] = ("Voucher (one per order)", "Voucher (một mã mỗi đơn)"),
        ["Apply"] = ("Apply", "Áp dụng"),
        ["PaymentMethod"] = ("Payment method", "Phương thức thanh toán"),
        ["PriceBreakdown"] = ("Price breakdown (order of calculation BR10)", "Chi tiết giá (thứ tự tính BR10)"),
        ["Total"] = ("Total (rounded to 1,000)", "Tổng (làm tròn 1.000)"),
        ["PlaceOrder"] = ("Place order", "Đặt hàng"),
        ["Status"] = ("Status", "Trạng thái"),
        ["History"] = ("Status history", "Lịch sử trạng thái"),
        ["Cancel"] = ("Cancel order", "Hủy đơn"),
        ["EditItems"] = ("Edit items", "Sửa món"),
        ["Save"] = ("Save", "Lưu"),
        ["Delete"] = ("Delete", "Xóa"),
        ["Edit"] = ("Edit", "Sửa"),
        ["New"] = ("New", "Thêm mới"),
        ["Back"] = ("Back", "Quay lại"),
        ["Revenue"] = ("R1 · Revenue report", "R1 · Báo cáo doanh thu"),
        ["HubUtilization"] = ("R2 · Hub utilization report", "R2 · Báo cáo hiệu suất hub"),
        ["From"] = ("From", "Từ ngày"),
        ["To"] = ("To", "Đến ngày"),
        ["Run"] = ("Run report", "Xem báo cáo"),
        ["Welcome"] = ("Cloud-kitchen food delivery for Saigon", "Giao đồ ăn từ bếp đám mây cho Sài Gòn"),
    };
}
