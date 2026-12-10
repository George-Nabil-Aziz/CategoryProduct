namespace CategoryProduct.E2ETests;

/// <summary>
/// A browser test. Skipped (statically, xunit v2 has no runtime skip) unless <c>E2E_BASE_URL</c> is set,
/// so an offline <c>dotnet test CategoryProduct.E2ETests</c> launches no browser and makes no network call.
/// </summary>
public sealed class E2EFactAttribute : FactAttribute
{
    public E2EFactAttribute()
    {
        if (!E2EEnvironment.IsConfigured)
            Skip = E2EEnvironment.SkipReason;
    }
}
