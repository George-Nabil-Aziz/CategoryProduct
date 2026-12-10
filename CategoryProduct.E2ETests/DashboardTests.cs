using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CategoryProduct.E2ETests;

/// <summary>
/// The 027 Admin dashboard in a real browser: KPI cards, server-rendered SVG charts, top products, no console
/// errors, and the invalid-range field message. Assertions are structural: the numbers depend on other tests' data.
/// </summary>
[Collection("e2e")]
public sealed class DashboardTests : BrowserTestBase
{
    private static readonly string[] KpiIds = { "kpi-orders", "kpi-revenue", "kpi-aov", "kpi-new-users", "kpi-low-stock" };
    private static readonly string[] ChartLabels = { "Orders per day", "Revenue per day" };

    public DashboardTests(E2EFixture fixture) : base(fixture)
    {
    }

    [E2EFact]
    public Task Dashboard_Renders_Kpis_And_Svg_Charts() => RunAsync(async page =>
    {
        await Steps.LoginAsAdminAsync(page, Fixture);

        var consoleErrors = new ConcurrentQueue<string>();
        page.Console += (_, message) =>
        {
            if (message.Type == "error")
                consoleErrors.Enqueue(message.Text);
        };

        await page.GotoAsync("/Dashboard");
        await Steps.ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Dashboard", Exact = true })).ToBeVisibleAsync());

        foreach (var id in KpiIds)
            await Expect(page.Locator($"#{id}")).ToBeVisibleAsync();

        foreach (var label in ChartLabels)
        {
            // <svg role="img" aria-label="..."> from _DailyBarChart; one <rect> per day of the range
            // (a zero-value bar has height 0, so the bars are counted, not checked for visibility).
            var chart = page.GetByRole(AriaRole.Img, new() { Name = label, Exact = true });
            await Expect(chart).ToBeVisibleAsync();
            var bars = await chart.Locator("rect").CountAsync();
            Assert.True(bars >= 1, $"chart '{label}' has no <rect>");
        }

        // Top products table, or its empty state.
        await Expect(page.Locator("#top-products").Or(page.Locator("#no-sales"))).ToBeVisibleAsync();

        Assert.True(consoleErrors.IsEmpty, "Browser console errors: " + string.Join(" | ", consoleErrors));

        // Invalid range (from after to): field message next to the date inputs, no cards.
        await page.GetByLabel("From", new() { Exact = true }).FillAsync("2026-02-10");
        await page.GetByLabel("To", new() { Exact = true }).FillAsync("2026-02-01");
        await page.GetByRole(AriaRole.Button, new() { Name = "Show", Exact = true }).ClickAsync();

        await Expect(page).ToHaveURLAsync(new Regex(@"/Dashboard\?.*from=2026-02-10"));
        await Expect(page.Locator("span[data-valmsg-for='from']"))
            .ToHaveTextAsync("The start date must be on or before the end date.");
        foreach (var id in KpiIds)
            await Expect(page.Locator($"#{id}")).ToHaveCountAsync(0);
    });
}
