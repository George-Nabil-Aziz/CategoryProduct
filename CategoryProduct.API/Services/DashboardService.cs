using System.Diagnostics;
using System.Globalization;
using CategoryProduct.API.Data;
using CategoryProduct.API.Dtos;
using CategoryProduct.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CategoryProduct.API.Services
{
    /// <summary>
    /// Read-only dashboard aggregates. A fixed set of six server-side aggregate queries per computation
    /// (status counts, paid/refunded sums, daily group, top products, new users, low stock), no per-row
    /// or per-day queries; empty days are filled in memory. Results are cached in <see cref="IMemoryCache"/>
    /// per (from, to, top) for <see cref="DashboardOptions.EffectiveCacheSeconds"/> (0 = no cache).
    /// Callers validate the range; this service trusts <paramref name="from"/> &lt;= <paramref name="to"/> and top &gt;= 1.
    /// </summary>
    public class DashboardService
    {
        public const string DateFormat = "yyyy-MM-dd";

        private readonly ApplicationDbContext _context;
        private readonly DashboardOptions _options;
        private readonly InventoryOptions _inventory;
        private readonly PaymentOptions _payments;
        private readonly IMemoryCache _cache;
        private readonly ILogger<DashboardService> _logger;

        public DashboardService(ApplicationDbContext context, IOptions<DashboardOptions> options,
            IOptions<InventoryOptions> inventoryOptions, IOptions<PaymentOptions> paymentOptions,
            IMemoryCache cache, ILogger<DashboardService> logger)
        {
            _context = context;
            _options = options.Value;
            _inventory = inventoryOptions.Value;
            _payments = paymentOptions.Value;
            _cache = cache;
            _logger = logger;
        }

        public static string FormatDate(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

        public static string CacheKey(DateOnly from, DateOnly to, int top) =>
            $"dashboard:{FormatDate(from)}:{FormatDate(to)}:{top.ToString(CultureInfo.InvariantCulture)}";

        public async Task<DashboardSummaryDto> GetSummaryAsync(DateOnly from, DateOnly to, int top,
            CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();
            var cacheSeconds = _options.EffectiveCacheSeconds;
            var key = CacheKey(from, to, top);

            if (cacheSeconds > 0 && _cache.TryGetValue(key, out DashboardSummaryDto? cached) && cached != null)
            {
                Log(from, to, top, "hit", stopwatch);
                return cached;
            }

            var summary = await ComputeAsync(from, to, top, cancellationToken);
            if (cacheSeconds > 0)
                _cache.Set(key, summary, TimeSpan.FromSeconds(cacheSeconds));

            Log(from, to, top, "miss", stopwatch);
            return summary;
        }

        private void Log(DateOnly from, DateOnly to, int top, string cache, Stopwatch stopwatch) =>
            _logger.LogInformation(
                "Dashboard summary from={From} to={To} top={Top} cache={Cache} elapsedMs={ElapsedMs}",
                FormatDate(from), FormatDate(to), top, cache, stopwatch.ElapsedMilliseconds);

        private async Task<DashboardSummaryDto> ComputeAsync(DateOnly from, DateOnly to, int top,
            CancellationToken ct)
        {
            var fromUtc = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var toExclusiveUtc = to == DateOnly.MaxValue
                ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
                : DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var days = to.DayNumber - from.DayNumber + 1;
            var threshold = _inventory.Effective;

            var orders = _context.Orders.AsNoTracking()
                .Where(o => o.CreatedAtUtc >= fromUtc && o.CreatedAtUtc < toExclusiveUtc);

            // 1. Orders by status (<= 3 rows).
            var byStatus = await orders
                .GroupBy(o => o.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(ct);

            // 2. Paid and refunded totals (<= 2 rows).
            var byPayment = await orders
                .Where(o => o.PaymentStatus == OrderPaymentStatus.Paid || o.PaymentStatus == OrderPaymentStatus.Refunded)
                .GroupBy(o => o.PaymentStatus)
                .Select(g => new { Status = g.Key, Count = g.Count(), Total = g.Sum(o => o.Total) })
                .ToListAsync(ct);

            // 3. Daily series (<= days rows); empty days are filled below.
            var dailyRows = await orders
                .GroupBy(o => o.CreatedAtUtc.Date)
                .Select(g => new
                {
                    Day = g.Key,
                    Orders = g.Count(),
                    Revenue = g.Sum(o => o.PaymentStatus == OrderPaymentStatus.Paid ? o.Total : 0m)
                })
                .ToListAsync(ct);

            // 4. Top products by quantity (<= top rows): items of non-cancelled orders of the range.
            var topRows = await _context.OrderItems.AsNoTracking()
                .Where(i => i.ProductId != null
                    && i.Order!.CreatedAtUtc >= fromUtc
                    && i.Order!.CreatedAtUtc < toExclusiveUtc
                    && i.Order!.Status != OrderStatus.Cancelled)
                .GroupBy(i => i.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Name = g.Max(i => i.ProductName),
                    Quantity = g.Sum(i => i.Quantity),
                    Revenue = g.Sum(i => i.LineTotal)
                })
                .OrderByDescending(x => x.Quantity)
                .ThenBy(x => x.ProductId)
                .Take(top)
                .ToListAsync(ct);

            // 5. New users (NULL creation time never matches).
            var newUsers = await _context.Users.AsNoTracking()
                .CountAsync(u => u.CreatedAtUtc >= fromUtc && u.CreatedAtUtc < toExclusiveUtc, ct);

            // 6. Low stock (point in time, same rule as GET api/product/low-stock).
            var lowStock = await _context.Products.AsNoTracking()
                .CountAsync(p => p.Quantity < threshold, ct);

            var pending = byStatus.Where(s => s.Status == OrderStatus.Pending).Sum(s => s.Count);
            var confirmed = byStatus.Where(s => s.Status == OrderStatus.Confirmed).Sum(s => s.Count);
            var cancelled = byStatus.Where(s => s.Status == OrderStatus.Cancelled).Sum(s => s.Count);
            var totalOrders = byStatus.Sum(s => s.Count);

            var paid = byPayment.FirstOrDefault(p => p.Status == OrderPaymentStatus.Paid);
            var refunded = byPayment.FirstOrDefault(p => p.Status == OrderPaymentStatus.Refunded);
            var revenue = paid?.Total ?? 0m;
            var paidOrders = paid?.Count ?? 0;
            var refundedTotal = refunded?.Total ?? 0m;
            var average = paidOrders == 0
                ? 0m
                : Math.Round(revenue / paidOrders, 2, MidpointRounding.AwayFromZero);

            var byDay = new Dictionary<DateOnly, (int Orders, decimal Revenue)>();
            foreach (var row in dailyRows)
                byDay[DateOnly.FromDateTime(row.Day)] = (row.Orders, row.Revenue);

            var daily = new List<DailyPointDto>(days);
            for (var i = 0; i < days; i++)
            {
                var day = from.AddDays(i);
                var point = byDay.TryGetValue(day, out var value) ? value : default;
                daily.Add(new DailyPointDto(FormatDate(day), point.Orders, point.Revenue));
            }

            var topProducts = topRows
                .Select(r => new TopProductDto(r.ProductId ?? 0, r.Name ?? string.Empty, r.Quantity, r.Revenue))
                .ToList();

            return new DashboardSummaryDto(
                FormatDate(from),
                FormatDate(to),
                days,
                DateTime.UtcNow,
                _payments.Currency,
                totalOrders,
                new OrdersByStatusDto(pending, confirmed, cancelled),
                revenue,
                paidOrders,
                refundedTotal,
                average,
                newUsers,
                lowStock,
                threshold,
                topProducts,
                daily);
        }
    }
}
