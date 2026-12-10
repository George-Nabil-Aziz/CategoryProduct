using System.Data.Common;
using CategoryProduct.API.Data;
using CategoryProduct.API.Dtos;
using CategoryProduct.API.Models;
using CategoryProduct.API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace CategoryProduct.API.SqlServerTests
{
    /// <summary>
    /// Proves on a real SQL Server (full migration) that every dashboard query translates and executes, that the
    /// numbers match the API tests' expectations, that the query count is fixed (no N+1), and that the
    /// AddUserCreatedAt column is a nullable datetime2 left NULL for rows inserted without it.
    /// </summary>
    public class DashboardSqlServerTests
    {
        private static readonly DateOnly From = new(2026, 3, 1);
        private static readonly DateOnly To = new(2026, 3, 7);

        private sealed class CommandCounter : DbCommandInterceptor
        {
            private int _count;
            public int Count => Volatile.Read(ref _count);
            public void Reset() => Interlocked.Exchange(ref _count, 0);

            public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command,
                CommandEventData eventData, InterceptionResult<DbDataReader> result)
            {
                Interlocked.Increment(ref _count);
                return result;
            }

            public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
                CommandEventData eventData, InterceptionResult<DbDataReader> result,
                CancellationToken cancellationToken = default)
            {
                Interlocked.Increment(ref _count);
                return ValueTask.FromResult(result);
            }

            public override InterceptionResult<object> ScalarExecuting(DbCommand command,
                CommandEventData eventData, InterceptionResult<object> result)
            {
                Interlocked.Increment(ref _count);
                return result;
            }

            public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
                CommandEventData eventData, InterceptionResult<object> result,
                CancellationToken cancellationToken = default)
            {
                Interlocked.Increment(ref _count);
                return ValueTask.FromResult(result);
            }
        }

        private static DateTime Utc(int month, int day, int hour = 0, int minute = 0, int second = 0) =>
            new(2026, month, day, hour, minute, second, DateTimeKind.Utc);

        private static DbContextOptions<ApplicationDbContext> CountingOptions(string cs, CommandCounter counter) =>
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(cs, o => o.CommandTimeout(120))
                .AddInterceptors(counter)
                .Options;

        private static DashboardService NewService(ApplicationDbContext db, IMemoryCache cache) =>
            new(db,
                Microsoft.Extensions.Options.Options.Create(new DashboardOptions { CacheSeconds = 0 }),
                Microsoft.Extensions.Options.Options.Create(new InventoryOptions()),
                Microsoft.Extensions.Options.Options.Create(new PaymentOptions()),
                cache,
                NullLogger<DashboardService>.Instance);

        private static async Task WithDatabaseAsync(Func<ApplicationDbContext, string, Task> test)
        {
            var cs = SqlServerEnv.BuildConnectionString(SqlServerEnv.NewDatabaseName());
            using var db = new ApplicationDbContext(SqlServerEnv.Options(cs));
            try
            {
                await db.Database.MigrateAsync();
                await test(db, cs);
            }
            finally
            {
                await db.Database.EnsureDeletedAsync();
            }
        }

        private static User NewUser(DateTime? createdAtUtc) => new()
        {
            UserName = "d" + Guid.NewGuid().ToString("N")[..12],
            PasswordHash = "x",
            Role = "User",
            CreatedAtUtc = createdAtUtc
        };

        private static async Task<int> NewProductAsync(ApplicationDbContext db, int categoryId, int quantity)
        {
            var p = new Product
            {
                Name = "p" + Guid.NewGuid().ToString("N")[..12],
                Price = 1m,
                Quantity = quantity,
                CategoryId = categoryId
            };
            db.Products.Add(p);
            await db.SaveChangesAsync();
            return p.Id;
        }

        private static Order NewOrder(int userId, DateTime at, OrderStatus status, OrderPaymentStatus payment,
            decimal total, params (int? ProductId, int Quantity, decimal UnitPrice)[] items)
        {
            var order = new Order
            {
                UserId = userId, Status = status, PaymentStatus = payment, Total = total,
                CreatedAtUtc = at, UpdatedAtUtc = at
            };
            foreach (var (productId, quantity, unitPrice) in items)
            {
                order.Items.Add(new OrderItem
                {
                    ProductId = productId,
                    ProductName = productId is int id ? "Product " + id : "Deleted product",
                    UnitPrice = unitPrice,
                    Quantity = quantity,
                    LineTotal = unitPrice * quantity
                });
            }
            return order;
        }

        /// <summary>Seeds the scenario; returns the product ids that sell (a, b tie on quantity; c sells one).</summary>
        private static async Task<(int A, int B, int C, int LowBaseline)> SeedScenarioAsync(ApplicationDbContext db)
        {
            var lowBaseline = await db.Products.CountAsync(p => p.Quantity < 5);

            var owner = NewUser(null);
            db.Users.AddRange(owner,
                NewUser(Utc(3, 1)),               // in
                NewUser(Utc(3, 7, 23, 59, 59)),   // in
                NewUser(Utc(2, 28, 23, 59, 59)),  // out
                NewUser(Utc(3, 8)));              // out
            var category = new Category { Name = "c" + Guid.NewGuid().ToString("N")[..12] };
            db.Categories.Add(category);
            await db.SaveChangesAsync();

            var a = await NewProductAsync(db, category.Id, 100);
            var b = await NewProductAsync(db, category.Id, 100);
            var c = await NewProductAsync(db, category.Id, 100);
            await NewProductAsync(db, category.Id, 0);   // low
            await NewProductAsync(db, category.Id, 4);   // low
            await NewProductAsync(db, category.Id, 5);   // == threshold: not low
            await NewProductAsync(db, category.Id, 6);

            var u = owner.Id;
            db.Orders.AddRange(
                NewOrder(u, Utc(3, 1), OrderStatus.Pending, OrderPaymentStatus.Unpaid, 10.00m, (a, 3, 2.00m), (null, 50, 1m)),
                NewOrder(u, Utc(3, 1, 12), OrderStatus.Pending, OrderPaymentStatus.Paid, 20.10m),
                NewOrder(u, Utc(3, 2), OrderStatus.Pending, OrderPaymentStatus.Refunded, 30.00m),
                NewOrder(u, Utc(3, 3), OrderStatus.Confirmed, OrderPaymentStatus.Unpaid, 40.00m),
                NewOrder(u, Utc(3, 3, 23, 59, 59), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 50.25m,
                    (b, 3, 1.50m), (c, 1, 4.00m)),
                NewOrder(u, Utc(3, 5), OrderStatus.Confirmed, OrderPaymentStatus.Refunded, 60.00m),
                NewOrder(u, Utc(3, 5, 6), OrderStatus.Cancelled, OrderPaymentStatus.Unpaid, 70.00m, (c, 20, 1m)),
                NewOrder(u, Utc(3, 7, 23, 59, 59), OrderStatus.Cancelled, OrderPaymentStatus.Paid, 80.40m),
                NewOrder(u, Utc(3, 7), OrderStatus.Cancelled, OrderPaymentStatus.Refunded, 90.00m),
                // Outside the range on both sides.
                NewOrder(u, Utc(2, 28, 23, 59, 59), OrderStatus.Confirmed, OrderPaymentStatus.Paid, 1000m, (c, 40, 1m)),
                NewOrder(u, Utc(3, 8), OrderStatus.Pending, OrderPaymentStatus.Paid, 2000m, (c, 40, 1m)));
            await db.SaveChangesAsync();
            return (a, b, c, lowBaseline);
        }

        private static void AssertScenario(DashboardSummaryDto s, int a, int b, int c, int lowBaseline)
        {
            Assert.Equal("2026-03-01", s.From);
            Assert.Equal("2026-03-07", s.To);
            Assert.Equal(7, s.Days);
            Assert.Equal("USD", s.Currency);
            Assert.Equal(9, s.TotalOrders);
            Assert.Equal(new OrdersByStatusDto(3, 3, 3), s.OrdersByStatus);
            Assert.Equal(150.75m, s.Revenue);
            Assert.Equal(3, s.PaidOrders);
            Assert.Equal(180.00m, s.RefundedTotal);
            Assert.Equal(50.25m, s.AverageOrderValue);
            Assert.Equal(2, s.NewUsers);
            Assert.Equal(lowBaseline + 2, s.LowStockCount);
            Assert.Equal(5, s.LowStockThreshold);

            Assert.Equal(
                new[] { "2026-03-01", "2026-03-02", "2026-03-03", "2026-03-04", "2026-03-05", "2026-03-06", "2026-03-07" },
                s.Daily.Select(d => d.Date).ToArray());
            Assert.Equal(new[] { 2, 1, 2, 0, 2, 0, 2 }, s.Daily.Select(d => d.Orders).ToArray());
            Assert.Equal(new[] { 20.10m, 0m, 50.25m, 0m, 0m, 0m, 80.40m }, s.Daily.Select(d => d.Revenue).ToArray());
            Assert.Equal(s.TotalOrders, s.Daily.Sum(d => d.Orders));
            Assert.Equal(s.Revenue, s.Daily.Sum(d => d.Revenue));

            Assert.Equal(new[] { a, b, c }, s.TopProducts.Select(t => t.ProductId).ToArray());
            Assert.Equal(new[] { 3, 3, 1 }, s.TopProducts.Select(t => t.QuantitySold).ToArray());
            Assert.Equal(new[] { 6.00m, 4.50m, 4.00m }, s.TopProducts.Select(t => t.Revenue).ToArray());
            Assert.Equal("Product " + a, s.TopProducts[0].Name);
        }

        [Fact]
        public Task Summary_TranslatesOnSqlServer_WithExactNumbers_AndAFixedQueryCount() =>
            WithDatabaseAsync(async (db, cs) =>
            {
                var (a, b, c, lowBaseline) = await SeedScenarioAsync(db);
                var counter = new CommandCounter();
                using var cache = new MemoryCache(new MemoryCacheOptions());

                int smallCount;
                using (var read = new ApplicationDbContext(CountingOptions(cs, counter)))
                {
                    counter.Reset();
                    var summary = await NewService(read, cache).GetSummaryAsync(From, To, 5);
                    smallCount = counter.Count;
                    AssertScenario(summary, a, b, c, lowBaseline);
                }
                Assert.InRange(smallCount, 1, 8);

                // More rows (orders on every day, more products and items): the number of commands must not grow.
                var ownerId = await db.Users.AsNoTracking().Where(u => u.CreatedAtUtc == null)
                    .Select(u => u.Id).FirstAsync();
                var categoryId = await db.Categories.AsNoTracking().Select(x => x.Id).FirstAsync();
                var extraProducts = new List<int>();
                for (var i = 0; i < 8; i++) extraProducts.Add(await NewProductAsync(db, categoryId, 100));
                for (var day = 1; day <= 7; day++)
                {
                    for (var n = 0; n < 6; n++)
                    {
                        var pid = extraProducts[(day + n) % extraProducts.Count];
                        db.Orders.Add(NewOrder(ownerId, Utc(3, day, n * 3), OrderStatus.Pending,
                            OrderPaymentStatus.Unpaid, 1m, (pid, 1, 1m)));
                    }
                }
                await db.SaveChangesAsync();

                using (var read = new ApplicationDbContext(CountingOptions(cs, counter)))
                {
                    counter.Reset();
                    var larger = await NewService(read, cache).GetSummaryAsync(From, To, 20);
                    Assert.Equal(smallCount, counter.Count);
                    Assert.Equal(9 + 42, larger.TotalOrders);
                    Assert.Equal(150.75m, larger.Revenue);
                    Assert.Equal(7, larger.Daily.Count);
                    Assert.Equal(larger.TotalOrders, larger.Daily.Sum(d => d.Orders));
                }
            });

        [Fact]
        public Task EmptyRange_ReturnsZeroDays_OnSqlServer() => WithDatabaseAsync(async (db, cs) =>
        {
            using var cache = new MemoryCache(new MemoryCacheOptions());
            using var read = new ApplicationDbContext(SqlServerEnv.Options(cs));

            var s = await NewService(read, cache).GetSummaryAsync(new DateOnly(2001, 1, 1), new DateOnly(2001, 1, 3), 5);

            Assert.Equal(0, s.TotalOrders);
            Assert.Equal(0m, s.Revenue);
            Assert.Equal(0m, s.AverageOrderValue);
            Assert.Empty(s.TopProducts);
            Assert.Equal(3, s.Daily.Count);
            Assert.All(s.Daily, d => Assert.Equal(0, d.Orders));
        });

        [Fact]
        public Task CreatedAtUtcColumn_IsNullableDatetime2_AndNullWhenNotSupplied() => WithDatabaseAsync(async (db, _) =>
        {
            var column = await db.Database.SqlQueryRaw<string>(
                    "SELECT DATA_TYPE + ':' + IS_NULLABLE AS [Value] FROM INFORMATION_SCHEMA.COLUMNS " +
                    "WHERE TABLE_NAME = 'Users' AND COLUMN_NAME = 'CreatedAtUtc'")
                .ToListAsync();
            Assert.Equal("datetime2:YES", Assert.Single(column));

            var name = "raw" + Guid.NewGuid().ToString("N")[..12];
            // Raw SQL omits the column on purpose: it has no default and must stay NULL.
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO Users (UserName, PasswordHash, Role) VALUES ({0}, 'x', 'User')", name);

            var createdAt = await db.Users.AsNoTracking().Where(u => u.UserName == name)
                .Select(u => u.CreatedAtUtc).SingleAsync();
            Assert.Null(createdAt);
        });
    }
}
