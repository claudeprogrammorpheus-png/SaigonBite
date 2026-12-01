using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Orders;
using SaigonBite.Core.Payments;
using SaigonBite.Core.Pricing;
using SaigonBite.Web.Data;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// One number format everywhere (e.g. 205,000 and coordinates like 10.78), whatever the server's Windows culture is.
// The EN/VI toggle changes the UI text only (UiText), not how numbers are parsed.
var appCulture = new CultureInfo("en-US");
CultureInfo.DefaultThreadCurrentCulture = appCulture;
CultureInfo.DefaultThreadCurrentUICulture = appCulture;

// ---------- Data layer: EF Core Code First (SQLite by default; switch provider for SQL Server) ----------
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=saigonbite.db"));

// ---------- Identity: hashed passwords (PBKDF2) and roles (NFR4, BR18) ----------
builder.Services.AddIdentity<AppUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;          // BR18: at least 8 characters
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
});

// ---------- Business layer (Core) ----------
builder.Services.AddSingleton<IPricingService, PricingService>();
builder.Services.AddSingleton<OrderStateMachine>();
// Payment strategies (BR13). A new method = one new class + one line here; existing classes are not edited (NFR2).
builder.Services.AddScoped<IPaymentStrategy, MoMoPayment>();
builder.Services.AddScoped<IPaymentStrategy, VnPayPayment>();
builder.Services.AddScoped<IPaymentStrategy, CodPayment>();
builder.Services.AddScoped<IPaymentStrategy, ApplePayPayment>();
builder.Services.AddScoped<IPaymentStrategy, PayPalPayment>();
builder.Services.AddScoped<IPaymentStrategy, ZaloPayPayment>();   // Change Request (Week 5)
builder.Services.AddScoped<PaymentStrategyFactory>();

// ---------- Application services ----------
builder.Services.AddScoped<IClock, AppClock>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<HubService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<VoucherService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<AccountService>();

// ---------- Presentation layer ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<UiText>();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o => { o.Cookie.HttpOnly = true; o.Cookie.IsEssential = true; o.IdleTimeout = TimeSpan.FromHours(2); });
builder.Services.AddControllersWithViews();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await SeedData.EnsureSeededAsync(scope.ServiceProvider);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(appCulture),
    SupportedCultures = new[] { appCulture },
    SupportedUICultures = new[] { appCulture }
});
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.Run();

public partial class Program { }
