namespace CategoryProduct.MVC.Tests;

/// <summary>
/// Builders for the JSON bodies the API returns (what the MVC deserializes). Each returns an anonymous object
/// meant for <c>FakeResponse.Json(status, ApiJson.X(...))</c>; serialization is camelCase.
/// </summary>
public static class ApiJson
{
    private static int _loginSeq;

    /// <summary>LoginResult. Token and refresh default to unique "access-N"/"refresh-N" values.</summary>
    public static object Login(string role = "User", int expiresInSeconds = 900, string? token = null, string? refresh = null)
    {
        var n = Interlocked.Increment(ref _loginSeq);
        var now = DateTime.UtcNow;
        return new
        {
            token = token ?? $"access-{n}",
            expiresAtUtc = now.AddSeconds(expiresInSeconds),
            role,
            refreshToken = refresh ?? $"refresh-{n}",
            refreshTokenExpiresAtUtc = now.AddDays(7)
        };
    }

    /// <summary>PagedResult. Totals default from the item count (one page).</summary>
    public static object Paged(IEnumerable<object> items, int page = 1, int pageSize = 5, int? totalCount = null, int? totalPages = null)
    {
        var list = items.ToList();
        var count = totalCount ?? list.Count;
        return new
        {
            items = list,
            page,
            pageSize,
            totalCount = count,
            totalPages = totalPages ?? Math.Max(1, (int)Math.Ceiling(count / (double)pageSize))
        };
    }

    public static object Category(int id, string name) => new { id, name };

    public static object Product(int id, string name, decimal price = 10m, int quantity = 5, int categoryId = 1,
        string? imageUrl = null, bool isLowStock = false) =>
        new { id, name, price, quantity, categoryId, imageUrl, isLowStock };

    public static object StockMovement(int id, int productId, int quantityChange, int quantityAfter,
        string reason = "Restock", string? note = null, int? userId = 1, string? userName = "root", DateTime? createdAtUtc = null) =>
        new { id, productId, quantityChange, quantityAfter, reason, note, userId, userName, createdAtUtc = createdAtUtc ?? DateTime.UtcNow };

    public static object CartLine(int productId, string productName, decimal unitPrice, int quantity, int availableQuantity = 100) =>
        new { productId, productName, unitPrice, quantity, lineTotal = unitPrice * quantity, availableQuantity };

    /// <summary>Cart; <paramref name="lines"/> come from <see cref="CartLine"/>. Empty cart: call with no arguments.</summary>
    public static object Cart(params object[] lines)
    {
        decimal total = 0; var count = 0;
        foreach (var l in lines)
        {
            var t = l.GetType();
            total += (decimal)t.GetProperty("lineTotal")!.GetValue(l)!;
            count += (int)t.GetProperty("quantity")!.GetValue(l)!;
        }
        return new { items = lines, itemCount = count, total };
    }

    public static object OrderLine(int id, int? productId, string productName, decimal unitPrice, int quantity) =>
        new { id, productId, productName, unitPrice, quantity, lineTotal = unitPrice * quantity };

    public static object Order(int id, string status = "Pending", int userId = 1, string userName = "alice", params object[] lines)
    {
        decimal total = 0;
        foreach (var l in lines) total += (decimal)l.GetType().GetProperty("lineTotal")!.GetValue(l)!;
        var now = DateTime.UtcNow;
        return new { id, userId, userName, status, total, createdAtUtc = now, updatedAtUtc = now, items = lines };
    }

    /// <summary>Like <see cref="Order"/> but with the payment field the API now returns (Unpaid, Paid or Refunded).</summary>
    public static object OrderWithPayment(int id, string paymentStatus, string status = "Pending", int userId = 1,
        string userName = "alice", params object[] lines)
    {
        decimal total = 0;
        foreach (var l in lines) total += (decimal)l.GetType().GetProperty("lineTotal")!.GetValue(l)!;
        var now = DateTime.UtcNow;
        return new { id, userId, userName, status, total, paymentStatus, createdAtUtc = now, updatedAtUtc = now, items = lines };
    }

    public static object OrderSummary(int id, string status = "Pending", int userId = 1, string userName = "alice",
        decimal total = 10m, int itemCount = 1, string? paymentStatus = null)
    {
        var now = DateTime.UtcNow;
        // A null paymentStatus omits the field (an older API), which the MVC model defaults to Unpaid.
        return paymentStatus == null
            ? new { id, userId, userName, status, total, itemCount, createdAtUtc = now, updatedAtUtc = now }
            : new { id, userId, userName, status, total, itemCount, createdAtUtc = now, updatedAtUtc = now, paymentStatus };
    }

    public static object User(int id, string userName, string role = "User", string? email = null) =>
        new { id, userName, role, email };

    public static object Profile(int id, string userName, string role = "User", string? email = null) =>
        new { id, userName, role, email };

    /// <summary>400 problem body: <c>errors = { field: [messages] }</c>. Several calls' worth via the dictionary overload.</summary>
    public static object ValidationProblem(string field, params string[] messages) =>
        ValidationProblem(new Dictionary<string, string[]> { [field] = messages });

    public static object ValidationProblem(IDictionary<string, string[]> errors) =>
        new { title = "One or more validation errors occurred.", status = 400, errors };

    /// <summary>409 problem body; the MVC surfaces <paramref name="detail"/>.</summary>
    public static object ConflictProblem(string detail) => new { title = "Conflict", status = 409, detail };

    /// <summary>One entry of the dashboard <c>daily</c> series.</summary>
    public static object DashboardDay(string date, int orders = 0, decimal revenue = 0m) => new { date, orders, revenue };

    /// <summary>One entry of the dashboard <c>topProducts</c> list.</summary>
    public static object DashboardProduct(int productId, string name, int quantitySold, decimal revenue) =>
        new { productId, name, quantitySold, revenue };

    /// <summary>
    /// GET api/dashboard/summary body (contracts/dashboard-endpoints.md). Every field has a default; when
    /// <paramref name="daily"/> is null a zero entry is generated for every day from <paramref name="from"/> to <paramref name="to"/>.
    /// </summary>
    public static object DashboardSummary(string from = "2026-11-01", string to = "2026-11-03", int? days = null,
        DateTime? generatedAtUtc = null, string currency = "USD", int totalOrders = 0,
        int pending = 0, int confirmed = 0, int cancelled = 0,
        decimal revenue = 0m, int paidOrders = 0, decimal refundedTotal = 0m, decimal averageOrderValue = 0m,
        int newUsers = 0, int lowStockCount = 0, int lowStockThreshold = 5,
        IEnumerable<object>? topProducts = null, IEnumerable<object>? daily = null)
    {
        var dailyList = daily?.ToList() ?? DashboardZeroDays(from, to);
        return new
        {
            from,
            to,
            days = days ?? dailyList.Count,
            generatedAtUtc = generatedAtUtc ?? new DateTime(2026, 11, 30, 10, 15, 0, DateTimeKind.Utc),
            currency,
            totalOrders,
            ordersByStatus = new { pending, confirmed, cancelled },
            revenue,
            paidOrders,
            refundedTotal,
            averageOrderValue,
            newUsers,
            lowStockCount,
            lowStockThreshold,
            topProducts = topProducts?.ToList() ?? new List<object>(),
            daily = dailyList
        };
    }

    private static List<object> DashboardZeroDays(string from, string to)
    {
        var list = new List<object>();
        var start = DateOnly.ParseExact(from, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var end = DateOnly.ParseExact(to, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        for (var d = start; d <= end; d = d.AddDays(1))
            list.Add(DashboardDay(d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        return list;
    }
}
