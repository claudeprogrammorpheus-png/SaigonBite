using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Core.Orders;
using SaigonBite.Core.Pricing;

namespace SaigonBite.Web.Data;

/// <summary>
/// Demo data. Test accounts (test values for this local app only) — also listed in README.md:
///   admin@saigonbite.test / Admin@2026          System Admin
///   kitchen.d1@saigonbite.test / Kitchen@2026   Kitchen Staff, Hub District 1 (also .bt and .td)
///   shipper1@saigonbite.test / Shipper@2026     Shipper (also shipper2)
///   0901234567 / Customer@2026                  Local Customer
///   tourist@saigonbite.test / Tourist@2026      Foreign Tourist
/// </summary>
public static class SeedData
{
    public const string AdminEmail = "admin@saigonbite.test";

    public static async Task EnsureSeededAsync(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var clock = sp.GetRequiredService<IClock>();

        await db.Database.MigrateAsync();
        foreach (var r in new[] { Roles.Customer, Roles.KitchenStaff, Roles.Shipper, Roles.Admin })
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        if (!await db.SystemSettings.AnyAsync()) db.SystemSettings.Add(new SystemSetting { Id = 1 });
        if (await db.Hubs.IgnoreQueryFilters().AnyAsync()) { await db.SaveChangesAsync(); return; }

        // ---------- brands and menu (UC1) ----------
        var pho = new Brand { Name = "Pho Express", Category = "Noodles" };
        var banhMi = new Brand { Name = "Banh Mi Corner", Category = "Bread" };
        var green = new Brand { Name = "Green Bowl", Category = "Salad" };
        var com = new Brand { Name = "Com Tam Saigon", Category = "Rice" };
        db.Brands.AddRange(pho, banhMi, green, com);
        var items = new[]
        {
            new MenuItem { Brand = pho, Name = "Phở bò tái", Category = "Noodles", Price = 65_000 },
            new MenuItem { Brand = pho, Name = "Phở gà", Category = "Noodles", Price = 60_000 },
            new MenuItem { Brand = pho, Name = "Bún bò Huế", Category = "Noodles", Price = 70_000 },
            new MenuItem { Brand = banhMi, Name = "Bánh mì thịt", Category = "Bread", Price = 35_000 },
            new MenuItem { Brand = banhMi, Name = "Bánh mì chả cá", Category = "Bread", Price = 40_000, IsAvailable = false },
            new MenuItem { Brand = banhMi, Name = "Bánh mì ốp la", Category = "Bread", Price = 30_000 },
            new MenuItem { Brand = green, Name = "Salad bowl", Category = "Salad", Price = 55_000 },
            new MenuItem { Brand = green, Name = "Gỏi cuốn (4 pcs)", Category = "Salad", Price = 45_000 },
            new MenuItem { Brand = green, Name = "Trà đào", Category = "Drinks", Price = 35_000 },
            new MenuItem { Brand = com, Name = "Cơm tấm sườn", Category = "Rice", Price = 60_000 },
            new MenuItem { Brand = com, Name = "Cơm gà xối mỡ", Category = "Rice", Price = 65_000 },
            new MenuItem { Brand = com, Name = "Cà phê sữa đá", Category = "Drinks", Price = 29_000 },
        };
        db.MenuItems.AddRange(items);

        // ---------- hubs (UC2) ----------
        var d1 = new Hub { Name = "Hub District 1", Address = "22 Ly Tu Trong, District 1", Latitude = 10.7797, Longitude = 106.6990, KitchenCapacity = 10 };
        var bt = new Hub { Name = "Hub Binh Thanh", Address = "208 Nguyen Huu Canh, Binh Thanh", Latitude = 10.7930, Longitude = 106.7180, KitchenCapacity = 10 };
        var td = new Hub { Name = "Hub Thu Duc", Address = "1 Vo Van Ngan, Thu Duc", Latitude = 10.8494, Longitude = 106.7537, KitchenCapacity = 20 };
        d1.HubBrands = new() { new() { Brand = pho }, new() { Brand = banhMi }, new() { Brand = green } };
        bt.HubBrands = new() { new() { Brand = pho }, new() { Brand = green }, new() { Brand = com } };
        td.HubBrands = new() { new() { Brand = banhMi }, new() { Brand = com } };
        db.Hubs.AddRange(d1, bt, td);

        // ---------- vouchers ----------
        var today = clock.Now.Date;
        db.Vouchers.AddRange(
            new Voucher { Code = "WELCOME10", Type = VoucherType.Percent, Value = 10, MaxDiscount = 30_000, MinSubtotal = 100_000, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(60) },
            new Voucher { Code = "SAVE20K", Type = VoucherType.Fixed, Value = 20_000, MinSubtotal = 80_000, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(60) },
            new Voucher { Code = "OCTOBER15", Type = VoucherType.Percent, Value = 15, MaxDiscount = 50_000, MinSubtotal = 150_000, ValidFrom = today.AddDays(-60), ValidTo = today.AddDays(-25) });
        await db.SaveChangesAsync();

        // ---------- accounts ----------
        async Task<AppUser> Staff(string email, string name, string pwd, AccountType type, string role, int? hubId = null)
        {
            var u = new AppUser { UserName = email, Email = email, EmailConfirmed = true, FullName = name, AccountType = type, HubId = hubId };
            var res = await users.CreateAsync(u, pwd);
            if (!res.Succeeded) throw new InvalidOperationException(string.Join(" ", res.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(u, role);
            return u;
        }
        await Staff(AdminEmail, "System Admin", "Admin@2026", AccountType.Admin, Roles.Admin);
        await Staff("kitchen.d1@saigonbite.test", "Lê Văn Bếp (D1)", "Kitchen@2026", AccountType.KitchenStaff, Roles.KitchenStaff, d1.Id);
        await Staff("kitchen.bt@saigonbite.test", "Phạm Thị Nấu (BT)", "Kitchen@2026", AccountType.KitchenStaff, Roles.KitchenStaff, bt.Id);
        await Staff("kitchen.td@saigonbite.test", "Ngô Minh Chef (TD)", "Kitchen@2026", AccountType.KitchenStaff, Roles.KitchenStaff, td.Id);
        var ship1 = await Staff("shipper1@saigonbite.test", "Trần Văn An", "Shipper@2026", AccountType.Shipper, Roles.Shipper);
        var ship2 = await Staff("shipper2@saigonbite.test", "Võ Thị Bình", "Shipper@2026", AccountType.Shipper, Roles.Shipper);

        var local = new AppUser { UserName = "0901234567", PhoneNumber = "0901234567", PhoneNumberConfirmed = true, FullName = "Nguyễn Văn Khách", AccountType = AccountType.LocalCustomer };
        await users.CreateAsync(local, "Customer@2026");
        await users.AddToRoleAsync(local, Roles.Customer);
        db.LocalCustomerProfiles.Add(new LocalCustomerProfile { UserId = local.Id, Phone = "0901234567" });

        var tourist = new AppUser { UserName = "tourist@saigonbite.test", Email = "tourist@saigonbite.test", EmailConfirmed = true, FullName = "Emma Clarke", AccountType = AccountType.ForeignTourist };
        await users.CreateAsync(tourist, "Tourist@2026");
        await users.AddToRoleAsync(tourist, Roles.Customer);
        db.TouristProfiles.Add(new TouristProfile { UserId = tourist.Id, PassportNo = "C1234567", Nationality = "United Kingdom", Email = "tourist@saigonbite.test", HotelName = "Hotel Rex", Room = "512" });
        await db.SaveChangesAsync();

        // ---------- orders: history for the reports + active orders that set the current hub loads ----------
        var pricing = new PricingService();
        var rnd = new Random(2026);
        var now = clock.Now;
        var menu = items.ToDictionary(i => i.Name);
        var hubItems = new Dictionary<Hub, MenuItem[]>
        {
            [d1] = items.Where(i => new[] { pho, banhMi, green }.Contains(i.Brand) && i.IsAvailable).ToArray(),
            [bt] = items.Where(i => new[] { pho, green, com }.Contains(i.Brand) && i.IsAvailable).ToArray(),
            [td] = items.Where(i => new[] { banhMi, com }.Contains(i.Brand) && i.IsAvailable).ToArray(),
        };
        var points = DeliveryLocations.All;

        Order Make(Hub hub, AppUser customer, CustomerGroup group, DateTime placed, decimal load, OrderStatus final, string method, AppUser? shipper)
        {
            var pool = hubItems[hub];
            var chosen = Enumerable.Range(0, rnd.Next(2, 4)).Select(_ => pool[rnd.Next(pool.Length)]).Distinct().ToList();
            var lines = chosen.Select(i => new OrderLine { MenuItemId = i.Id, ItemName = i.Name, UnitPrice = i.Price, Quantity = rnd.Next(1, 4) }).ToList();
            DeliveryLocation to;
            decimal km;
            do { to = points[rnd.Next(points.Count)]; km = Geo.HaversineKm(hub.Latitude, hub.Longitude, to.Latitude, to.Longitude); } while (km > 8.0m);
            while (lines.Sum(l => l.UnitPrice * l.Quantity) < 50_000) lines[0].Quantity++;
            bool rain = rnd.Next(5) == 0;
            var p = pricing.Calculate(new PricingInput(lines.Select(l => new PricingLine(l.UnitPrice, l.Quantity)).ToList(), load, km, placed, rain));
            if (method == PaymentMethods.Cod && p.Total > 1_000_000m) method = group == CustomerGroup.Local ? PaymentMethods.MoMo : PaymentMethods.PayPal;
            var o = new Order
            {
                CustomerId = customer.Id, CustomerGroup = group, HubId = hub.Id, DeliveryAddress = to.Address,
                DeliveryLatitude = to.Latitude, DeliveryLongitude = to.Longitude, DistanceKm = km, PlacedAt = placed,
                SnapshotLoadPercent = load, SnapshotHeavyRain = rain, PaymentMethod = method, Lines = lines,
                Subtotal = p.Subtotal, QuietDiscount = p.QuietDiscount, VoucherDiscount = 0, FoodTotal = p.FoodTotal,
                DeliveryFee = p.DeliveryFee, RushFee = p.RushFee, RainFee = p.RainFee, RawTotal = p.RawTotal, Total = p.Total
            };
            var path = new List<(OrderStatus To, int Minutes, ActorRole Role, string Actor)> { (OrderStatus.Placed, 0, ActorRole.Customer, customer.Id) };
            int prep = rnd.Next(11, 26);
            if (final == OrderStatus.Cancelled) path.Add((OrderStatus.Cancelled, 2, ActorRole.Customer, customer.Id));
            else
            {
                if (final >= OrderStatus.Confirmed) path.Add((OrderStatus.Confirmed, 2, ActorRole.KitchenStaff, "seed-kitchen"));
                if (final >= OrderStatus.Preparing) path.Add((OrderStatus.Preparing, 4, ActorRole.KitchenStaff, "seed-kitchen"));
                if (final >= OrderStatus.Ready) path.Add((OrderStatus.Ready, 2 + prep, ActorRole.KitchenStaff, "seed-kitchen"));
                if (final >= OrderStatus.OutForDelivery) path.Add((OrderStatus.OutForDelivery, 6 + prep, ActorRole.Shipper, shipper!.Id));
                if (final == OrderStatus.Delivered) path.Add((OrderStatus.Delivered, 30 + prep, ActorRole.Shipper, shipper!.Id));
                if (final == OrderStatus.Failed) path.Add((OrderStatus.Failed, 40 + prep, ActorRole.Shipper, shipper!.Id));
            }
            OrderStatus? prev = null;
            foreach (var step in path)
            {
                o.History.Add(new OrderStatusHistory { FromStatus = prev, ToStatus = step.To, ActorId = step.Actor, ActorRole = step.Role, ChangedAt = placed.AddMinutes(step.Minutes) });
                prev = step.To;
            }
            o.Status = final;
            if (final >= OrderStatus.OutForDelivery && final != OrderStatus.Cancelled) o.ShipperId = shipper!.Id;
            o.Payment = new Payment
            {
                Method = method, Amount = o.Total, CreatedAt = placed,
                Status = method == PaymentMethods.Cod
                    ? final == OrderStatus.Delivered ? PaymentStatus.CashCollected : final is OrderStatus.Cancelled or OrderStatus.Failed ? PaymentStatus.Voided : PaymentStatus.CashPending
                    : final == OrderStatus.Cancelled ? PaymentStatus.Refunded : PaymentStatus.Paid,
                TransactionRef = method == PaymentMethods.Cod ? null : $"{method.ToUpperInvariant()}-SEED{rnd.Next(100000, 999999)}"
            };
            return o;
        }

        string[] localMethods = { PaymentMethods.MoMo, PaymentMethods.VnPay, PaymentMethods.Cod };
        string[] touristMethods = { PaymentMethods.ApplePay, PaymentMethods.PayPal, PaymentMethods.Cod };
        var history = new List<Order>();
        for (int i = 0; i < 48; i++)
        {
            var hub = new[] { d1, bt, td }[i % 3];
            bool isLocal = rnd.Next(3) > 0;
            var day = now.Date.AddDays(-rnd.Next(1, 15));
            var placed = day.AddHours(rnd.Next(9, 21)).AddMinutes(rnd.Next(0, 60));
            decimal load = hub == d1 ? new[] { 10m, 20m, 40m }[rnd.Next(3)] : hub == bt ? new[] { 30m, 60m, 70m }[rnd.Next(3)] : new[] { 25m, 55m, 85m }[rnd.Next(3)];
            var final = rnd.Next(12) switch { 0 => OrderStatus.Cancelled, 1 => OrderStatus.Failed, _ => OrderStatus.Delivered };
            history.Add(Make(hub, isLocal ? local : tourist, isLocal ? CustomerGroup.Local : CustomerGroup.Tourist, placed, load, final,
                isLocal ? localMethods[rnd.Next(3)] : touristMethods[rnd.Next(3)], rnd.Next(2) == 0 ? ship1 : ship2));
        }
        // Active orders today: D1 2/10 = 20% (quiet), BT 7/10 = 70%, TD 19/20 = 95% (refuses new orders).
        void Active(Hub hub, int confirmed, int preparing, int placed, int ready)
        {
            for (int i = 0; i < confirmed; i++) history.Add(Make(hub, local, CustomerGroup.Local, now.AddMinutes(-20 - i), 40m, OrderStatus.Confirmed, PaymentMethods.MoMo, null));
            for (int i = 0; i < preparing; i++) history.Add(Make(hub, tourist, CustomerGroup.Tourist, now.AddMinutes(-35 - i), 40m, OrderStatus.Preparing, PaymentMethods.PayPal, null));
            for (int i = 0; i < placed; i++) history.Add(Make(hub, local, CustomerGroup.Local, now.AddMinutes(-5 - i), 40m, OrderStatus.Placed, PaymentMethods.Cod, null));
            for (int i = 0; i < ready; i++) history.Add(Make(hub, tourist, CustomerGroup.Tourist, now.AddMinutes(-40 - i), 40m, OrderStatus.Ready, PaymentMethods.Cod, null));
        }
        Active(d1, 1, 1, 1, 1);
        Active(bt, 4, 3, 0, 1);
        Active(td, 10, 9, 0, 0);
        db.Orders.AddRange(history);
        await db.SaveChangesAsync();
    }
}
