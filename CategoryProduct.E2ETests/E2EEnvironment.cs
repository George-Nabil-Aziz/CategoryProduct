using System.Globalization;

namespace CategoryProduct.E2ETests;

/// <summary>
/// The only configuration source of the suite: environment variables (no credentials in code or tracked files).
/// See specs/028-browser-e2e-tests/contracts/e2e-environment.md.
/// </summary>
public static class E2EEnvironment
{
    public const string BaseUrlVariable = "E2E_BASE_URL";
    public const string AdminUserNameVariable = "E2E_ADMIN_USERNAME";
    public const string AdminPasswordVariable = "E2E_ADMIN_PASSWORD";
    public const string HeadedVariable = "E2E_HEADED";
    public const string SlowMoVariable = "E2E_SLOWMO_MS";
    public const string ResultsDirVariable = "E2E_RESULTS_DIR";

    public const string SkipReason =
        "Set E2E_BASE_URL (and E2E_ADMIN_USERNAME / E2E_ADMIN_PASSWORD) to run browser tests";

    /// <summary>True when <c>E2E_BASE_URL</c> is set (explicit opt-in; otherwise every test is skipped).</summary>
    public static bool IsConfigured => Trimmed(BaseUrlVariable) != null;

    /// <summary>The MVC base URL, always ending with a single '/'.</summary>
    public static Uri BaseUrl
    {
        get
        {
            var raw = Trimmed(BaseUrlVariable)
                ?? throw new InvalidOperationException($"{BaseUrlVariable} is not set");
            if (!Uri.TryCreate(raw.TrimEnd('/') + "/", UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException(
                    $"{BaseUrlVariable} must be an absolute http(s) URL, for example http://localhost:5256");
            return uri;
        }
    }

    public static string AdminUserName =>
        Trimmed(AdminUserNameVariable)
        ?? throw new InvalidOperationException($"{AdminUserNameVariable} is not set");

    /// <summary>The admin password, used as is (not trimmed). Never logged.</summary>
    public static string AdminPassword
    {
        get
        {
            var value = Environment.GetEnvironmentVariable(AdminPasswordVariable);
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException($"{AdminPasswordVariable} is not set");
            return value;
        }
    }

    public static bool Headed => Trimmed(HeadedVariable) == "1";

    public static float SlowMoMs =>
        float.TryParse(Trimmed(SlowMoVariable), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) && ms > 0
            ? ms
            : 0;

    /// <summary>Absolute directory for failure artifacts (screenshots, traces, text).</summary>
    public static string ResultsDir => Path.GetFullPath(Trimmed(ResultsDirVariable) ?? "test-results");

    /// <summary>Throws with the variable NAME (never the value) when an admin variable is missing.</summary>
    public static void RequireAdminCredentials()
    {
        _ = AdminUserName;
        _ = AdminPassword;
    }

    private static string? Trimmed(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
