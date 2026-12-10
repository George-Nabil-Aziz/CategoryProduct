namespace CategoryProduct.MVC.Models
{
    /// <summary>GET api/dashboard/summary. Every member has a default so a missing field never breaks the page.</summary>
    public class DashboardSummaryModel
    {
        public string From { get; init; } = "";
        public string To { get; init; } = "";
        public int Days { get; init; }
        public DateTime GeneratedAtUtc { get; init; }
        public string Currency { get; init; } = "";
        public int TotalOrders { get; init; }
        public DashboardOrdersByStatus OrdersByStatus { get; init; } = new();
        public decimal Revenue { get; init; }
        public int PaidOrders { get; init; }
        public decimal RefundedTotal { get; init; }
        public decimal AverageOrderValue { get; init; }
        public int NewUsers { get; init; }
        public int LowStockCount { get; init; }
        public int LowStockThreshold { get; init; }
        public IReadOnlyList<DashboardTopProduct> TopProducts { get; init; } = Array.Empty<DashboardTopProduct>();
        public IReadOnlyList<DashboardDailyPoint> Daily { get; init; } = Array.Empty<DashboardDailyPoint>();
    }

    public class DashboardOrdersByStatus
    {
        public int Pending { get; init; }
        public int Confirmed { get; init; }
        public int Cancelled { get; init; }
    }

    public class DashboardTopProduct
    {
        public int ProductId { get; init; }
        public string Name { get; init; } = "";
        public int QuantitySold { get; init; }
        public decimal Revenue { get; init; }
    }

    public class DashboardDailyPoint
    {
        public string Date { get; init; } = "";
        public int Orders { get; init; }
        public decimal Revenue { get; init; }
    }

    /// <summary>The range form as submitted (raw strings so an invalid date can be shown back).</summary>
    public record DashboardQueryModel(string? From, string? To, int? Top);

    /// <summary>View model of Dashboard/Index; <see cref="Summary"/> is null when validation failed.</summary>
    public record DashboardPageModel(DashboardQueryModel Query, DashboardSummaryModel? Summary);

    /// <summary>Model of the _DailyBarChart partial: one series (orders or revenue) of the daily points.</summary>
    public record DashboardChartModel(string Label, IReadOnlyList<DashboardDailyPoint> Points, bool IsRevenue, string Currency);
}
