using System.Net;
using System.Text.Json;
using CategoryProduct.API.Data;
using CategoryProduct.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CategoryProduct.API.Tests
{
    /// <summary>One order line for <see cref="DashboardTestSupport.SeedOrderAsync"/>; a NULL product id models a deleted product.</summary>
    public record DashboardSeedItem(int? ProductId, string Name, int Quantity, decimal UnitPrice);

    /// <summary>
    /// Helpers for the dashboard tests. Isolation: the dashboard aggregates over the whole store, so every test that
    /// asserts exact numbers in a shared <see cref="ApiFactory"/> fixture uses its own explicit UTC date range (a
    /// distinct past month), and tests that depend on the default range or on store-wide counts (low stock) use a
    /// fresh factory. Nothing is deleted, the seeded users and products stay.
    /// </summary>
    internal static class DashboardTestSupport
    {
        public const string SummaryUrl = "api/dashboard/summary";

        public static DateTime Utc(int year, int month, int day, int hour = 0, int minute = 0, int second = 0) =>
            new(year, month, day, hour, minute, second, DateTimeKind.Utc);

        public static DateOnly TodayUtc() => DateOnly.FromDateTime(DateTime.UtcNow);

        public static string Iso(DateOnly date) =>
            date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        public static string RangeQuery(string from, string to, int? top = null) =>
            $"?from={from}&to={to}" + (top is int t ? $"&top={t}" : "");

        public static Task<HttpClient> AdminAsync(ApiFactory f) => AuthHelper.LoggedInAsync(f, ApiFactory.UserName);

        public static Task<HttpClient> PlainUserAsync(ApiFactory f) => AuthHelper.LoggedInAsync(f, ApiFactory.PlainUserName);

        public static async Task<T> DbAsync<T>(ApiFactory f, Func<ApplicationDbContext, Task<T>> body)
        {
            using var scope = f.Services.CreateScope();
            return await body(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        }

        public static Task<int> PlainUserIdAsync(ApiFactory f) =>
            DbAsync(f, db => db.Users.AsNoTracking().Where(u => u.UserName == ApiFactory.PlainUserName)
                .Select(u => u.Id).SingleAsync());

        /// <summary>
        /// Inserts an order directly (chosen creation time and statuses). <paramref name="total"/> NULL means the sum
        /// of the line totals. <c>UpdatedAtUtc</c> = <paramref name="createdAtUtc"/>.
        /// </summary>
        public static Task<int> SeedOrderAsync(ApiFactory f, int userId, DateTime createdAtUtc, OrderStatus status,
            OrderPaymentStatus paymentStatus, decimal? total, params DashboardSeedItem[] items) =>
            DbAsync(f, async db =>
            {
                var order = new Order
                {
                    UserId = userId,
                    Status = status,
                    PaymentStatus = paymentStatus,
                    CreatedAtUtc = createdAtUtc,
                    UpdatedAtUtc = createdAtUtc
                };
                foreach (var i in items)
                {
                    order.Items.Add(new OrderItem
                    {
                        ProductId = i.ProductId,
                        ProductName = i.Name,
                        UnitPrice = i.UnitPrice,
                        Quantity = i.Quantity,
                        LineTotal = i.UnitPrice * i.Quantity
                    });
                }
                order.Total = total ?? order.Items.Sum(x => x.LineTotal);
                db.Orders.Add(order);
                await db.SaveChangesAsync();
                return order.Id;
            });

        /// <summary>A Pending/Unpaid order without items, the plain user as owner.</summary>
        public static async Task<int> SeedSimpleOrderAsync(ApiFactory f, DateTime createdAtUtc,
            OrderStatus status = OrderStatus.Pending, OrderPaymentStatus paymentStatus = OrderPaymentStatus.Unpaid,
            decimal total = 10m) =>
            await SeedOrderAsync(f, await PlainUserIdAsync(f), createdAtUtc, status, paymentStatus, total);

        public static Task<int> SeedUserAsync(ApiFactory f, DateTime? createdAtUtc) =>
            DbAsync(f, async db =>
            {
                var user = new User
                {
                    UserName = AuthHelper.Unique("dash"),
                    PasswordHash = "x",
                    Role = "User",
                    CreatedAtUtc = createdAtUtc
                };
                db.Users.Add(user);
                await db.SaveChangesAsync();
                return user.Id;
            });

        /// <summary>A product in a seeded category; the default quantity (100) is never low stock.</summary>
        public static Task<int> SeedProductAsync(ApiFactory f, int quantity = 100, string? name = null, decimal price = 10m) =>
            DbAsync(f, async db =>
            {
                var product = new Product
                {
                    Name = name ?? AuthHelper.Unique("dprod"),
                    Price = price,
                    Quantity = quantity,
                    CategoryId = 1
                };
                db.Products.Add(product);
                await db.SaveChangesAsync();
                return product.Id;
            });

        public static Task<HttpResponseMessage> GetSummaryResponseAsync(HttpClient c, string query = "") =>
            c.GetAsync(SummaryUrl + query);

        /// <summary>GET the summary, assert 200, return the parsed body.</summary>
        public static async Task<JsonElement> GetSummaryAsync(HttpClient c, string query = "")
        {
            var r = await GetSummaryResponseAsync(c, query);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return await CartOrderTestHelpers.JsonAsync(r);
        }

        public static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();

        public static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();

        public static string Str(JsonElement e, string name) => e.GetProperty(name).GetString()!;

        public static List<JsonElement> Daily(JsonElement summary) =>
            summary.GetProperty("daily").EnumerateArray().ToList();

        public static List<JsonElement> TopProducts(JsonElement summary) =>
            summary.GetProperty("topProducts").EnumerateArray().ToList();

        public static int Status(JsonElement summary, string status) =>
            summary.GetProperty("ordersByStatus").GetProperty(status).GetInt32();
    }
}
