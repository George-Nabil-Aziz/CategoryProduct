using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Playwright;

namespace CategoryProduct.E2ETests;

/// <summary>
/// Base of every browser test: an isolated context (own cookie jar) per page, fixed locale/time zone/viewport,
/// default timeouts, tracing, and failure-only artifacts. xunit v2 has no outcome hook, so every test body runs
/// inside <see cref="RunAsync"/>, which saves <c>&lt;Class&gt;.&lt;Test&gt;.png|zip|txt</c> when the body throws
/// and rethrows the original exception.
/// </summary>
[Collection("e2e")]
public abstract class BrowserTestBase
{
    private readonly List<BrowserSession> _sessions = new();

    protected BrowserTestBase(E2EFixture fixture)
    {
        Fixture = fixture;
    }

    protected E2EFixture Fixture { get; }

    /// <summary>
    /// Runs one test. <paramref name="body"/> receives the first page; more isolated pages (for example an Admin
    /// next to a user) come from <see cref="NewPageAsync"/>.
    /// </summary>
    protected async Task RunAsync(Func<IPage, Task> body, [CallerMemberName] string test = "")
    {
        var name = $"{GetType().Name}.{test}";
        try
        {
            var page = await NewPageAsync();
            await body(page);
        }
        catch (Exception ex)
        {
            await CaptureFailureAsync(name, ex);
            throw;
        }
        finally
        {
            await CloseSessionsAsync();
        }
    }

    /// <summary>A new page in a new, isolated browser context (no shared cookies).</summary>
    protected async Task<IPage> NewPageAsync()
    {
        var context = await Fixture.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Fixture.BaseUrl.ToString(),
            Locale = "en-US",
            TimezoneId = "UTC",
            ViewportSize = new ViewportSize { Width = 1280, Height = 900 },
        });
        context.SetDefaultTimeout(E2EFixture.ActionTimeoutMs);
        context.SetDefaultNavigationTimeout(E2EFixture.NavigationTimeoutMs);

        var session = new BrowserSession(context);
        _sessions.Add(session);

        await context.Tracing.StartAsync(new TracingStartOptions
        {
            Screenshots = true,
            Snapshots = true,
            Sources = false,
        });
        session.Tracing = true;

        var page = await context.NewPageAsync();
        session.Page = page;
        page.Console += (_, message) => session.Console.Enqueue($"[{message.Type}] {message.Text}");
        page.RequestFailed += (_, request) =>
            session.FailedRequests.Enqueue($"{request.Method} {request.Url} ({request.Failure})");
        page.Response += (_, response) =>
        {
            if (response.Status >= 500)
                session.ServerErrors.Enqueue($"{response.Status} {response.Request.Method} {response.Url}");
        };
        return page;
    }

    private async Task CaptureFailureAsync(string name, Exception failure)
    {
        var dir = E2EEnvironment.ResultsDir;
        var text = new StringBuilder();
        text.AppendLine($"Test: {name}");
        text.AppendLine($"Failure: {failure.GetType().Name}: {failure.Message}");

        try
        {
            Directory.CreateDirectory(dir);
        }
        catch (Exception ex)
        {
            // Never hide the test failure behind an artifact problem.
            Console.Error.WriteLine($"E2E: cannot create {dir}: {ex.Message}");
            return;
        }

        for (var i = 0; i < _sessions.Count; i++)
        {
            var session = _sessions[i];
            var file = Path.Combine(dir, i == 0 ? name : $"{name}.page{i + 1}");
            text.AppendLine();
            text.AppendLine($"--- page {i + 1} ---");

            if (session.Page != null)
            {
                text.AppendLine($"URL: {session.Page.Url}");
                try
                {
                    await session.Page.ScreenshotAsync(new PageScreenshotOptions { Path = file + ".png", FullPage = true });
                }
                catch (Exception ex)
                {
                    text.AppendLine($"(screenshot failed: {ex.Message})");
                }
            }

            if (session.Tracing)
            {
                try
                {
                    session.Tracing = false;
                    await session.Context.Tracing.StopAsync(new TracingStopOptions { Path = file + ".zip" });
                }
                catch (Exception ex)
                {
                    text.AppendLine($"(trace failed: {ex.Message})");
                }
            }

            AppendList(text, "Console messages", session.Console);
            AppendList(text, "Failed requests", session.FailedRequests);
            AppendList(text, "Responses with status >= 500", session.ServerErrors);
        }

        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir, name + ".txt"), text.ToString());
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"E2E: cannot write the failure text for {name}: {ex.Message}");
        }
    }

    private async Task CloseSessionsAsync()
    {
        foreach (var session in _sessions)
        {
            if (session.Tracing)
            {
                try
                {
                    session.Tracing = false;
                    await session.Context.Tracing.StopAsync();
                }
                catch (Exception)
                {
                    // Success path: the trace is discarded anyway.
                }
            }

            try
            {
                await session.Context.CloseAsync();
            }
            catch (Exception)
            {
                // The browser may already be gone; nothing to clean up.
            }
        }
        _sessions.Clear();
    }

    private static void AppendList(StringBuilder text, string title, IEnumerable<string> lines)
    {
        text.AppendLine($"{title}:");
        var any = false;
        foreach (var line in lines)
        {
            text.AppendLine("  " + line);
            any = true;
        }
        if (!any)
            text.AppendLine("  (none)");
    }

    private sealed class BrowserSession
    {
        public BrowserSession(IBrowserContext context)
        {
            Context = context;
        }

        public IBrowserContext Context { get; }

        public IPage? Page { get; set; }

        public bool Tracing { get; set; }

        public ConcurrentQueue<string> Console { get; } = new();

        public ConcurrentQueue<string> FailedRequests { get; } = new();

        public ConcurrentQueue<string> ServerErrors { get; } = new();
    }
}
