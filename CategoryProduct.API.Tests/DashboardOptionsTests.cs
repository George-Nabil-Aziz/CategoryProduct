using CategoryProduct.API.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CategoryProduct.API.Tests
{
    public class DashboardOptionsTests
    {
        private static DashboardOptions Bind(Dictionary<string, string?> values)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            var options = new DashboardOptions();
            config.GetSection(DashboardOptions.SectionName).Bind(options);
            return options;
        }

        [Fact]
        public void MissingSection_UsesDefaults()
        {
            var o = Bind(new Dictionary<string, string?>());

            Assert.Equal(30, o.EffectiveDefaultRangeDays);
            Assert.Equal(366, o.EffectiveMaxRangeDays);
            Assert.Equal(5, o.EffectiveDefaultTopProducts);
            Assert.Equal(20, o.EffectiveMaxTopProducts);
            Assert.Equal(60, o.EffectiveCacheSeconds);
        }

        [Fact]
        public void ConfiguredValues_AreBound()
        {
            var o = Bind(new Dictionary<string, string?>
            {
                ["Dashboard:DefaultRangeDays"] = "7",
                ["Dashboard:MaxRangeDays"] = "400",
                ["Dashboard:DefaultTopProducts"] = "10",
                ["Dashboard:MaxTopProducts"] = "50",
                ["Dashboard:CacheSeconds"] = "15"
            });

            Assert.Equal(7, o.EffectiveDefaultRangeDays);
            Assert.Equal(400, o.EffectiveMaxRangeDays);
            Assert.Equal(10, o.EffectiveDefaultTopProducts);
            Assert.Equal(50, o.EffectiveMaxTopProducts);
            Assert.Equal(15, o.EffectiveCacheSeconds);
        }

        [Theory]
        [InlineData(0, 30)]
        [InlineData(-5, 30)]
        [InlineData(367, 30)]
        [InlineData(1, 1)]
        [InlineData(366, 366)]
        public void DefaultRangeDays_InvalidFallsBack(int configured, int expected) =>
            Assert.Equal(expected, new DashboardOptions { DefaultRangeDays = configured }.EffectiveDefaultRangeDays);

        [Theory]
        [InlineData(0, 366)]
        [InlineData(-1, 366)]
        [InlineData(400, 400)]
        [InlineData(3660, 3660)]
        [InlineData(5000, 3660)]
        public void MaxRangeDays_InvalidFallsBack_AndHasHardCeiling(int configured, int expected) =>
            Assert.Equal(expected, new DashboardOptions { MaxRangeDays = configured }.EffectiveMaxRangeDays);

        [Theory]
        [InlineData(0, 5)]
        [InlineData(-1, 5)]
        [InlineData(21, 5)]
        [InlineData(20, 20)]
        [InlineData(3, 3)]
        public void DefaultTopProducts_InvalidFallsBack(int configured, int expected) =>
            Assert.Equal(expected, new DashboardOptions { DefaultTopProducts = configured }.EffectiveDefaultTopProducts);

        [Theory]
        [InlineData(0, 20)]
        [InlineData(-3, 20)]
        [InlineData(50, 50)]
        [InlineData(100, 100)]
        [InlineData(500, 100)]
        public void MaxTopProducts_InvalidFallsBack_AndHasHardCeiling(int configured, int expected) =>
            Assert.Equal(expected, new DashboardOptions { MaxTopProducts = configured }.EffectiveMaxTopProducts);

        [Theory]
        [InlineData(-1, 60)]
        [InlineData(-100, 60)]
        [InlineData(0, 0)]
        [InlineData(15, 15)]
        public void CacheSeconds_NegativeFallsBack_ZeroDisables(int configured, int expected) =>
            Assert.Equal(expected, new DashboardOptions { CacheSeconds = configured }.EffectiveCacheSeconds);

        [Fact]
        public void DefaultsAboveASmallerMaximum_AreCappedToTheMaximum()
        {
            var o = new DashboardOptions { MaxRangeDays = 10, MaxTopProducts = 3 };

            Assert.Equal(10, o.EffectiveDefaultRangeDays);
            Assert.Equal(3, o.EffectiveDefaultTopProducts);
        }

        [Fact]
        public void DefaultWithinALargerMaximum_IsKept()
        {
            var o = new DashboardOptions { MaxRangeDays = 500, DefaultRangeDays = 400, MaxTopProducts = 50, DefaultTopProducts = 30 };

            Assert.Equal(400, o.EffectiveDefaultRangeDays);
            Assert.Equal(30, o.EffectiveDefaultTopProducts);
        }

        [Fact]
        public void Host_RegistersTheOptions_AndTheTestFactoryDisablesTheCache()
        {
            using var f = new ApiFactory();
            var o = f.Services.GetRequiredService<IOptions<DashboardOptions>>().Value;

            Assert.Equal(0, o.EffectiveCacheSeconds);
            Assert.Equal(366, o.EffectiveMaxRangeDays);
            Assert.Equal(30, o.EffectiveDefaultRangeDays);
        }
    }
}
