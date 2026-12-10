using System.Net.Http.Json;
using System.Text.Json;
using CategoryProduct.API.Models;
using Microsoft.AspNetCore.Hosting;
using static CategoryProduct.API.Tests.DashboardTestSupport;

namespace CategoryProduct.API.Tests
{
    /// <summary>US1. Each test with data uses its own month so the shared fixture never mixes their orders.</summary>
    public class DashboardSummaryTests : IClassFixture<ApiFactory>
    {
        private readonly ApiFactory _factory;
        public DashboardSummaryTests(ApiFactory factory) => _factory = factory;

        public class EuroFactory : ApiFactory
        {
            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                base.ConfigureWebHost(builder);
                builder.UseSetting("Payments:Currency", "EUR");
            }
        }

        [Fact]
        public async Task NoQuery_DefaultsToLast30DaysEndingToday_WithEveryField()
        {
            using var f = new ApiFactory();
            var admin = await AdminAsync(f);

            var before = TodayUtc();
            var s = await GetSummaryAsync(admin);
            var after = TodayUtc();

            var to = DateOnly.ParseExact(Str(s, "to"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(to == before || to == after, $"to={to} before={before} after={after}");
            Assert.Equal(Iso(to.AddDays(-29)), Str(s, "from"));
            Assert.Equal(30, Int(s, "days"));
            Assert.Equal(JsonValueKind.String, s.GetProperty("generatedAtUtc").ValueKind);
            Assert.True(s.GetProperty("generatedAtUtc").TryGetDateTime(out _));
            Assert.Equal("USD", Str(s, "currency"));
            foreach (var name in new[] { "totalOrders", "paidOrders", "newUsers", "lowStockCount", "lowStockThreshold" })
                Assert.Equal(JsonValueKind.Number, s.GetProperty(name).ValueKind);
            foreach (var name in new[] { "revenue", "refundedTotal", "averageOrderValue" })
                Assert.Equal(JsonValueKind.Number, s.GetProperty(name).ValueKind);
            Assert.Equal(JsonValueKind.Object, s.GetProperty("ordersByStatus").ValueKind);
            Assert.Equal(JsonValueKind.Array, s.GetProperty("topProducts").ValueKind);

            var daily = Daily(s);
            Assert.Equal(30, daily.Count);
            Assert.Equal(Str(s, "from"), Str(daily[0], "date"));
            Assert.Equal(Str(s, "to"), Str(daily[29], "date"));
        }

        [Fact]
        public async Task EmptyDatabase_ReturnsZeros_EmptyTopProducts_AndZeroDays()
        {
            using var f = new ApiFactory();
            var admin = await AdminAsync(f);

            var s = await GetSummaryAsync(admin);

            Assert.Equal(0, Int(s, "totalOrders"));
            Assert.Equal(0, Status(s, "pending"));
            Assert.Equal(0, Status(s, "confirmed"));
            Assert.Equal(0, Status(s, "cancelled"));
            Assert.Equal(0m, Dec(s, "revenue"));
            Assert.Equal(0, Int(s, "paidOrders"));
            Assert.Equal(0m, Dec(s, "refundedTotal"));
            Assert.Equal(0m, Dec(s, "averageOrderValue"));
            Assert.Equal(0, Int(s, "newUsers"));
            Assert.Empty(TopProducts(s));
            var daily = Daily(s);
            Assert.Equal(30, daily.Count);
            Assert.All(daily, d =>
            {
                Assert.Equal(0, Int(d, "orders"));
                Assert.Equal(0m, Dec(d, "revenue"));
            });
        }

        [Fact]
        public async Task StatusCounts_CountOnlyTheRange_AndAlwaysCarryAllThreeKeys()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2001, 3, 1), OrderStatus.Pending);
            await SeedSimpleOrderAsync(_factory, Utc(2001, 3, 15, 12), OrderStatus.Pending);
            await SeedSimpleOrderAsync(_factory, Utc(2001, 3, 10), OrderStatus.Confirmed);
            await SeedSimpleOrderAsync(_factory, Utc(2001, 3, 2), OrderStatus.Cancelled);
            await SeedSimpleOrderAsync(_factory, Utc(2001, 3, 3), OrderStatus.Cancelled);
            await SeedSimpleOrderAsync(_factory, Utc(2001, 3, 31, 23, 59, 59), OrderStatus.Cancelled);
            // Outside the range on both sides.
            await SeedSimpleOrderAsync(_factory, Utc(2001, 2, 28, 23, 59, 59), OrderStatus.Pending);
            await SeedSimpleOrderAsync(_factory, Utc(2001, 4, 1), OrderStatus.Confirmed);
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, RangeQuery("2001-03-01", "2001-03-31"));

            Assert.Equal(2, Status(s, "pending"));
            Assert.Equal(1, Status(s, "confirmed"));
            Assert.Equal(3, Status(s, "cancelled"));
            Assert.Equal(6, Int(s, "totalOrders"));

            var onlyPending = await GetSummaryAsync(admin, RangeQuery("2001-03-15", "2001-03-15"));
            Assert.Equal(1, Status(onlyPending, "pending"));
            Assert.Equal(0, Status(onlyPending, "confirmed"));
            Assert.Equal(0, Status(onlyPending, "cancelled"));
            Assert.Equal(1, Int(onlyPending, "totalOrders"));
        }

        [Fact]
        public async Task Revenue_IsPaidOnly_RefundedSeparate_UnpaidNowhere()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2002, 3, 1), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 100.10m);
            await SeedSimpleOrderAsync(_factory, Utc(2002, 3, 2), OrderStatus.Pending, OrderPaymentStatus.Paid, 50.25m);
            await SeedSimpleOrderAsync(_factory, Utc(2002, 3, 3), OrderStatus.Pending, OrderPaymentStatus.Unpaid, 999m);
            await SeedSimpleOrderAsync(_factory, Utc(2002, 3, 4), OrderStatus.Confirmed, OrderPaymentStatus.Unpaid, 7m);
            await SeedSimpleOrderAsync(_factory, Utc(2002, 3, 5), OrderStatus.Cancelled, OrderPaymentStatus.Refunded, 80.00m);
            await SeedSimpleOrderAsync(_factory, Utc(2002, 3, 6), OrderStatus.Cancelled, OrderPaymentStatus.Refunded, 20.50m);
            await SeedSimpleOrderAsync(_factory, Utc(2002, 3, 7), OrderStatus.Cancelled, OrderPaymentStatus.Unpaid, 3m);
            await SeedSimpleOrderAsync(_factory, Utc(2002, 4, 1), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 1000m);
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, RangeQuery("2002-03-01", "2002-03-31"));

            Assert.Equal(150.35m, Dec(s, "revenue"));
            Assert.Equal(2, Int(s, "paidOrders"));
            Assert.Equal(100.50m, Dec(s, "refundedTotal"));
            // 150.35 / 2 = 75.175 -> 75.18 (midpoint away from zero).
            Assert.Equal(75.18m, Dec(s, "averageOrderValue"));
            Assert.Equal(7, Int(s, "totalOrders"));
        }

        [Fact]
        public async Task AverageOrderValue_IsRoundedToTwoDecimals_AndZeroWithoutPaidOrders()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2003, 3, 1), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 30m);
            await SeedSimpleOrderAsync(_factory, Utc(2003, 3, 2), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 30m);
            await SeedSimpleOrderAsync(_factory, Utc(2003, 3, 3), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 40m);
            await SeedSimpleOrderAsync(_factory, Utc(2003, 5, 1), OrderStatus.Pending, OrderPaymentStatus.Unpaid, 25m);
            var admin = await AdminAsync(_factory);

            var paid = await GetSummaryAsync(admin, RangeQuery("2003-03-01", "2003-03-31"));
            Assert.Equal(100m, Dec(paid, "revenue"));
            Assert.Equal(3, Int(paid, "paidOrders"));
            Assert.Equal(33.33m, Dec(paid, "averageOrderValue"));

            var unpaid = await GetSummaryAsync(admin, RangeQuery("2003-05-01", "2003-05-31"));
            Assert.Equal(1, Int(unpaid, "totalOrders"));
            Assert.Equal(0, Int(unpaid, "paidOrders"));
            Assert.Equal(0m, Dec(unpaid, "revenue"));
            Assert.Equal(0m, Dec(unpaid, "averageOrderValue"));
        }

        [Fact]
        public async Task NewUsers_CountsOnlyUsersCreatedInTheRange_NeverNull()
        {
            await SeedUserAsync(_factory, Utc(2004, 3, 1));
            await SeedUserAsync(_factory, Utc(2004, 3, 31, 23, 59, 59));
            await SeedUserAsync(_factory, Utc(2004, 2, 29, 23, 59, 59));
            await SeedUserAsync(_factory, Utc(2004, 4, 1));
            await SeedUserAsync(_factory, null);
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, RangeQuery("2004-03-01", "2004-03-31"));

            Assert.Equal(2, Int(s, "newUsers"));
        }

        [Fact]
        public async Task LowStockCount_EqualsTheLowStockEndpoint_ThresholdIsNotLow()
        {
            using var f = new ApiFactory(); // seeded: 3 products with quantity 1 (low)
            await SeedProductAsync(f, quantity: 0);
            await SeedProductAsync(f, quantity: 4);
            await SeedProductAsync(f, quantity: 5); // == threshold: not low
            await SeedProductAsync(f, quantity: 6);
            var admin = await AdminAsync(f);

            var s = await GetSummaryAsync(admin, RangeQuery("2001-01-01", "2001-01-31"));
            var lowStock = await admin.GetFromJsonAsync<JsonElement>("api/product/low-stock");

            Assert.Equal(5, Int(s, "lowStockCount"));
            Assert.Equal(lowStock.GetProperty("totalCount").GetInt32(), Int(s, "lowStockCount"));
            Assert.Equal(5, Int(s, "lowStockThreshold"));
        }

        [Fact]
        public async Task Currency_IsTheConfiguredPaymentsCurrency()
        {
            using var f = new EuroFactory();
            var admin = await AdminAsync(f);

            var s = await GetSummaryAsync(admin, RangeQuery("2001-01-01", "2001-01-07"));

            Assert.Equal("EUR", Str(s, "currency"));
        }

        [Fact]
        public async Task Response_CarriesNoUserData()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2005, 3, 1), OrderStatus.Pending, OrderPaymentStatus.Paid, 12m);
            var admin = await AdminAsync(_factory);

            var r = await GetSummaryResponseAsync(admin, RangeQuery("2005-03-01", "2005-03-31"));
            var body = await r.Content.ReadAsStringAsync();

            Assert.DoesNotContain(ApiFactory.PlainUserName, body);
            Assert.DoesNotContain("userId", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("email", body, StringComparison.OrdinalIgnoreCase);
        }
    }
}
