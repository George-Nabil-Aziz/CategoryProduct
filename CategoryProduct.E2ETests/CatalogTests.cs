using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CategoryProduct.E2ETests;

[Collection("e2e")]
public sealed class CatalogTests : BrowserTestBase
{
    public CatalogTests(E2EFixture fixture) : base(fixture)
    {
    }

    [E2EFact]
    public Task Category_Create_ClientValidation_And_Success() => RunAsync(async page =>
    {
        await Steps.LoginAsAdminAsync(page, Fixture);
        var posts = CountPosts(page, "/Categories/Create");

        await page.GotoAsync("/Categories/Create");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();

        await Expect(page.Locator("span[data-valmsg-for='Name']")).ToHaveTextAsync("The Name field is required.");
        await Expect(page).ToHaveURLAsync(new Regex(@"/Categories/Create$"));
        Assert.Equal(0, posts.Count);

        var name = E2EData.Name("cat");
        await page.GetByLabel("Name", new() { Exact = true }).FillAsync(name);
        await Steps.SubmitAsync(page.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }));
        await Steps.ExpectLeftAsync(page, "/Categories/Create");
        Assert.Equal(1, posts.Count);

        await Steps.ExpectCategoryListedAsync(page, name);
    });

    [E2EFact]
    public Task Product_Create_ClientValidation_And_Success() => RunAsync(async page =>
    {
        await Steps.LoginAsAdminAsync(page, Fixture);
        var category = E2EData.Name("cat");
        await Steps.CreateCategoryAsync(page, category);
        var posts = CountPosts(page, "/Products/Create");

        await page.GotoAsync("/Products/Create");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();

        await Expect(page.Locator("span[data-valmsg-for='Name']")).ToHaveTextAsync("The Name field is required.");
        // Empty <select>: the implicit required rule ("The CategoryId field is required.") or the model's
        // Range message ("Please select a category."), whichever jQuery Validate reports first.
        await Expect(page.Locator("span[data-valmsg-for='CategoryId']"))
            .ToHaveTextAsync(new Regex(@"required|Please select a category\."));
        await Expect(page).ToHaveURLAsync(new Regex(@"/Products/Create$"));
        Assert.Equal(0, posts.Count);

        var name = E2EData.Name("prod");
        await Steps.FillProductFormAsync(page, name, Steps.ProductPrice, 5, category);
        await Steps.SubmitAsync(page.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }));
        await Steps.ExpectLeftAsync(page, "/Products/Create");
        Assert.Equal(1, posts.Count);

        var row = await Steps.ProductRowAsync(page, name);
        await Expect(row).ToContainTextAsync(new Regex(@"12[.,]50?"));
        await Expect(row.GetByRole(AriaRole.Cell, new() { Name = "5", Exact = true })).ToBeVisibleAsync();
        await Expect(row.GetByRole(AriaRole.Cell, new() { Name = category, Exact = true })).ToBeVisibleAsync();
    });

    [E2EFact]
    public Task Product_ImageUpload_RendersImage() => RunAsync(async page =>
    {
        await Steps.LoginAsAdminAsync(page, Fixture);
        var (productId, name) = await Steps.CreateShopProductAsync(page, 5);

        await Steps.UploadImageAsync(page, productId, new FilePayload
        {
            Name = "e2e.png",
            MimeType = "image/png",
            Buffer = TestImage.Png,
        });

        await Steps.ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByAltText(name, new() { Exact = true })).ToBeVisibleAsync());
        // The image really loaded and decoded (not just the tag): Playwright polls the predicate, no sleep.
        await page.WaitForFunctionAsync(
            "alt => Array.from(document.images).some(i => i.alt === alt && i.complete && i.naturalWidth > 0)",
            name);
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Replace image", Exact = true })).ToBeVisibleAsync();
    });

    [E2EFact]
    public Task Product_ImageUpload_RejectsNonImage() => RunAsync(async page =>
    {
        await Steps.LoginAsAdminAsync(page, Fixture);
        var (productId, name) = await Steps.CreateShopProductAsync(page, 5);

        await Steps.UploadImageAsync(page, productId, new FilePayload
        {
            Name = "x.png",
            MimeType = "image/png",
            Buffer = Encoding.UTF8.GetBytes("this is not an image"),
        });

        // API check of the file header (magic bytes), shown in the Details validation summary.
        await Steps.ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByText("The file content does not match a supported image format.", new() { Exact = true }))
                .ToBeVisibleAsync());
        await Expect(page.GetByAltText(name, new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Upload image", Exact = true })).ToBeVisibleAsync();
    });

    /// <summary>Counts POST requests the page sends to <paramref name="path"/> (proves client validation sent nothing).</summary>
    private static PostCounter CountPosts(IPage page, string path)
    {
        var counter = new PostCounter();
        page.Request += (_, request) =>
        {
            if (request.Method == "POST"
                && Uri.TryCreate(request.Url, UriKind.Absolute, out var uri)
                && string.Equals(uri.AbsolutePath.TrimEnd('/'), path, StringComparison.OrdinalIgnoreCase))
                counter.Increment();
        };
        return counter;
    }

    private sealed class PostCounter
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Increment() => Interlocked.Increment(ref _count);
    }
}
