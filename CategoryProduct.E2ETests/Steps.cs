using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CategoryProduct.E2ETests;

/// <summary>
/// Shared UI steps. Every step ends with a web-first assertion on its visible outcome; locators are roles,
/// labels, visible text and the ids/attributes the views already have (texts verified against the MVC views).
/// </summary>
public static class Steps
{
    public const string RateLimitedMessage = "Rate limited by the API: start the stack with docker-compose.e2e.yml";

    /// <summary>Price used by the shop helpers; 2 items cost 25.00.</summary>
    public const string ProductPrice = "12.50";

    // Texts the MVC shows when the API answered 429 (AccountController, ApiRateLimit.Message, TooManyRequests view).
    private static readonly string[] RateLimitTexts =
    {
        "Too many login attempts",
        "Too many attempts. Try again in a minute.",
        "Too many requests",
    };

    // ---------- Account ----------

    public static async Task RegisterAsync(IPage page, string user, string password)
    {
        await page.GotoAsync("/Account/Register");
        await SubmitRegisterFormAsync(page, user, password, password);
        await ExpectSignedInAsync(page, user);
    }

    /// <summary>Fills the Register form on the current page and clicks Register (no outcome assertion).</summary>
    public static async Task SubmitRegisterFormAsync(IPage page, string user, string password, string confirmPassword)
    {
        await page.GetByLabel("User name", new() { Exact = true }).FillAsync(user);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await page.GetByLabel("Confirm password", new() { Exact = true }).FillAsync(confirmPassword);
        await SubmitAsync(page.GetByRole(AriaRole.Button, new() { Name = "Register", Exact = true }));
    }

    public static async Task LoginAsync(IPage page, string user, string password)
    {
        await SubmitLoginFormAsync(page, user, password);
        await ExpectSignedInAsync(page, user);
    }

    public static Task LoginAsAdminAsync(IPage page, E2EFixture fixture) =>
        LoginAsync(page, fixture.AdminUserName, fixture.AdminPassword);

    /// <summary>Opens /Account/Login, fills the form and clicks Login (no outcome assertion).</summary>
    public static async Task SubmitLoginFormAsync(IPage page, string user, string password)
    {
        await page.GotoAsync("/Account/Login");
        await page.GetByLabel("User name", new() { Exact = true }).FillAsync(user);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Login", Exact = true }).ClickAsync();
    }

    public static async Task LogoutAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Button, new() { Name = "Logout", Exact = true }).ClickAsync();
        await ExpectOrRateLimitAsync(page, () => Expect(NavLink(page, "Login")).ToBeVisibleAsync());
    }

    public static Task ExpectSignedInAsync(IPage page, string user) =>
        ExpectOrRateLimitAsync(page, () => Expect(HelloText(page, user)).ToBeVisibleAsync());

    /// <summary>The navbar greeting of the signed-in user.</summary>
    public static ILocator HelloText(IPage page, string user) =>
        page.GetByText($"Hello, {user}", new() { Exact = true });

    /// <summary>A link inside the navbar (the pages repeat some link texts, for example Register on Login).</summary>
    public static ILocator NavLink(IPage page, string name) =>
        page.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link, new() { Name = name, Exact = true });

    // ---------- Catalog (Admin) ----------

    public static async Task CreateCategoryAsync(IPage page, string name)
    {
        await page.GotoAsync("/Categories/Create");
        await page.GetByLabel("Name", new() { Exact = true }).FillAsync(name);
        await page.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
        await ExpectLeftAsync(page, "/Categories/Create");
        await ExpectCategoryListedAsync(page, name);
    }

    /// <summary>The Categories list is paged: search by the unique name instead of assuming page 1.</summary>
    public static async Task ExpectCategoryListedAsync(IPage page, string name)
    {
        await page.GotoAsync($"/Categories?search={Uri.EscapeDataString(name)}");
        await ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByRole(AriaRole.Cell, new() { Name = name, Exact = true })).ToBeVisibleAsync());
    }

    /// <summary>Creates a product through the form and returns its id (read from the list's Details link).</summary>
    public static async Task<int> CreateProductAsync(IPage page, string name, string price, int quantity, string categoryName)
    {
        await page.GotoAsync("/Products/Create");
        await FillProductFormAsync(page, name, price, quantity, categoryName);
        await page.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
        await ExpectLeftAsync(page, "/Products/Create");
        return await FindProductIdAsync(page, name);
    }

    public static async Task FillProductFormAsync(IPage page, string name, string price, int quantity, string categoryName)
    {
        await page.GetByLabel("Name", new() { Exact = true }).FillAsync(name);
        await page.GetByLabel("Price", new() { Exact = true }).FillAsync(price);
        await page.GetByLabel("Quantity", new() { Exact = true }).FillAsync(quantity.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.GetByLabel("CategoryId", new() { Exact = true })
            .SelectOptionAsync(new SelectOptionValue { Label = categoryName });
    }

    /// <summary>The product row in the (paged) list, found by searching its unique name.</summary>
    public static async Task<ILocator> ProductRowAsync(IPage page, string name)
    {
        await page.GotoAsync($"/Products?search={Uri.EscapeDataString(name)}");
        var row = page.GetByRole(AriaRole.Row).Filter(new() { HasText = name });
        await ExpectOrRateLimitAsync(page, () => Expect(row).ToBeVisibleAsync());
        return row;
    }

    public static async Task<int> FindProductIdAsync(IPage page, string name)
    {
        var row = await ProductRowAsync(page, name);
        var href = await row.GetByRole(AriaRole.Link, new() { Name = "Details", Exact = true }).GetAttributeAsync("href");
        var match = Regex.Match(href ?? string.Empty, @"/Products/Details/(\d+)");
        if (!match.Success)
            throw new InvalidOperationException($"Unexpected Details link for product {name}: '{href}'");
        return int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Admin: creates a fresh category and a product (price 12.50) and returns the product id and name.</summary>
    public static async Task<(int ProductId, string ProductName)> CreateShopProductAsync(IPage adminPage, int quantity)
    {
        var category = E2EData.Name("cat");
        var product = E2EData.Name("prod");
        await CreateCategoryAsync(adminPage, category);
        var id = await CreateProductAsync(adminPage, product, ProductPrice, quantity, category);
        return (id, product);
    }

    /// <summary>Admin: opens the product Details page, picks the file and clicks Upload image (no outcome assertion).</summary>
    public static async Task UploadImageAsync(IPage page, int productId, FilePayload file)
    {
        await page.GotoAsync($"/Products/Details/{productId}");
        await page.Locator("input[type=file]").SetInputFilesAsync(file);
        await page.GetByRole(AriaRole.Button, new() { Name = "Upload image", Exact = true }).ClickAsync();
    }

    // ---------- Cart, orders, payments ----------

    public static async Task AddToCartAsync(IPage page, int productId, int quantity)
    {
        await page.GotoAsync($"/Products/Details/{productId}");
        await page.Locator("input[name=quantity]").FillAsync(quantity.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.GetByRole(AriaRole.Button, new() { Name = "Add to cart", Exact = true }).ClickAsync();
        await ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByText("Added to cart.", new() { Exact = true })).ToBeVisibleAsync());
    }

    /// <summary>Checks the cart out and returns the new order id (from the Orders/{id} URL).</summary>
    public static async Task<int> CheckoutAsync(IPage page)
    {
        await page.GotoAsync("/Cart");
        await page.GetByRole(AriaRole.Button, new() { Name = "Checkout", Exact = true }).ClickAsync();
        await ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByText("Order placed.", new() { Exact = true })).ToBeVisibleAsync());
        await Expect(page).ToHaveURLAsync(new Regex(@"/Orders/\d+$"));
        var match = Regex.Match(page.Url, @"/Orders/(\d+)$");
        if (!match.Success)
            throw new InvalidOperationException($"Unexpected order URL: {page.Url}");
        return int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Adds the product to the cart and checks out; the page ends on the order details.</summary>
    public static async Task<int> PlaceOrderAsync(IPage page, int productId, int quantity)
    {
        await AddToCartAsync(page, productId, quantity);
        return await CheckoutAsync(page);
    }

    /// <summary>The 026 "Pay now" form of the order details page.</summary>
    public static ILocator PayForm(IPage page) => page.Locator("#pay-now-form");

    /// <summary>On the order details page: selects the fake token and clicks the pay button (no outcome assertion).</summary>
    public static async Task PayAsync(IPage page, string token)
    {
        await page.GetByLabel("Test payment token", new() { Exact = true })
            .SelectOptionAsync(new SelectOptionValue { Value = token });
        // The button text is "Pay <total>"; it is the only button of the form.
        await PayForm(page).GetByRole(AriaRole.Button).ClickAsync();
    }

    /// <summary>On the order details page: clicks Cancel order and waits for the confirmation.</summary>
    public static async Task CancelOrderAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Button, new() { Name = "Cancel order", Exact = true }).ClickAsync();
        await ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByText("Order cancelled.", new() { Exact = true })).ToBeVisibleAsync());
    }

    /// <summary>A status or payment badge with exactly this text.</summary>
    public static ILocator Badge(IPage page, string text) => page.GetByText(text, new() { Exact = true });

    // ---------- Helpers ----------

    /// <summary>
    /// Submits a form with its submit button by keyboard (focus + Enter) instead of a mouse click.
    /// After a client-side validation failure, moving focus to the button re-validates the edited field
    /// and removes its error message; the layout shifts and a mouse click can land beside the moved
    /// button, so the form is never submitted. Enter on the focused button is not affected by the shift.
    /// </summary>
    public static Task SubmitAsync(ILocator submitButton) => submitButton.PressAsync("Enter");

    /// <summary>Waits until the browser navigated away from <paramref name="path"/> (a successful POST redirects).</summary>
    public static Task ExpectLeftAsync(IPage page, string path) =>
        ExpectOrRateLimitAsync(page, () =>
            Expect(page).Not.ToHaveURLAsync(new Regex(Regex.Escape(path) + @"(\?.*)?$", RegexOptions.IgnoreCase)));

    /// <summary>Runs a web-first assertion; when it fails on a rate-limit page, fails with a clear message instead.</summary>
    public static async Task ExpectOrRateLimitAsync(IPage page, Func<Task> assertion)
    {
        try
        {
            await assertion();
        }
        catch (Exception ex)
        {
            if (await IsRateLimitedAsync(page))
                throw new InvalidOperationException(RateLimitedMessage, ex);
            throw;
        }
    }

    private static async Task<bool> IsRateLimitedAsync(IPage page)
    {
        try
        {
            var html = await page.ContentAsync();
            return RateLimitTexts.Any(t => html.Contains(t, StringComparison.Ordinal));
        }
        catch (Exception)
        {
            return false;
        }
    }
}
