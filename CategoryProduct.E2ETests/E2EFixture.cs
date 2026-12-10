using Microsoft.Playwright;

namespace CategoryProduct.E2ETests;

[CollectionDefinition("e2e")]
public sealed class E2ECollection : ICollectionFixture<E2EFixture>
{
}

/// <summary>
/// One Playwright driver and one Chromium per test run. When <c>E2E_BASE_URL</c> is not set it does nothing
/// (every test is skipped). When it is set, missing admin variables or an unreachable stack FAIL the tests
/// with one clear message: a skip would let CI go green with zero coverage.
/// </summary>
public sealed class E2EFixture : IAsyncLifetime
{
    public const float ActionTimeoutMs = 15_000;
    public const float NavigationTimeoutMs = 30_000;

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public IBrowser Browser =>
        _browser ?? throw new InvalidOperationException("E2E: the browser was not started (is E2E_BASE_URL set?)");

    public Uri BaseUrl => E2EEnvironment.BaseUrl;

    public string AdminUserName => E2EEnvironment.AdminUserName;

    public string AdminPassword => E2EEnvironment.AdminPassword;

    public async Task InitializeAsync()
    {
        if (!E2EEnvironment.IsConfigured)
            return;

        E2EEnvironment.RequireAdminCredentials();
        var baseUrl = E2EEnvironment.BaseUrl;
        await PreflightAsync(baseUrl);

        Assertions.SetDefaultExpectTimeout(ActionTimeoutMs);
        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = !E2EEnvironment.Headed,
            SlowMo = E2EEnvironment.SlowMoMs,
        });
    }

    public async Task DisposeAsync()
    {
        if (_browser != null)
            await _browser.CloseAsync();
        _playwright?.Dispose();
    }

    private static async Task PreflightAsync(Uri baseUrl)
    {
        const string hint =
            "Start the stack: docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d --build";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var response = await http.GetAsync(baseUrl);
            var status = (int)response.StatusCode;
            if (status < 200 || status >= 400)
                throw new InvalidOperationException($"E2E: cannot reach {baseUrl} (HTTP {status}). {hint}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException($"E2E: cannot reach {baseUrl} ({ex.Message}). {hint}", ex);
        }
    }
}
