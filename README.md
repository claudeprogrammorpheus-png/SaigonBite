# SaigonBite – Cloud-Kitchen Food Delivery Hub

Team F4 · Introduction to Software Engineering · Sem01_2627 · **Tier 3**: ASP.NET Core MVC (.NET 9) + Entity Framework Core Code First + Bootstrap 5.

| Use case | Owner |
|---|---|
| UC1 Manage Menu & Brands (+ user accounts, Report R1) | Nguyễn Lê Toàn Thắng · 524K0028 |
| UC2 Manage Hubs & Capacity (+ vouchers, Report R2) | Võ Hữu Phước · 524V0018 |
| UC3 Place and Manage Orders (+ pricing & payment module, deliveries) | Hà Văn Thành Đạt · 523V0007 |

## Run it

Requirements: .NET 9 SDK.

```bash
dotnet run --project src/SaigonBite.Web --urls http://localhost:5080
```

On first start the app applies the EF Core migrations, creates `saigonbite.db` (SQLite) and loads demo data:
3 hubs (District 1 at 20% load, Binh Thanh 70%, Thu Duc 95% = full), 4 brands, 12 menu items, 3 vouchers and
about 80 orders over the last two weeks for the reports. Delete `src/SaigonBite.Web/saigonbite.db` to reset.

To use SQL Server instead of SQLite: add the `Microsoft.EntityFrameworkCore.SqlServer` package, replace `UseSqlite` with
`UseSqlServer` in `Program.cs`, set the connection string in `appsettings.json`, and recreate the migration.

### Demo accounts (test data, local use only)

| Role | Login | Password |
|---|---|---|
| System Admin | admin@saigonbite.test | Admin@2026 |
| Kitchen Staff (Hub District 1) | kitchen.d1@saigonbite.test | Kitchen@2026 |
| Kitchen Staff (Binh Thanh / Thu Duc) | kitchen.bt@saigonbite.test / kitchen.td@saigonbite.test | Kitchen@2026 |
| Shipper | shipper1@saigonbite.test / shipper2@saigonbite.test | Shipper@2026 |
| Local Customer | 0901234567 | Customer@2026 |
| Foreign Tourist | tourist@saigonbite.test | Tourist@2026 |

New customers can register: Local (Vietnamese phone, simulated SMS code) or Tourist (passport + email, simulated email code).
The code is shown on screen.

Demo tips: Admin → Dashboard can switch the **heavy-rain flag** (BR5) and set a **demo clock** (e.g. 12:00) to show the
rush-hour surcharge (BR4). Choose "Landmark 81" at checkout from Hub District 1 with 2× Phở bò tái + Bánh mì thịt + Trà đào
to reproduce the worked example (S 200,000 → total 205,000 VND).

## Tests

```bash
dotnet test tests/SaigonBite.Tests
```

88 tests: T-01…T-30 and X-01…X-05 EP/BVA of BR1–BR12 and BR14, T-31…T-35 invalid order-state transitions (BR15), state, payment,
registration and performance tests, and 11 integration tests on an in-memory SQLite database. Test IDs match the Team
Workbook. Results: `docs/test-results.txt`. 53 end-to-end checks (E-01…E-53) of the running app for every role are in
`tools/e2e_check.py` (start the app on a fresh database first; results: `docs/e2e-results.txt`).

> Windows note: if the folder path is very long, the build can fail with "Could not copy … runtimeconfig.json"
> (260-character path limit). Clone the repository to a short path such as `C:\SaigonBite`, or run
> `dotnet test tests/SaigonBite.Tests -o C:\sbt`.

## Architecture (MVC, three layers)

```
src/SaigonBite.Core     Business rules, no database or UI
  Pricing/PricingService.cs        BR1–BR12 (calculation order BR10, rounding BR11)
  Orders/OrderStateMachine.cs      BR15 lifecycle + guards (BR14 cash, BR16 reason)
  Payments/Payments.cs             IPaymentStrategy, 6 strategies (ZaloPay = CR), PaymentStrategyFactory (BR13, BR14)
  Accounts/RegistrationRules.cs    BR18
  Domain/                          Entities and enums
src/SaigonBite.Web      Presentation + data access
  Controllers/                     HTTP only; [Authorize(Roles = …)] per role (NFR4)
  Views/                           Razor + Bootstrap 5 grid, EN/VI toggle (NFR3)
  Services/                        OrderService, HubService, MenuService, VoucherService, ReportService, AccountService
  Data/                            AppDbContext (EF Core Code First, soft-delete filters), Migrations, SeedData
tests/SaigonBite.Tests  xUnit
```

## Adding a payment method (Change Request)

1. Add one class in `src/SaigonBite.Core/Payments/` that derives from `OnlinePaymentStrategy` (or implements `IPaymentStrategy`) and sets `Method`, `DisplayName` and `Group`.
2. Register it with one line in `Program.cs`: `builder.Services.AddScoped<IPaymentStrategy, NewPayment>();`
3. Nothing else: the checkout page lists every registered strategy automatically (an icon can be added to `Views/Order/Checkout.cshtml` if wanted).

No existing payment class is edited (NFR2). This is how the Week 5 Change Request was done: `ZaloPayPayment`
(Local Customers) in `src/SaigonBite.Core/Payments/ZaloPayPayment.cs` plus one line in `Program.cs`; tests `P-05`, `E-51`…`E-53`.
