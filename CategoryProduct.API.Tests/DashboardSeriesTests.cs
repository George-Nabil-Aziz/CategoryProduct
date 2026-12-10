using System.Globalization;
using CategoryProduct.API.Models;
using static CategoryProduct.API.Tests.DashboardTestSupport;

namespace CategoryProduct.API.Tests
{
    /// <summary>US3: the daily series has one ascending entry per day, gaps filled, consistent with the totals.</summary>
    public class DashboardSeriesTests : IClassFixture<ApiFactory>
    {
        private readonly ApiFactory _factory;
        public DashboardSeriesTests(ApiFactory factory) => _factory = factory;

        [Fact]
        public async Task Gaps_AreFilledWithZeroEntries_Ascending()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2011, 3, 1, 9), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 10m);
            await SeedSimpleOrderAsync(_factory, Utc(2011, 3, 4, 18), OrderStatus.Pending, OrderPaymentStatus.Unpaid, 5m);
            var admin = await AdminAsync(_factory);

            var daily = Daily(await GetSummaryAsync(admin, RangeQuery("2011-03-01", "2011-03-05")));

            Assert.Equal(new[] { "2011-03-01", "2011-03-02", "2011-03-03", "2011-03-04", "2011-03-05" },
                daily.Select(d => Str(d, "date")).ToArray());
            Assert.Equal(new[] { 1, 0, 0, 1, 0 }, daily.Select(d => Int(d, "orders")).ToArray());
            Assert.Equal(new[] { 10m, 0m, 0m, 0m, 0m }, daily.Select(d => Dec(d, "revenue")).ToArray());
        }

        [Fact]
        public async Task SameDay_CountsEveryStatus_RevenueOnlyPaid_AndSumsMatchTheTotals()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2011, 4, 10, 8), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 1.00m);
            await SeedSimpleOrderAsync(_factory, Utc(2011, 4, 11, 1), OrderStatus.Pending, OrderPaymentStatus.Paid, 10.50m);
            await SeedSimpleOrderAsync(_factory, Utc(2011, 4, 11, 2), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 20.25m);
            await SeedSimpleOrderAsync(_factory, Utc(2011, 4, 11, 3), OrderStatus.Cancelled, OrderPaymentStatus.Refunded, 7m);
            await SeedSimpleOrderAsync(_factory, Utc(2011, 4, 11, 4), OrderStatus.Pending, OrderPaymentStatus.Unpaid, 3m);
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, RangeQuery("2011-04-10", "2011-04-12"));
            var daily = Daily(s);

            var day = daily.Single(d => Str(d, "date") == "2011-04-11");
            Assert.Equal(4, Int(day, "orders"));
            Assert.Equal(30.75m, Dec(day, "revenue"));
            Assert.Equal(5, Int(s, "totalOrders"));
            Assert.Equal(31.75m, Dec(s, "revenue"));
            Assert.Equal(Int(s, "totalOrders"), daily.Sum(d => Int(d, "orders")));
            Assert.Equal(Dec(s, "revenue"), daily.Sum(d => Dec(d, "revenue")));
            Assert.Equal(Int(s, "totalOrders"),
                Status(s, "pending") + Status(s, "confirmed") + Status(s, "cancelled"));
        }

        [Fact]
        public async Task FirstAndLastSecondOfADay_FallOnThatDate()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2011, 5, 2));
            await SeedSimpleOrderAsync(_factory, Utc(2011, 5, 2, 23, 59, 59));
            var admin = await AdminAsync(_factory);

            var daily = Daily(await GetSummaryAsync(admin, RangeQuery("2011-05-01", "2011-05-03")));

            Assert.Equal(new[] { 0, 2, 0 }, daily.Select(d => Int(d, "orders")).ToArray());
        }

        [Fact]
        public async Task MaximumRange_Has366ConsecutiveEntries()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2012, 7, 1, 12), OrderStatus.Pending, OrderPaymentStatus.Paid, 4m);
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, RangeQuery("2012-01-01", "2012-12-31")); // 2012 is a leap year
            var daily = Daily(s);

            Assert.Equal(366, daily.Count);
            var dates = daily.Select(d => DateOnly.ParseExact(Str(d, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture))
                .ToList();
            Assert.Equal(new DateOnly(2012, 1, 1), dates[0]);
            Assert.Equal(new DateOnly(2012, 12, 31), dates[^1]);
            for (var i = 1; i < dates.Count; i++)
                Assert.Equal(dates[i - 1].AddDays(1), dates[i]);
            Assert.Equal(1, daily.Sum(d => Int(d, "orders")));
            Assert.Equal(4m, daily.Sum(d => Dec(d, "revenue")));
        }
    }
}
