namespace CategoryProduct.API.Services
{
    /// <summary>
    /// Settings of the admin dashboard (section <c>Dashboard</c>). Numbers only, all optional.
    /// Invalid values never throw: the <c>Effective*</c> accessors fall back to the defaults
    /// (pattern of <see cref="InventoryOptions.Effective"/>). Callers read only the effective values.
    /// </summary>
    public class DashboardOptions
    {
        public const string SectionName = "Dashboard";

        public const int DefaultDefaultRangeDays = 30;
        public const int DefaultMaxRangeDays = 366;
        public const int DefaultDefaultTopProducts = 5;
        public const int DefaultMaxTopProducts = 20;
        public const int DefaultCacheSeconds = 60;

        /// <summary>Hard ceiling of <see cref="MaxRangeDays"/> (bounds the daily series).</summary>
        public const int MaxRangeDaysCeiling = 3660;

        /// <summary>Hard ceiling of <see cref="MaxTopProducts"/>.</summary>
        public const int MaxTopProductsCeiling = 100;

        public int DefaultRangeDays { get; set; } = DefaultDefaultRangeDays;
        public int MaxRangeDays { get; set; } = DefaultMaxRangeDays;
        public int DefaultTopProducts { get; set; } = DefaultDefaultTopProducts;
        public int MaxTopProducts { get; set; } = DefaultMaxTopProducts;
        public int CacheSeconds { get; set; } = DefaultCacheSeconds;

        /// <summary><c>&lt; 1</c> -> 366; above the hard ceiling -> 3660.</summary>
        public int EffectiveMaxRangeDays =>
            MaxRangeDays < 1 ? DefaultMaxRangeDays : Math.Min(MaxRangeDays, MaxRangeDaysCeiling);

        /// <summary><c>&lt; 1</c> or above the effective maximum -> 30 (never more than the effective maximum).</summary>
        public int EffectiveDefaultRangeDays =>
            DefaultRangeDays < 1 || DefaultRangeDays > EffectiveMaxRangeDays
                ? Math.Min(DefaultDefaultRangeDays, EffectiveMaxRangeDays)
                : DefaultRangeDays;

        /// <summary><c>&lt; 1</c> -> 20; above the hard ceiling -> 100.</summary>
        public int EffectiveMaxTopProducts =>
            MaxTopProducts < 1 ? DefaultMaxTopProducts : Math.Min(MaxTopProducts, MaxTopProductsCeiling);

        /// <summary><c>&lt; 1</c> or above the effective maximum -> 5 (never more than the effective maximum).</summary>
        public int EffectiveDefaultTopProducts =>
            DefaultTopProducts < 1 || DefaultTopProducts > EffectiveMaxTopProducts
                ? Math.Min(DefaultDefaultTopProducts, EffectiveMaxTopProducts)
                : DefaultTopProducts;

        /// <summary>0 disables the cache; negative -> 60.</summary>
        public int EffectiveCacheSeconds => CacheSeconds < 0 ? DefaultCacheSeconds : CacheSeconds;
    }
}
