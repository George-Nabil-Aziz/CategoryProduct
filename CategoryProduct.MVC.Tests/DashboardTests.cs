using System.Net;
using System.Text.RegularExpressions;
using CategoryProduct.MVC.Services;

namespace CategoryProduct.MVC.Tests;

public class DashboardTests : MvcTestBase
{
    public DashboardTests(MvcFactory factory) : base(factory) { }

    private const string SummaryPath = "api/dashboard/summary";

    private void ScriptSummary(object body) => Fake.On(HttpMethod.Get, SummaryPath, FakeResponse.Json(200, body));

    private static object FullSummary() => ApiJson.DashboardSummary(
        from: "2026-11-01", to: "2026-11-03", currency: "EUR",
        totalOrders: 12, pending: 4, confirmed: 6, cancelled: 2,
        revenue: 1234.50m, paidOrders: 7, refundedTotal: 80.00m, averageOrderValue: 176.36m,
        newUsers: 3, lowStockCount: 2, lowStockThreshold: 5,
        topProducts: new[]
        {
            ApiJson.DashboardProduct(7, "Widget", 21, 420.00m),
            ApiJson.DashboardProduct(9, "<script>alert(1)</script>", 4, 40.50m)
        },
        daily: new[]
        {
            ApiJson.DashboardDay("2026-11-01", 3, 300.00m),
            ApiJson.DashboardDay("2026-11-02", 4, 120.00m),
            ApiJson.DashboardDay("2026-11-03", 5, 814.50m)
        });

    /// <summary>The HTML from <paramref name="start"/> (inclusive) to the next <paramref name="end"/> (exclusive).</summary>
    private static string Between(string html, string start, string end)
    {
        var i = html.IndexOf(start, StringComparison.Ordinal);
        Assert.True(i >= 0, $"Marker not found: {start}");
        var j = html.IndexOf(end, i + start.Length, StringComparison.Ordinal);
        Assert.True(j >= 0, $"Marker not found after {start}: {end}");
        return html[i..j];
    }

    /// <summary>Visible text of an HTML fragment: tags removed, entities decoded, whitespace collapsed.</summary>
    private static string Text(string fragment) =>
        Regex.Replace(HtmlHelpers.Decode(Regex.Replace(fragment, "<[^>]+>", " ")), "\\s+", " ").Trim();

    /// <summary>The value attribute of the input named <paramref name="name"/>, or null when it has none.</summary>
    private static string? InputValue(string html, string name)
    {
        var input = Regex.Match(html, $"<input\\b[^>]*\\bname=\"{Regex.Escape(name)}\"[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(input.Success, $"No input named {name}.");
        var value = Regex.Match(input.Value, "\\bvalue=\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return value.Success ? HtmlHelpers.Decode(value.Groups[1].Value) : null;
    }

    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    // ---------- rendering ----------

    [Fact]
    public async Task Admin_sees_kpi_cards_and_api_is_called_without_parameters_with_bearer()
    {
        await SignInAdminAsync(token: "tok-a");
        ScriptSummary(FullSummary());

        var html = await GetHtmlAsync("/Dashboard");

        var call = Fake.Single(HttpMethod.Get, SummaryPath);
        Assert.Equal("", call.Query);
        Assert.Equal("Bearer tok-a", call.Authorization);

        var orders = Text(Between(html, "id=\"kpi-orders\"", "id=\"kpi-revenue\""));
        Assert.Contains("Orders 12 ", orders);
        Assert.Contains("Pending: 4, Confirmed: 6, Cancelled: 2", orders);

        var revenue = Text(Between(html, "id=\"kpi-revenue\"", "id=\"kpi-aov\""));
        Assert.Contains("1234.50 EUR", revenue);
        Assert.Contains("7 paid orders, refunded 80.00 EUR", revenue);

        Assert.Contains("176.36 EUR", Text(Between(html, "id=\"kpi-aov\"", "id=\"kpi-new-users\"")));
        Assert.Contains("New users 3 ", Text(Between(html, "id=\"kpi-new-users\"", "id=\"kpi-low-stock\"")));

        var lowStock = Between(html, "id=\"kpi-low-stock\"", "<h2 class=\"h4\">Daily</h2>");
        Assert.Contains("Low stock 2 ", Text(lowStock));
        Assert.Contains("Below 5 units", Text(lowStock));
        Assert.Contains("href=\"/Inventory\"", lowStock);
        Assert.Contains("View inventory", lowStock);

        Assert.Contains("Generated 2026-11-30 10:15:00 UTC", Text(html));
        Assert.Contains("Range: 2026-11-01 to 2026-11-03 (3 days, UTC)", Text(html));
        Assert.True(HtmlHelpers.HasText(html, "Dates are UTC, inclusive, at most 366 days."));
    }

    [Fact]
    public async Task Charts_are_inline_svg_with_one_bar_per_day_titles_and_a_daily_table()
    {
        await SignInAdminAsync();
        ScriptSummary(FullSummary());

        var html = await GetHtmlAsync("/Dashboard");

        Assert.Equal(2, Count(html, "<svg\\b"));
        Assert.Contains("<svg role=\"img\" aria-label=\"Orders per day\" viewBox=\"0 0 720 160\"", html);
        Assert.Contains("<svg role=\"img\" aria-label=\"Revenue per day\" viewBox=\"0 0 720 160\"", html);

        var ordersChart = Between(html, "aria-label=\"Orders per day\"", "</svg>");
        var revenueChart = Between(html, "aria-label=\"Revenue per day\"", "</svg>");
        Assert.Equal(3, Count(ordersChart, "<rect\\b"));
        Assert.Equal(3, Count(revenueChart, "<rect\\b"));
        Assert.Contains("<title>2026-11-02: 4 orders</title>", ordersChart);
        Assert.Contains("<title>2026-11-02: 120.00 EUR</title>", revenueChart);

        // The busiest day (5 orders) is the full plot height; bar slot = 720 / 3 = 240, width = 192.
        Assert.Contains("<rect x=\"480\" y=\"20\" width=\"192\" height=\"140\"", ordersChart);
        // SVG numbers never use a comma decimal separator.
        foreach (Match rect in Regex.Matches(html, "<rect\\b[^>]*>"))
            Assert.DoesNotContain(",", rect.Value);

        var table = Between(html, "id=\"daily-data\"", "</table>");
        var rows = Regex.Matches(table, "<tr><td>(.*?)</td><td>(.*?)</td><td>(.*?)</td></tr>");
        Assert.Equal(3, rows.Count);
        Assert.Equal("2026-11-03", rows[2].Groups[1].Value);
        Assert.Equal("5", rows[2].Groups[2].Value);
        Assert.Equal("814.50", rows[2].Groups[3].Value);
        Assert.Contains("<details", html);
        Assert.Contains("<summary>Daily data</summary>", html);

        Assert.False(HtmlHelpers.HasText(html, "No orders in this range."));
        var main = Between(html, "<h1>Dashboard</h1>", "<footer");
        Assert.DoesNotContain("<script", main);
    }

    [Fact]
    public async Task Top_products_are_listed_in_api_order_and_names_are_encoded()
    {
        await SignInAdminAsync();
        ScriptSummary(FullSummary());

        var html = await GetHtmlAsync("/Dashboard");

        var table = Between(html, "id=\"top-products\"", "</table>");
        var headers = Regex.Matches(table, "<th>(.*?)</th>").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(new[] { "Product", "Quantity sold", "Sales" }, headers);
        var rows = Regex.Matches(table, "<tr><td>(.*?)</td><td>(.*?)</td><td>(.*?)</td></tr>");
        Assert.Equal(2, rows.Count);
        Assert.Equal("Widget", rows[0].Groups[1].Value);
        Assert.Equal("21", rows[0].Groups[2].Value);
        Assert.Equal("420.00 EUR", rows[0].Groups[3].Value);
        Assert.Equal("<script>alert(1)</script>", HtmlHelpers.Decode(rows[1].Groups[1].Value));
        Assert.DoesNotContain("<script>alert", html);
        Assert.False(HtmlHelpers.HasText(html, "No sales in this range."));
    }

    [Fact]
    public async Task Empty_range_shows_flat_bars_and_empty_notes()
    {
        await SignInAdminAsync();
        ScriptSummary(ApiJson.DashboardSummary(from: "2026-11-01", to: "2026-11-05"));

        var html = await GetHtmlAsync("/Dashboard");

        Assert.True(HtmlHelpers.HasText(html, "No orders in this range."));
        Assert.True(HtmlHelpers.HasText(html, "No sales in this range."));
        Assert.DoesNotContain("id=\"top-products\"", html);
        var rects = Regex.Matches(html, "<rect\\b[^>]*>").Select(m => m.Value).ToList();
        Assert.Equal(10, rects.Count);
        Assert.All(rects, r => Assert.Contains("height=\"0\"", r));
        Assert.Contains("<title>2026-11-05: 0 orders</title>", html);
        Assert.Contains("<title>2026-11-05: 0.00 USD</title>", html);
        Assert.Contains("Orders 0 ", Text(Between(html, "id=\"kpi-orders\"", "id=\"kpi-revenue\"")));
    }

    [Fact]
    public async Task Missing_fields_in_the_api_answer_default_without_error()
    {
        await SignInAdminAsync();
        ScriptSummary(new { from = "2026-11-01", to = "2026-11-01", totalOrders = 2 });

        var html = await GetHtmlAsync("/Dashboard");

        Assert.Contains("Orders 2 ", Text(Between(html, "id=\"kpi-orders\"", "id=\"kpi-revenue\"")));
        Assert.Equal(0, Count(html, "<rect\\b"));
        Assert.True(HtmlHelpers.HasText(html, "No sales in this range."));
    }

    // ---------- range form ----------

    [Fact]
    public async Task Query_is_forwarded_to_the_api_and_the_form_is_prefilled()
    {
        await SignInAdminAsync();
        ScriptSummary(ApiJson.DashboardSummary(from: "2026-11-01", to: "2026-11-07"));

        var html = await GetHtmlAsync("/Dashboard?from=2026-11-01&to=2026-11-07&top=3");

        Assert.Equal("?from=2026-11-01&to=2026-11-07&top=3", Fake.Single(HttpMethod.Get, SummaryPath).Query);
        Assert.Equal("2026-11-01", InputValue(html, "from"));
        Assert.Equal("2026-11-07", InputValue(html, "to"));
        Assert.Equal("3", InputValue(html, "top"));
        Assert.Matches("<input\\b[^>]*type=\"date\"[^>]*name=\"from\"", html);
        Assert.Matches("<input\\b[^>]*type=\"number\"[^>]*name=\"top\"[^>]*min=\"1\"[^>]*max=\"20\"", html);
        Assert.Matches("<form\\b[^>]*method=\"get\"[^>]*action=\"/Dashboard\"", html);
        Assert.Contains(">Last 30 days</a>", html);
        Assert.Equal(7, Count(Between(html, "aria-label=\"Orders per day\"", "</svg>"), "<rect\\b"));
    }

    [Fact]
    public async Task Empty_form_is_prefilled_with_the_effective_range_of_the_api()
    {
        await SignInAdminAsync();
        ScriptSummary(ApiJson.DashboardSummary(from: "2026-10-05", to: "2026-11-03"));

        var html = await GetHtmlAsync("/Dashboard?from=&to=&top=");

        Assert.Equal("", Fake.Single(HttpMethod.Get, SummaryPath).Query);
        Assert.Equal("2026-10-05", InputValue(html, "from"));
        Assert.Equal("2026-11-03", InputValue(html, "to"));
        Assert.Null(InputValue(html, "top"));
        Assert.Equal(30, Count(Between(html, "id=\"daily-data\"", "</table>"), "<tr><td>"));
    }

    [Fact]
    public async Task A_range_of_exactly_366_days_is_sent_to_the_api()
    {
        await SignInAdminAsync();
        ScriptSummary(ApiJson.DashboardSummary(from: "2025-11-01", to: "2026-11-01"));

        await GetHtmlAsync("/Dashboard?from=2025-11-01&to=2026-11-01&top=20");

        Assert.Equal("?from=2025-11-01&to=2026-11-01&top=20", Fake.Single(HttpMethod.Get, SummaryPath).Query);
    }

    [Theory]
    [InlineData("from=abc&to=2026-11-07", "from", "Enter a valid date (yyyy-MM-dd).")]
    [InlineData("from=2026-13-40", "from", "Enter a valid date (yyyy-MM-dd).")]
    [InlineData("to=2026-11-01T10:00:00", "to", "Enter a valid date (yyyy-MM-dd).")]
    [InlineData("from=2026-11-08&to=2026-11-07", "from", "The start date must be on or before the end date.")]
    [InlineData("from=2025-11-01&to=2026-11-02", "to", "The range can be at most 366 days.")]
    [InlineData("top=0", "top", "Top must be between 1 and 20.")]
    [InlineData("top=21", "top", "Top must be between 1 and 20.")]
    [InlineData("top=x", "top", null)]
    public async Task Invalid_input_shows_a_field_message_and_makes_no_api_call(string query, string field, string? message)
    {
        await SignInAdminAsync();

        var html = await GetHtmlAsync("/Dashboard?" + query);

        var error = HtmlHelpers.FieldError(html, field);
        Assert.NotNull(error);
        if (message != null) Assert.Equal(message, error);
        Assert.Empty(Fake.Requests);
        Assert.DoesNotContain("id=\"kpi-orders\"", html);
        Assert.Equal(0, Count(html, "<svg\\b"));
    }

    [Fact]
    public async Task Invalid_input_keeps_the_submitted_values_in_the_form()
    {
        await SignInAdminAsync();

        var html = await GetHtmlAsync("/Dashboard?from=2026-11-08&to=2026-11-07&top=4");

        Assert.Equal("2026-11-08", InputValue(html, "from"));
        Assert.Equal("2026-11-07", InputValue(html, "to"));
        Assert.Equal("4", InputValue(html, "top"));
        Assert.Null(HtmlHelpers.FieldError(html, "to"));
        Assert.Null(HtmlHelpers.FieldError(html, "top"));
        Assert.Empty(Fake.Requests);
    }

    [Fact]
    public async Task Api_400_validation_errors_are_shown_next_to_the_fields()
    {
        await SignInAdminAsync();
        Fake.On(HttpMethod.Get, SummaryPath, FakeResponse.Json(400, ApiJson.ValidationProblem(new Dictionary<string, string[]>
        {
            ["from"] = new[] { "From is not valid." },
            ["Top"] = new[] { "Top is out of range." },
            ["range"] = new[] { "Something else." }
        })));

        var html = await GetHtmlAsync("/Dashboard?from=2026-11-01&to=2026-11-07&top=3");

        Assert.Single(Fake.Calls(HttpMethod.Get, SummaryPath));
        Assert.Equal("From is not valid.", HtmlHelpers.FieldError(html, "from"));
        Assert.Equal("Top is out of range.", HtmlHelpers.FieldError(html, "top"));
        Assert.Null(HtmlHelpers.FieldError(html, "to"));
        Assert.Equal("Something else.", HtmlHelpers.FieldError(html, ""));
        Assert.DoesNotContain("id=\"kpi-orders\"", html);
        Assert.Equal("2026-11-01", InputValue(html, "from"));
    }

    [Fact]
    public async Task Api_404_shows_a_message_without_a_crash()
    {
        await SignInAdminAsync();
        Fake.On(HttpMethod.Get, SummaryPath, FakeResponse.Status(404));

        var html = await GetHtmlAsync("/Dashboard");

        Assert.Equal("Could not load the dashboard.", HtmlHelpers.FieldError(html, ""));
        Assert.DoesNotContain("id=\"kpi-orders\"", html);
    }

    // ---------- API failures ----------

    [Fact]
    public async Task Api_401_with_failed_refresh_signs_out_and_redirects_to_login()
    {
        await SignInAdminAsync(token: "tok-old", refresh: "r1");
        Fake.On(HttpMethod.Get, SummaryPath, FakeResponse.Status(401));
        Fake.On(HttpMethod.Post, "api/account/refresh", FakeResponse.Status(401));

        var resp = await GetAsync("/Dashboard?from=2026-11-01&to=2026-11-07");

        AssertLoginRedirect(resp, "/Dashboard?from=2026-11-01&to=2026-11-07");
        Assert.Single(Fake.Calls(HttpMethod.Post, "api/account/refresh"));
        Fake.ClearRequests();
        AssertLoginRedirect(await GetAsync("/Dashboard"), "/Dashboard");
        Assert.Empty(Fake.Requests);
    }

    [Fact]
    public async Task Api_403_redirects_to_access_denied()
    {
        await SignInAdminAsync();
        Fake.On(HttpMethod.Get, SummaryPath, FakeResponse.Status(403));

        var resp = await GetAsync("/Dashboard");

        Assert.True((int)resp.StatusCode is >= 300 and < 400);
        Assert.Contains("/Account/AccessDenied", resp.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Api_429_shows_too_many_requests_page()
    {
        await SignInAdminAsync();
        Fake.On(HttpMethod.Get, SummaryPath, FakeResponse.Status(429));

        using var resp = await GetAsync("/Dashboard");
        var html = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.TooManyRequests, resp.StatusCode);
        Assert.True(HtmlHelpers.HasText(html, ApiRateLimit.Message));
        Assert.False(HtmlHelpers.HasText(html, "HttpRequestException"));
    }

    [Fact]
    public async Task Api_500_shows_service_unavailable_page()
    {
        await SignInAdminAsync();
        Fake.On(HttpMethod.Get, SummaryPath, FakeResponse.Status(500));

        using var resp = await GetAsync("/Dashboard");
        var html = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.True(HtmlHelpers.HasText(html, ApiUnavailableException.FriendlyMessage));
    }

    [Fact]
    public async Task Api_unreachable_shows_service_unavailable_page()
    {
        await SignInAdminAsync();
        Fake.Throw(HttpMethod.Get, SummaryPath, new HttpRequestException("refused"));

        using var resp = await GetAsync("/Dashboard");
        var html = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.True(HtmlHelpers.HasText(html, ApiUnavailableException.FriendlyMessage));
    }

    // ---------- authorization and navigation ----------

    [Fact]
    public async Task Anonymous_goes_to_login_and_user_is_access_denied_without_api_calls()
    {
        using (var anon = await GetAsync("/Dashboard")) AssertLoginRedirect(anon, "/Dashboard");
        Assert.Empty(Fake.Requests);

        await SignInUserAsync();
        using var denied = await GetAsync("/Dashboard?from=2026-11-01&to=2026-11-07");
        Assert.True((int)denied.StatusCode is >= 300 and < 400);
        Assert.Contains("/Account/AccessDenied", denied.Headers.Location!.ToString());
        Assert.Empty(Fake.Requests);
    }

    [Fact]
    public async Task Nav_link_is_hidden_for_anonymous_and_plain_users()
    {
        var anonymous = await GetHtmlAsync("/Account/AccessDenied");
        Assert.DoesNotContain("href=\"/Dashboard\"", anonymous);

        await SignInUserAsync();
        var user = await GetHtmlAsync("/Account/AccessDenied");
        Assert.True(HtmlHelpers.HasText(user, "Hello, alice"));
        Assert.DoesNotContain("href=\"/Dashboard\"", user);
    }

    [Fact]
    public async Task Nav_link_is_shown_for_admins()
    {
        await SignInAdminAsync();

        var html = await GetHtmlAsync("/Account/AccessDenied");

        Assert.Contains("<a class=\"nav-link text-dark\" href=\"/Dashboard\">Dashboard</a>", html);
        Assert.Empty(Fake.Requests);
    }
}
