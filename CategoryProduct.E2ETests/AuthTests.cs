using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CategoryProduct.E2ETests;

[Collection("e2e")]
public sealed class AuthTests : BrowserTestBase
{
    private static readonly string[] AdminOnlyPaths = { "/Users", "/Inventory", "/Dashboard", "/Orders/Manage" };

    public AuthTests(E2EFixture fixture) : base(fixture)
    {
    }

    [E2EFact]
    public Task Register_Login_Logout_Works() => RunAsync(async page =>
    {
        var user = E2EData.Name("u");
        var password = E2EData.Password();

        // Cookie names before signing in (the anti-forgery cookie is set by the form page itself).
        await page.GotoAsync("/Account/Register");
        var before = (await page.Context.CookiesAsync()).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

        await Steps.SubmitRegisterFormAsync(page, user, password, password);
        await Steps.ExpectSignedInAsync(page, user);

        // The auth cookie is whatever appeared with the sign-in (its name is not hard-coded).
        var authCookies = (await page.Context.CookiesAsync()).Where(c => !before.Contains(c.Name)).ToList();
        Assert.NotEmpty(authCookies);
        foreach (var cookie in authCookies)
        {
            Assert.True(cookie.HttpOnly, $"cookie {cookie.Name} must be HttpOnly");
            Assert.Equal(SameSiteAttribute.Lax, cookie.SameSite);
        }
        var authNames = authCookies.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

        await Steps.LogoutAsync(page);
        await Expect(Steps.NavLink(page, "Login")).ToBeVisibleAsync();
        await Expect(Steps.NavLink(page, "Register")).ToBeVisibleAsync();
        await Expect(page.GetByText("Hello,")).ToHaveCountAsync(0);
        var afterLogout = await page.Context.CookiesAsync();
        Assert.DoesNotContain(afterLogout, c => authNames.Contains(c.Name));

        await Steps.LoginAsync(page, user, password);
        var afterLogin = (await page.Context.CookiesAsync()).Where(c => authNames.Contains(c.Name)).ToList();
        Assert.NotEmpty(afterLogin);
        Assert.All(afterLogin, c =>
        {
            Assert.True(c.HttpOnly, $"cookie {c.Name} must be HttpOnly");
            Assert.Equal(SameSiteAttribute.Lax, c.SameSite);
        });
    });

    [E2EFact]
    public Task Register_ClientSideValidation_BlocksInvalidFormWithoutRequest() => RunAsync(async page =>
    {
        var posts = 0;
        page.Request += (_, request) =>
        {
            if (request.Method == "POST" && IsPath(request.Url, "/Account/Register"))
                Interlocked.Increment(ref posts);
        };

        await page.GotoAsync("/Account/Register");
        await Steps.SubmitRegisterFormAsync(page, "ab", "abc", "xyz");

        // jQuery Validate (unobtrusive) shows the field messages and cancels the submit.
        await Expect(page.Locator("span[data-valmsg-for='UserName']")).ToBeVisibleAsync();
        await Expect(page.Locator("span[data-valmsg-for='Password']")).ToBeVisibleAsync();
        await Expect(page.Locator("span[data-valmsg-for='ConfirmPassword']")).ToHaveTextAsync("Passwords do not match.");
        await Expect(page).ToHaveURLAsync(new Regex(@"/Account/Register$"));
        Assert.Equal(0, Volatile.Read(ref posts));

        var user = E2EData.Name("u");
        var password = E2EData.Password();
        await Steps.SubmitRegisterFormAsync(page, user, password, password);
        await Steps.ExpectSignedInAsync(page, user);
        Assert.Equal(1, Volatile.Read(ref posts));
    });

    [E2EFact]
    public Task Login_WrongPassword_ShowsErrorAndStays() => RunAsync(async page =>
    {
        var user = E2EData.Name("u");
        await Steps.RegisterAsync(page, user, E2EData.Password());
        await Steps.LogoutAsync(page);

        await Steps.SubmitLoginFormAsync(page, user, E2EData.Password());

        await Steps.ExpectOrRateLimitAsync(page, () =>
            Expect(page.GetByText("Invalid username or password.", new() { Exact = true })).ToBeVisibleAsync());
        await Expect(page).ToHaveURLAsync(new Regex(@"/Account/Login$"));
        await Expect(Steps.HelloText(page, user)).ToHaveCountAsync(0);
    });

    [E2EFact]
    public Task NonAdmin_AdminPages_AccessDenied_And_Anonymous_RedirectToLogin() => RunAsync(async page =>
    {
        foreach (var path in AdminOnlyPaths)
        {
            await page.GotoAsync(path);
            await Expect(page).ToHaveURLAsync(new Regex(@"/Account/Login\?ReturnUrl="));
        }

        await Steps.RegisterAsync(page, E2EData.Name("u"), E2EData.Password());

        foreach (var path in AdminOnlyPaths)
        {
            await page.GotoAsync(path);
            await Expect(page).ToHaveURLAsync(new Regex(@"/Account/AccessDenied"));
            await Expect(page.GetByText("You don't have permission to do this.", new() { Exact = true })).ToBeVisibleAsync();
        }
    });

    [E2EFact]
    public Task ForgotPassword_ShowsGenericConfirmation_ForKnownAndUnknownUser() => RunAsync(async page =>
    {
        var user = E2EData.Name("u");
        await Steps.RegisterAsync(page, user, E2EData.Password());
        await Steps.LogoutAsync(page);

        var known = await SubmitForgotPasswordAsync(page, user);
        var unknown = await SubmitForgotPasswordAsync(page, E2EData.Name("nobody"));

        // Same generic text for both: no account enumeration through the UI. Email is not verified (A6).
        Assert.False(string.IsNullOrWhiteSpace(known));
        Assert.Equal(known, unknown);
    });

    private static async Task<string> SubmitForgotPasswordAsync(IPage page, string userNameOrEmail)
    {
        await page.GotoAsync("/Account/ForgotPassword");
        await page.GetByLabel("User name or email", new() { Exact = true }).FillAsync(userNameOrEmail);
        await page.GetByRole(AriaRole.Button, new() { Name = "Send reset link", Exact = true }).ClickAsync();
        var confirmation = page.Locator("#forgot-confirmation");
        await Steps.ExpectOrRateLimitAsync(page, () => Expect(confirmation).ToBeVisibleAsync());
        return (await confirmation.InnerTextAsync()).Trim();
    }

    private static bool IsPath(string url, string path) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && string.Equals(uri.AbsolutePath.TrimEnd('/'), path, StringComparison.OrdinalIgnoreCase);
}
