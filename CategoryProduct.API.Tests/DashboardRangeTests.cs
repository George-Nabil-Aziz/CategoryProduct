using System.Globalization;
using System.Net;
using CategoryProduct.API.Models;
using static CategoryProduct.API.Tests.DashboardTestSupport;

namespace CategoryProduct.API.Tests
{
    /// <summary>US2: range defaults, inclusive UTC boundaries, validation of from/to/top.</summary>
    public class DashboardRangeTests : IClassFixture<ApiFactory>
    {
        private readonly ApiFactory _factory;
        public DashboardRangeTests(ApiFactory factory) => _factory = factory;

        private static DateOnly ParseDate(string value) =>
            DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        private async Task AssertBadRequestWithKeyAsync(string query, string key)
        {
            var admin = await AdminAsync(_factory);
            var r = await GetSummaryResponseAsync(admin, query);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Contains(key, await CartOrderTestHelpers.ErrorKeysAsync(r));
        }

        [Fact]
        public async Task Boundaries_AreInclusiveUtcCalendarDays()
        {
            await SeedSimpleOrderAsync(_factory, Utc(2010, 10, 31, 23, 59, 59)); // out
            await SeedSimpleOrderAsync(_factory, Utc(2010, 11, 1));              // in
            await SeedSimpleOrderAsync(_factory, Utc(2010, 11, 7, 23, 59, 59)); // in
            await SeedSimpleOrderAsync(_factory, Utc(2010, 11, 8));              // out
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, RangeQuery("2010-11-01", "2010-11-07"));

            Assert.Equal(7, Int(s, "days"));
            Assert.Equal("2010-11-01", Str(s, "from"));
            Assert.Equal("2010-11-07", Str(s, "to"));
            Assert.Equal(2, Int(s, "totalOrders"));
        }

        [Fact]
        public async Task OnlyFrom_EndsToday()
        {
            var admin = await AdminAsync(_factory);
            var from = TodayUtc().AddDays(-9);

            var before = TodayUtc();
            var s = await GetSummaryAsync(admin, "?from=" + Iso(from));
            var after = TodayUtc();

            var to = ParseDate(Str(s, "to"));
            Assert.True(to == before || to == after, $"to={to} before={before} after={after}");
            Assert.Equal(Iso(from), Str(s, "from"));
            Assert.Equal(to.DayNumber - from.DayNumber + 1, Int(s, "days"));
        }

        [Fact]
        public async Task OnlyTo_StartsTwentyNineDaysEarlier()
        {
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, "?to=2010-06-30");

            Assert.Equal("2010-06-01", Str(s, "from"));
            Assert.Equal("2010-06-30", Str(s, "to"));
            Assert.Equal(30, Int(s, "days"));
            Assert.Equal(30, Daily(s).Count);
        }

        [Fact]
        public Task FromAfterTo_Returns400_KeyFrom() =>
            AssertBadRequestWithKeyAsync(RangeQuery("2010-11-08", "2010-11-07"), "from");

        [Fact]
        public Task RangeOf367Days_Returns400_KeyTo() =>
            AssertBadRequestWithKeyAsync(RangeQuery("2005-01-01", "2006-01-02"), "to");

        [Fact]
        public async Task RangeOf366Days_IsAccepted()
        {
            var admin = await AdminAsync(_factory);

            var s = await GetSummaryAsync(admin, RangeQuery("2005-01-01", "2006-01-01"));

            Assert.Equal(366, Int(s, "days"));
            Assert.Equal(366, Daily(s).Count);
        }

        [Theory]
        [InlineData("?from=abc", "from")]
        [InlineData("?from=2026-13-40", "from")]
        [InlineData("?from=2026-02-30", "from")]
        [InlineData("?from=2026-11-01T10:00:00", "from")]
        [InlineData("?from=11/01/2026", "from")]
        [InlineData("?from=", "from")]
        [InlineData("?to=abc", "to")]
        [InlineData("?to=2026-11-01T10:00:00", "to")]
        [InlineData("?to=", "to")]
        [InlineData("?from=2026-11-01&to=nope", "to")]
        public Task InvalidDates_Return400_WithTheFieldKey(string query, string key) =>
            AssertBadRequestWithKeyAsync(query, key);

        [Theory]
        [InlineData("0")]
        [InlineData("-1")]
        [InlineData("21")]
        [InlineData("x")]
        [InlineData("1.5")]
        [InlineData("")]
        public Task InvalidTop_Returns400_KeyTop(string top) =>
            AssertBadRequestWithKeyAsync(RangeQuery("2010-01-01", "2010-01-31") + "&top=" + top, "top");

        [Fact]
        public async Task Top_OmittedIsFive_OneAndTwentyAreAccepted()
        {
            var userId = await PlainUserIdAsync(_factory);
            for (var i = 0; i < 6; i++)
            {
                var pid = await SeedProductAsync(_factory);
                await SeedOrderAsync(_factory, userId, Utc(2010, 8, 1 + i), OrderStatus.Pending, OrderPaymentStatus.Unpaid,
                    null, new DashboardSeedItem(pid, "P" + i, 1 + i, 2m));
            }
            var admin = await AdminAsync(_factory);

            var omitted = await GetSummaryAsync(admin, RangeQuery("2010-08-01", "2010-08-31"));
            var one = await GetSummaryAsync(admin, RangeQuery("2010-08-01", "2010-08-31", 1));
            var twenty = await GetSummaryAsync(admin, RangeQuery("2010-08-01", "2010-08-31", 20));

            Assert.Equal(5, TopProducts(omitted).Count);
            Assert.Single(TopProducts(one));
            Assert.Equal(6, TopProducts(twenty).Count);
        }

        [Fact]
        public async Task FutureTo_IsAccepted_WithZeroDays()
        {
            var admin = await AdminAsync(_factory);
            var from = new DateOnly(2090, 1, 1);

            var s = await GetSummaryAsync(admin, RangeQuery(Iso(from), Iso(from.AddDays(9))));

            Assert.Equal(10, Int(s, "days"));
            Assert.All(Daily(s), d =>
            {
                Assert.Equal(0, Int(d, "orders"));
                Assert.Equal(0m, Dec(d, "revenue"));
            });
        }

        [Fact]
        public async Task ToAfterToday_IsAccepted()
        {
            var admin = await AdminAsync(_factory);
            var today = TodayUtc();

            var s = await GetSummaryAsync(admin, RangeQuery(Iso(today.AddDays(-2)), Iso(today.AddDays(10))));

            Assert.Equal(13, Int(s, "days"));
            Assert.Equal(13, Daily(s).Count);
        }
    }
}
