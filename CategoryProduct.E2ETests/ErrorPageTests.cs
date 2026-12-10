using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CategoryProduct.E2ETests;

[Collection("e2e")]
public sealed class ErrorPageTests : BrowserTestBase
{
    public ErrorPageTests(E2EFixture fixture) : base(fixture)
    {
    }

    [E2EFact]
    public Task ErrorPage_ShowsGenericMessage_WithoutStackTrace() => RunAsync(async page =>
    {
        // A signed-in visitor; /Home/Error is a real route (status 500, no exception, no test-only endpoint).
        await Steps.RegisterAsync(page, E2EData.Name("u"), E2EData.Password());

        await page.GotoAsync("/Home/Error");

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Something went wrong", Exact = true }))
            .ToBeVisibleAsync();
        var text = await page.Locator("body").InnerTextAsync();
        var html = await page.ContentAsync();
        // innerText keeps the whitespace of a <pre> stack trace; the raw HTML is checked for file/line markers.
        Assert.DoesNotContain("   at ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        Assert.DoesNotContain(".cs:line", text, StringComparison.Ordinal);
        Assert.DoesNotContain(".cs:line", html, StringComparison.Ordinal);
    });
}
