using System.Security.Cryptography;

namespace CategoryProduct.E2ETests;

/// <summary>Unique, throwaway test data. Nothing here is a real credential.</summary>
public static class E2EData
{
    /// <summary>
    /// <c>e2e-&lt;prefix&gt;-&lt;8 hex&gt;</c>: unique per call, valid as a user name (<c>^[A-Za-z0-9._-]+$</c>, 3-50),
    /// category name (2-100) and product name (2-100) for short prefixes.
    /// </summary>
    public static string Name(string prefix) =>
        $"e2e-{prefix}-{RandomNumberGenerator.GetHexString(8, lowercase: true)}";

    /// <summary>A random password for a generated user (never logged).</summary>
    public static string Password() =>
        $"E2e-{RandomNumberGenerator.GetHexString(24, lowercase: true)}-Aa1";
}
