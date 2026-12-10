using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CategoryProduct.E2ETests;

/// <summary>
/// The money path: an Admin context creates a fresh product (quantity 5, price 12.50) and a separate user context
/// (own cookie jar) shops. Every test creates its own data, so the tests are order-independent.
/// </summary>
[Collection("e2e")]
public sealed class OrderFlowTests : BrowserTestBase
{
    private const int Stock = 5;

    public OrderFlowTests(E2EFixture fixture) : base(fixture)
    {
    }

    [E2EFact]
    public Task AddToCart_Checkout_OrderAppearsInMyOrders() => RunAsync(async page =>
    {
        var (productId, productName) = await NewProductAsAdminAsync();
        await Steps.RegisterAsync(page, E2EData.Name("u"), E2EData.Password());

        await Steps.AddToCartAsync(page, productId, 2);
        await page.GotoAsync("/Cart");
        var line = page.GetByRole(AriaRole.Row).Filter(new() { HasText = productName });
        await Expect(line.GetByRole(AriaRole.Cell, new() { Name = "25.00", Exact = true })).ToBeVisibleAsync();
        await Expect(page.Locator("tfoot")).ToContainTextAsync("25.00");

        var orderId = await Steps.CheckoutAsync(page);
        await Expect(Steps.Badge(page, "Pending")).ToBeVisibleAsync();
        await Expect(page.Locator("tfoot")).ToContainTextAsync("25.00");

        await page.GotoAsync("/Orders");
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = $"#{orderId}", Exact = true })).ToBeVisibleAsync();

        await page.GotoAsync("/Cart");
        await Expect(page.GetByText("Your cart is empty.", new() { Exact = true })).ToBeVisibleAsync();
    });

    [E2EFact]
    public Task Pay_WithApproveToken_MarksOrderPaid() => RunAsync(async page =>
    {
        var (productId, _) = await NewProductAsAdminAsync();
        await Steps.RegisterAsync(page, E2EData.Name("u"), E2EData.Password());
        await Steps.PlaceOrderAsync(page, productId, 2);
        await Expect(Steps.Badge(page, "Unpaid")).ToBeVisibleAsync();

        await Steps.PayAsync(page, "tok_visa");

        await Steps.ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByText("Payment received.", new() { Exact = true })).ToBeVisibleAsync());
        await Expect(Steps.Badge(page, "Paid")).ToBeVisibleAsync();
        await Expect(Steps.PayForm(page)).ToHaveCountAsync(0);
    });

    [E2EFact]
    public Task Pay_WithDeclineToken_ShowsError_AndOrderStaysUnpaid() => RunAsync(async page =>
    {
        var (productId, _) = await NewProductAsAdminAsync();
        await Steps.RegisterAsync(page, E2EData.Name("u"), E2EData.Password());
        await Steps.PlaceOrderAsync(page, productId, 2);

        await Steps.PayAsync(page, "tok_decline");

        await Steps.ExpectOrRateLimitAsync(page, () =>
            Expect(page.Locator(".alert-danger")).ToHaveTextAsync(new Regex(@"^\s*Payment declined")));
        await Expect(Steps.PayForm(page)).ToBeVisibleAsync();
        await Expect(Steps.Badge(page, "Unpaid")).ToBeVisibleAsync();
        await Expect(Steps.Badge(page, "Paid")).ToHaveCountAsync(0);
    });

    [E2EFact]
    public Task Cancel_PaidOrder_Refunds_AndRestoresStock() => RunAsync(async page =>
    {
        var admin = await NewAdminPageAsync();
        var (productId, _) = await Steps.CreateShopProductAsync(admin, Stock);
        await Steps.RegisterAsync(page, E2EData.Name("u"), E2EData.Password());
        await Steps.PlaceOrderAsync(page, productId, 2);
        await Steps.PayAsync(page, "tok_visa");
        await Steps.ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByText("Payment received.", new() { Exact = true })).ToBeVisibleAsync());

        await Steps.CancelOrderAsync(page);

        await Expect(Steps.Badge(page, "Cancelled")).ToBeVisibleAsync();
        await Expect(Steps.Badge(page, "Refunded")).ToBeVisibleAsync();

        // Stock restored: the Admin stock history page of this product shows the original quantity.
        await admin.GotoAsync($"/Inventory/Product/{productId}");
        await Steps.ExpectOrRateLimitAsync(admin, () =>
            Expect(admin.Locator("p", new() { HasText = "Quantity:" }).Locator("strong").First)
                .ToHaveTextAsync(Stock.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    });

    [E2EFact]
    public Task Admin_Confirms_Order_OnManageOrders() => RunAsync(async page =>
    {
        var admin = await NewAdminPageAsync();
        var (productId, _) = await Steps.CreateShopProductAsync(admin, Stock);
        await Steps.RegisterAsync(page, E2EData.Name("u"), E2EData.Password());
        var orderId = await Steps.PlaceOrderAsync(page, productId, 1);

        // Manage lists newest first (all statuses), so the order just placed is on the first page.
        await admin.GotoAsync("/Orders/Manage");
        var row = admin.GetByRole(AriaRole.Row).Filter(new()
        {
            Has = admin.GetByRole(AriaRole.Cell, new() { Name = $"#{orderId}", Exact = true }),
        });
        await Steps.ExpectOrRateLimitAsync(admin, () => Expect(row).ToBeVisibleAsync());
        await Expect(row.GetByText("Pending", new() { Exact = true })).ToBeVisibleAsync();

        await row.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();

        await Steps.ExpectOrRateLimitAsync(admin, () =>
            Expect(admin.GetByText("Order updated.", new() { Exact = true })).ToBeVisibleAsync());
        await Expect(row.GetByText("Confirmed", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(row.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true })).ToHaveCountAsync(0);
    });

    private async Task<IPage> NewAdminPageAsync()
    {
        var admin = await NewPageAsync();
        await Steps.LoginAsAdminAsync(admin, Fixture);
        return admin;
    }

    private async Task<(int ProductId, string ProductName)> NewProductAsAdminAsync()
    {
        var admin = await NewPageAsync();
        await Steps.LoginAsAdminAsync(admin, Fixture);
        return await Steps.CreateShopProductAsync(admin, Stock);
    }
}
