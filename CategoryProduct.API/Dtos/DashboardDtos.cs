namespace CategoryProduct.API.Dtos
{
    /// <summary>
    /// Response of GET api/dashboard/summary. Aggregates only (no user names, emails or order ids).
    /// <c>From</c>, <c>To</c> and <see cref="DailyPointDto.Date"/> are UTC calendar dates formatted <c>yyyy-MM-dd</c>.
    /// </summary>
    public record DashboardSummaryDto(
        string From,
        string To,
        int Days,
        DateTime GeneratedAtUtc,
        string Currency,
        int TotalOrders,
        OrdersByStatusDto OrdersByStatus,
        decimal Revenue,
        int PaidOrders,
        decimal RefundedTotal,
        decimal AverageOrderValue,
        int NewUsers,
        int LowStockCount,
        int LowStockThreshold,
        IReadOnlyList<TopProductDto> TopProducts,
        IReadOnlyList<DailyPointDto> Daily);

    public record OrdersByStatusDto(int Pending, int Confirmed, int Cancelled);

    public record TopProductDto(int ProductId, string Name, int QuantitySold, decimal Revenue);

    public record DailyPointDto(string Date, int Orders, decimal Revenue);
}
