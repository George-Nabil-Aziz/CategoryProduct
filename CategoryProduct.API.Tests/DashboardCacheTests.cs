using System.Net;
using CategoryProduct.API.Models;
using static CategoryProduct.API.Tests.DashboardTestSupport;

namespace CategoryProduct.API.Tests
{
    /// <summary>
    /// US5 cache. A hit is proved by changing the data between two identical calls (the second answer is unchanged);
    /// each test uses its own month. The window (60 s) is far longer than a test.
    /// </summary>
    public class DashboardCacheTests : IClassFixture<DashboardCacheTests.CachingFactory>
    {
        public class CachingFactory : ApiFactory
        {
            protected override int DashboardCacheSeconds => 60;
        }

        private readonly CachingFactory _factory;
        public DashboardCacheTests(CachingFactory factory) => _factory = factory;

        [Fact]
        public async Task SameQuery_IsServedFromTheCache()
        {
            var admin = await AdminAsync(_factory);
            var query = RangeQuery("2014-03-01", "2014-03-31");

            var first = await GetSummaryAsync(admin, query);
            await SeedSimpleOrderAsync(_factory, Utc(2014, 3, 10), OrderStatus.Pending, OrderPaymentStatus.Paid, 10m);
            var second = await GetSummaryAsync(admin, query);
            // Omitted top and the explicit default share one key.
            var explicitTop = await GetSummaryAsync(admin, RangeQuery("2014-03-01", "2014-03-31", 5));

            Assert.Equal(0, Int(first, "totalOrders"));
            Assert.Equal(0, Int(second, "totalOrders"));
            Assert.Equal(0m, Dec(second, "revenue"));
            Assert.Equal(Str(first, "generatedAtUtc"), Str(second, "generatedAtUtc"));
            Assert.Equal(Str(first, "generatedAtUtc"), Str(explicitTop, "generatedAtUtc"));
        }

        [Fact]
        public async Task DifferentTopOrTo_IsAMiss()
        {
            var admin = await AdminAsync(_factory);

            var first = await GetSummaryAsync(admin, RangeQuery("2014-04-01", "2014-04-30"));
            await SeedSimpleOrderAsync(_factory, Utc(2014, 4, 10), OrderStatus.Pending, OrderPaymentStatus.Paid, 10m);
            var otherTop = await GetSummaryAsync(admin, RangeQuery("2014-04-01", "2014-04-30", 6));
            var otherTo = await GetSummaryAsync(admin, RangeQuery("2014-04-01", "2014-05-01"));

            Assert.Equal(0, Int(first, "totalOrders"));
            Assert.Equal(1, Int(otherTop, "totalOrders"));
            Assert.Equal(10m, Dec(otherTop, "revenue"));
            Assert.Equal(1, Int(otherTo, "totalOrders"));
        }

        [Fact]
        public async Task InvalidInput_DoesNotPopulateTheCache()
        {
            var admin = await AdminAsync(_factory);

            var bad = await GetSummaryResponseAsync(admin, RangeQuery("2014-05-01", "2014-05-31") + "&top=21");
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            var badDate = await GetSummaryResponseAsync(admin, "?from=2014-05-01&to=2014-05-xx");
            Assert.Equal(HttpStatusCode.BadRequest, badDate.StatusCode);
            await SeedSimpleOrderAsync(_factory, Utc(2014, 5, 10));
            var valid = await GetSummaryAsync(admin, RangeQuery("2014-05-01", "2014-05-31"));

            Assert.Equal(1, Int(valid, "totalOrders"));
        }

        [Fact]
        public async Task CacheSecondsZero_ReflectsChangesImmediately()
        {
            using var f = new ApiFactory(); // Dashboard:CacheSeconds = 0
            var admin = await AdminAsync(f);
            var query = RangeQuery("2014-06-01", "2014-06-30");

            var first = await GetSummaryAsync(admin, query);
            await SeedSimpleOrderAsync(f, Utc(2014, 6, 10), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 12.5m);
            var second = await GetSummaryAsync(admin, query);

            Assert.Equal(0, Int(first, "totalOrders"));
            Assert.Equal(1, Int(second, "totalOrders"));
            Assert.Equal(12.5m, Dec(second, "revenue"));
        }
    }
}
