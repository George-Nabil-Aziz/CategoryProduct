using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CategoryProduct.API.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CategoryProduct.API.Tests
{
    public class UserCreatedAtTests : IClassFixture<ApiFactory>
    {
        private readonly ApiFactory _factory;
        public UserCreatedAtTests(ApiFactory factory) => _factory = factory;

        private Task<DateTime?> CreatedAtOfAsync(string userName) =>
            DashboardTestSupport.DbAsync(_factory, db => db.Users.AsNoTracking()
                .Where(u => u.UserName == userName).Select(u => u.CreatedAtUtc).SingleAsync());

        [Fact]
        public async Task Register_SetsCreatedAtUtc_ToNow()
        {
            var name = AuthHelper.Unique("created");
            var before = DateTime.UtcNow;
            var r = await _factory.CreateClient().PostAsJsonAsync("api/account/register",
                new { userName = name, password = "longenough1" });
            var after = DateTime.UtcNow;
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);

            var created = await CreatedAtOfAsync(name);

            Assert.NotNull(created);
            Assert.InRange(created!.Value, before.AddSeconds(-5), after.AddSeconds(5));
        }

        [Fact]
        public async Task RegisterResponse_HasNoCreatedAtMember()
        {
            var r = await _factory.CreateClient().PostAsJsonAsync("api/account/register",
                new { userName = AuthHelper.Unique("shape"), password = "longenough1" });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);

            var json = await r.Content.ReadFromJsonAsync<JsonElement>();

            Assert.False(json.TryGetProperty("createdAtUtc", out _));
            Assert.False(json.TryGetProperty("CreatedAtUtc", out _));
        }

        [Fact]
        public async Task UsersList_HasNoCreatedAtMember()
        {
            var admin = await DashboardTestSupport.AdminAsync(_factory);
            var page = await admin.GetFromJsonAsync<JsonElement>("api/users?pageSize=50");

            var items = page.GetProperty("items").EnumerateArray().ToList();
            Assert.NotEmpty(items);
            Assert.All(items, i => Assert.False(i.TryGetProperty("createdAtUtc", out _)));
        }

        [Fact]
        public async Task SeededUsers_HaveNoCreationTime()
        {
            Assert.Null(await CreatedAtOfAsync(ApiFactory.UserName));
            Assert.Null(await CreatedAtOfAsync(ApiFactory.PlainUserName));
        }

        [Fact]
        public async Task BootstrapAdmin_SetsCreatedAtUtc()
        {
            var dbName = Guid.NewGuid().ToString();
            var root = new Microsoft.EntityFrameworkCore.Storage.InMemoryDatabaseRoot();
            using var services = new ServiceCollection()
                .AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(dbName, root))
                .BuildServiceProvider();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Bootstrap:AdminUserName"] = "boot.created",
                ["Bootstrap:AdminPassword"] = "Str0ng-Throwaway-Pw"
            }).Build();

            var before = DateTime.UtcNow;
            var outcome = await BootstrapAdmin.EnsureIfConfiguredAsync(services, config, NullLogger.Instance);
            var after = DateTime.UtcNow;

            Assert.Equal(BootstrapAdminOutcome.Created, outcome);
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var created = await db.Users.AsNoTracking().Where(u => u.UserName == "boot.created")
                .Select(u => u.CreatedAtUtc).SingleAsync();
            Assert.NotNull(created);
            Assert.InRange(created!.Value, before.AddSeconds(-5), after.AddSeconds(5));
        }
    }
}
