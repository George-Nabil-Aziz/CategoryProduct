using System.Globalization;
using CategoryProduct.API.Dtos;
using CategoryProduct.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CategoryProduct.API.Controllers
{
    /// <summary>Read-only admin analytics. All dates are UTC calendar days, inclusive, formatted yyyy-MM-dd.</summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class DashboardController : ControllerBase
    {
        private readonly DashboardService _dashboard;
        private readonly DashboardOptions _options;

        public DashboardController(DashboardService dashboard, IOptions<DashboardOptions> options)
        {
            _dashboard = dashboard;
            _options = options.Value;
        }

        /// <summary>
        /// GET api/dashboard/summary?from=yyyy-MM-dd&amp;to=yyyy-MM-dd&amp;top=n. The parameters are bound as strings and
        /// parsed here so that every invalid value (format, empty, not an integer) yields a stable 400 entry keyed
        /// <c>from</c>, <c>to</c> or <c>top</c>.
        /// </summary>
        [HttpGet("summary")]
        public async Task<ActionResult<DashboardSummaryDto>> Summary(string? from, string? to, string? top,
            CancellationToken cancellationToken)
        {
            var maxRangeDays = _options.EffectiveMaxRangeDays;
            var maxTop = _options.EffectiveMaxTopProducts;

            var fromOk = TryParseDate("from", from, out var fromDate);
            var toOk = TryParseDate("to", to, out var toDate);
            var topOk = TryParseTop(top, maxTop, out var topValue);

            if (fromOk && toOk)
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var end = toDate ?? today;
                var start = fromDate
                    ?? DateOnly.FromDayNumber(Math.Max(0, end.DayNumber - (_options.EffectiveDefaultRangeDays - 1)));

                if (start > end)
                {
                    ModelState.AddModelError("from", "The start date must not be after the end date.");
                }
                else if (end.DayNumber - start.DayNumber + 1 > maxRangeDays)
                {
                    ModelState.AddModelError("to", $"The range must not be longer than {maxRangeDays} days.");
                }
                else if (topOk)
                {
                    return Ok(await _dashboard.GetSummaryAsync(start, end, topValue, cancellationToken));
                }
            }

            return ValidationProblem(ModelState);
        }

        private bool TryParseDate(string name, string? raw, out DateOnly? value)
        {
            value = null;
            if (raw == null && !Request.Query.ContainsKey(name)) return true;
            if (!string.IsNullOrWhiteSpace(raw)
                && DateOnly.TryParseExact(raw.Trim(), DashboardService.DateFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed))
            {
                value = parsed;
                return true;
            }
            ModelState.AddModelError(name, $"The {name} date must be a valid date in the format yyyy-MM-dd.");
            return false;
        }

        private bool TryParseTop(string? raw, int maxTop, out int value)
        {
            value = _options.EffectiveDefaultTopProducts;
            if (raw == null && !Request.Query.ContainsKey("top")) return true;
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                && parsed >= 1 && parsed <= maxTop)
            {
                value = parsed;
                return true;
            }
            ModelState.AddModelError("top", $"top must be a whole number between 1 and {maxTop}.");
            return false;
        }
    }
}
