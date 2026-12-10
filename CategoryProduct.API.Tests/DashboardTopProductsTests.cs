using CategoryProduct.API.Models;
using static CategoryProduct.API.Tests.DashboardTestSupport;

namespace CategoryProduct.API.Tests
{
    /// <summary>US4: top products by quantity sold (non-cancelled orders, known products), deterministic ties.</summary>
    public class DashboardTopProductsTests : IClassFixture<ApiFactory>
    {
        private readonly ApiFactory _factory;
        public DashboardTopProductsTests(ApiFactory factory) => _factory = factory;

        private async Task OrderAsync(DateTime at, OrderStatus status, OrderPaymentStatus payment,
            params DashboardSeedItem[] items) =>
            await SeedOrderAsync(_factory, await PlainUserIdAsync(_factory), at, status, payment, null, items);

        [Fact]
        public async Task OrderedByQuantityDesc_TiesByProductIdAsc_TopCuts_RevenueIsLineTotals()
        {
            var p1 = await SeedProductAsync(_factory);
            var p2 = await SeedProductAsync(_factory);
            var p3 = await SeedProductAsync(_factory);
            var p4 = await SeedProductAsync(_factory);
            // p3 is inserted first in the order so the tie (p2 = p3 = 5) is decided by the id, not by insertion.
            await OrderAsync(Utc(2013, 3, 1), OrderStatus.Pending, OrderPaymentStatus.Unpaid,
                new DashboardSeedItem(p3, "Three", 5, 1.10m),
                new DashboardSeedItem(p1, "One", 2, 2.50m));
            await OrderAsync(Utc(2013, 3, 2), OrderStatus.Confirmed, OrderPaymentStatus.Paid,
                new DashboardSeedItem(p2, "Two", 5, 3.00m),
                new DashboardSeedItem(p1, "One", 1, 2.50m),
                new DashboardSeedItem(p4, "Four", 1, 9.99m));
            var admin = await AdminAsync(_factory);

            var all = TopProducts(await GetSummaryAsync(admin, RangeQuery("2013-03-01", "2013-03-31", 10)));
            var top3 = TopProducts(await GetSummaryAsync(admin, RangeQuery("2013-03-01", "2013-03-31", 3)));

            Assert.Equal(new[] { p2, p3, p1, p4 }, all.Select(t => Int(t, "productId")).ToArray());
            Assert.Equal(new[] { 5, 5, 3, 1 }, all.Select(t => Int(t, "quantitySold")).ToArray());
            Assert.Equal(new[] { 15.00m, 5.50m, 7.50m, 9.99m }, all.Select(t => Dec(t, "revenue")).ToArray());
            Assert.Equal(new[] { "Two", "Three", "One", "Four" }, all.Select(t => Str(t, "name")).ToArray());
            Assert.Equal(new[] { p2, p3, p1 }, top3.Select(t => Int(t, "productId")).ToArray());
        }

        [Fact]
        public async Task CancelledOrders_AreExcluded_PendingConfirmedPaidUnpaidCount()
        {
            var cancelledOnly = await SeedProductAsync(_factory);
            var p6 = await SeedProductAsync(_factory);
            var p7 = await SeedProductAsync(_factory);
            await OrderAsync(Utc(2013, 4, 1), OrderStatus.Cancelled, OrderPaymentStatus.Unpaid,
                new DashboardSeedItem(cancelledOnly, "Cancelled", 50, 1m));
            await OrderAsync(Utc(2013, 4, 2), OrderStatus.Confirmed, OrderPaymentStatus.Paid,
                new DashboardSeedItem(p6, "Six", 2, 1m));
            await OrderAsync(Utc(2013, 4, 3), OrderStatus.Pending, OrderPaymentStatus.Unpaid,
                new DashboardSeedItem(p6, "Six", 1, 1m));
            await OrderAsync(Utc(2013, 4, 4), OrderStatus.Confirmed, OrderPaymentStatus.Unpaid,
                new DashboardSeedItem(p7, "Seven", 1, 1m));
            await OrderAsync(Utc(2013, 4, 5), OrderStatus.Cancelled, OrderPaymentStatus.Refunded,
                new DashboardSeedItem(p7, "Seven", 9, 1m));
            await OrderAsync(Utc(2013, 4, 6), OrderStatus.Pending, OrderPaymentStatus.Paid,
                new DashboardSeedItem(p7, "Seven", 1, 1m));
            var admin = await AdminAsync(_factory);

            var top = TopProducts(await GetSummaryAsync(admin, RangeQuery("2013-04-01", "2013-04-30")));

            Assert.Equal(new[] { p6, p7 }, top.Select(t => Int(t, "productId")).ToArray());
            Assert.Equal(new[] { 3, 2 }, top.Select(t => Int(t, "quantitySold")).ToArray());
        }

        [Fact]
        public async Task ItemsWithoutProduct_AreExcluded()
        {
            var p8 = await SeedProductAsync(_factory);
            await OrderAsync(Utc(2013, 5, 1), OrderStatus.Pending, OrderPaymentStatus.Unpaid,
                new DashboardSeedItem(null, "Deleted product", 99, 1m),
                new DashboardSeedItem(p8, "Eight", 1, 4m));
            var admin = await AdminAsync(_factory);

            var top = TopProducts(await GetSummaryAsync(admin, RangeQuery("2013-05-01", "2013-05-31")));

            var only = Assert.Single(top);
            Assert.Equal(p8, Int(only, "productId"));
            Assert.Equal(1, Int(only, "quantitySold"));
        }

        [Fact]
        public async Task RenamedProduct_YieldsOneRow_WithTheMaximumSnapshotName()
        {
            var p9 = await SeedProductAsync(_factory);
            await OrderAsync(Utc(2013, 6, 1), OrderStatus.Pending, OrderPaymentStatus.Unpaid,
                new DashboardSeedItem(p9, "Alpha Widget", 1, 2m));
            await OrderAsync(Utc(2013, 6, 2), OrderStatus.Confirmed, OrderPaymentStatus.Paid,
                new DashboardSeedItem(p9, "Beta Widget", 2, 3m));
            var admin = await AdminAsync(_factory);

            var top = TopProducts(await GetSummaryAsync(admin, RangeQuery("2013-06-01", "2013-06-30")));

            var only = Assert.Single(top);
            Assert.Equal(p9, Int(only, "productId"));
            Assert.Equal("Beta Widget", Str(only, "name"));
            Assert.Equal(3, Int(only, "quantitySold"));
            Assert.Equal(8m, Dec(only, "revenue"));
        }

        [Fact]
        public async Task FewerProductsThanTop_ReturnsThoseOnly_NoneReturnsEmpty()
        {
            var a = await SeedProductAsync(_factory);
            var b = await SeedProductAsync(_factory);
            await OrderAsync(Utc(2013, 7, 1), OrderStatus.Pending, OrderPaymentStatus.Unpaid,
                new DashboardSeedItem(a, "A", 1, 1m),
                new DashboardSeedItem(b, "B", 2, 1m));
            var admin = await AdminAsync(_factory);

            var two = TopProducts(await GetSummaryAsync(admin, RangeQuery("2013-07-01", "2013-07-31", 5)));
            var none = await GetSummaryAsync(admin, RangeQuery("2013-08-01", "2013-08-31"));

            Assert.Equal(new[] { b, a }, two.Select(t => Int(t, "productId")).ToArray());
            Assert.Equal(System.Text.Json.JsonValueKind.Array, none.GetProperty("topProducts").ValueKind);
            Assert.Empty(TopProducts(none));
        }
    }
}
