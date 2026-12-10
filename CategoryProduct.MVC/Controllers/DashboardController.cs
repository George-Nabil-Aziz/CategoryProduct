using System.Globalization;
using CategoryProduct.MVC.Models;
using CategoryProduct.MVC.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CategoryProduct.MVC.Controllers
{
    [Authorize(Roles = "Admin")]
    public class DashboardController : Controller
    {
        // Mirrors of the API's user-facing limits for pre-validation; the API answer stays authoritative.
        public const int MaxRangeDays = 366;
        public const int MaxTop = 20;
        private const string DateFormat = "yyyy-MM-dd";

        private static readonly string[] FieldKeys = { "from", "to", "top" };

        private readonly CategoryProductApiClient _api;

        public DashboardController(CategoryProductApiClient api) => _api = api;

        public async Task<IActionResult> Index(string? from, string? to, int? top)
        {
            from = string.IsNullOrWhiteSpace(from) ? null : from.Trim();
            to = string.IsNullOrWhiteSpace(to) ? null : to.Trim();
            var query = new DashboardQueryModel(from, to, top);

            // A non-integer top is already a model-binding error under the key "top".
            DateOnly? fromDate = ParseDate(from, "from");
            DateOnly? toDate = ParseDate(to, "to");
            if (fromDate.HasValue && toDate.HasValue)
            {
                if (fromDate.Value > toDate.Value)
                    ModelState.AddModelError("from", "The start date must be on or before the end date.");
                else if (toDate.Value.DayNumber - fromDate.Value.DayNumber + 1 > MaxRangeDays)
                    ModelState.AddModelError("to", $"The range can be at most {MaxRangeDays} days.");
            }
            if (top.HasValue && (top.Value < 1 || top.Value > MaxTop))
                ModelState.AddModelError("top", $"Top must be between 1 and {MaxTop}.");

            if (ModelState.ErrorCount > 0) return View(new DashboardPageModel(query, null));

            var result = await _api.GetDashboardSummaryAsync(from, to, top);
            if (result.Unauthorized) return await SessionExpiredAsync();
            if (result.Forbidden) return RedirectToAction("AccessDenied", "Account");
            if (result.TooManyRequests)
                throw new HttpRequestException("Too many requests.", null, System.Net.HttpStatusCode.TooManyRequests);
            if (result.Success && result.Value != null) return View(new DashboardPageModel(query, result.Value));

            if (result.Errors.Count > 0)
            {
                foreach (var (field, messages) in result.Errors)
                {
                    var key = FieldKeys.FirstOrDefault(k => string.Equals(k, field, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
                    foreach (var message in messages) ModelState.AddModelError(key, message);
                }
            }
            else
            {
                ModelState.AddModelError(string.Empty, "Could not load the dashboard.");
            }
            return View(new DashboardPageModel(query, null));
        }

        private DateOnly? ParseDate(string? value, string key)
        {
            if (value == null) return null;
            if (DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return date;
            ModelState.AddModelError(key, "Enter a valid date (yyyy-MM-dd).");
            return null;
        }

        private async Task<IActionResult> SessionExpiredAsync()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login", "Account", new { returnUrl = Request.Path + Request.QueryString });
        }
    }
}
