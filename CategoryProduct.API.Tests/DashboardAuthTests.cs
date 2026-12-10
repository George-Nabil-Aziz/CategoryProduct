using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static CategoryProduct.API.Tests.DashboardTestSupport;

namespace CategoryProduct.API.Tests
{
    /// <summary>US5: Admin only, through the existing JWT role claims (no new authorization logic).</summary>
    public class DashboardAuthTests : IClassFixture<ApiFactory>
    {
        private readonly ApiFactory _factory;
        public DashboardAuthTests(ApiFactory factory) => _factory = factory;

        [Fact]
        public async Task Anonymous_Returns401()
        {
            var r = await GetSummaryResponseAsync(_factory.CreateClient());
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }

        [Fact]
        public async Task PlainUser_Returns403_AlsoWithAValidRange()
        {
            var user = await PlainUserAsync(_factory);

            Assert.Equal(HttpStatusCode.Forbidden, (await GetSummaryResponseAsync(user)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await GetSummaryResponseAsync(user, RangeQuery("2020-01-01", "2020-01-31", 5))).StatusCode);
        }

        [Fact]
        public async Task PlainUser_WithInvalidInput_Gets403_Not400()
        {
            var user = await PlainUserAsync(_factory);
            Assert.Equal(HttpStatusCode.Forbidden, (await GetSummaryResponseAsync(user, "?from=abc")).StatusCode);
        }

        [Fact]
        public async Task Admin_Returns200()
        {
            var admin = await AdminAsync(_factory);
            Assert.Equal(HttpStatusCode.OK, (await GetSummaryResponseAsync(admin)).StatusCode);
        }

        [Fact]
        public async Task DemotedAdmin_KeepsTheExistingTokenBehavior()
        {
            var admin = await AdminAsync(_factory);
            var name = AuthHelper.Unique("dashadm");
            var reg = await admin.PostAsJsonAsync("api/account/register", new { userName = name, password = "longenough1" });
            Assert.Equal(HttpStatusCode.Created, reg.StatusCode);
            var id = (await reg.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"api/users/{id}/role", new { role = "Admin" })).StatusCode);

            var promoted = await AuthHelper.LoggedInAsync(_factory, name, "longenough1");
            Assert.Equal(HttpStatusCode.OK, (await GetSummaryResponseAsync(promoted)).StatusCode);

            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"api/users/{id}/role", new { role = "User" })).StatusCode);

            // Existing behavior: the role is a claim of the access token, valid until the token expires.
            Assert.Equal(HttpStatusCode.OK, (await GetSummaryResponseAsync(promoted)).StatusCode);
            // A token issued after the demotion carries the User role.
            var demoted = await AuthHelper.LoggedInAsync(_factory, name, "longenough1");
            Assert.Equal(HttpStatusCode.Forbidden, (await GetSummaryResponseAsync(demoted)).StatusCode);
        }
    }
}
