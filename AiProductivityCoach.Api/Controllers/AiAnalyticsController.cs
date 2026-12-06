using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Google.Cloud.Firestore;
using AiProductivityCoach.Api.AiPublishing.Analytics;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.Controllers
{
    internal static class Periods
    {
        public static readonly int[] AllowedDays = { 7, 30, 90 };

        /// <summary>"last-month" is the previous calendar month; otherwise the last 7, 30 or 90 days up to today (UTC).</summary>
        public static (DateTime From, DateTime To) Resolve(string? period, int? days, DateTime utcNow)
        {
            if (string.Equals(period, "last-month", StringComparison.OrdinalIgnoreCase)) return ReportDelivery.PreviousMonth(utcNow);

            var length = days is { } d && AllowedDays.Contains(d) ? d : 30;
            var to = utcNow.Date;
            return (to.AddDays(-(length - 1)), to);
        }

        public static string Language(string? lang) => string.Equals(lang, "de", StringComparison.OrdinalIgnoreCase) ? "de" : "en";
    }

    /// <summary>A company's own performance numbers: only the companies the signed-in person is a member of.</summary>
    [ApiController]
    [Route("api/ai/company/analytics")]
    [Authorize(Policy = "PublisherOnly")]
    public class AiCompanyAnalyticsController : AiControllerBase
    {
        private readonly MembershipService _members;
        private readonly PerformanceService _performance;
        private readonly ReportDelivery _delivery;

        public AiCompanyAnalyticsController(MembershipService members, PerformanceService performance, ReportDelivery delivery)
        {
            _members = members;
            _performance = performance;
            _delivery = delivery;
        }

        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] string? providerId, [FromQuery] string? period, [FromQuery] int? days, [FromQuery] string? lang, CancellationToken ct)
        {
            var actor = Actor;
            if (actor == null || actor.Role != AiRoles.CompanyPublisher) return Unauthorized();
            if (string.IsNullOrWhiteSpace(providerId) || !await _members.IsMemberAsync(providerId, actor.UserId)) return Error(403, "forbidden", "This is not your company.");

            var (from, to) = Periods.Resolve(period, days, DateTime.UtcNow);
            var report = await _performance.BuildAsync(providerId, from, to, Periods.Language(lang), true, ct);
            return report == null ? Error(404, "not_found", "Company not found.") : Ok(report);
        }

        [HttpGet("pdf")]
        public async Task<IActionResult> Pdf([FromQuery] string? providerId, [FromQuery] string? period, [FromQuery] int? days, [FromQuery] string? lang, CancellationToken ct)
        {
            var actor = Actor;
            if (actor == null || actor.Role != AiRoles.CompanyPublisher) return Unauthorized();
            if (string.IsNullOrWhiteSpace(providerId) || !await _members.IsMemberAsync(providerId, actor.UserId)) return Error(403, "forbidden", "This is not your company.");

            var (from, to) = Periods.Resolve(period, days, DateTime.UtcNow);
            var rendered = await _delivery.RenderAsync(providerId, from, to, Periods.Language(lang), ct);
            return rendered == null ? Error(404, "not_found", "Company not found.") : File(rendered.Pdf, "application/pdf", $"performance-report-{rendered.Report.From}-{rendered.Report.To}.pdf");
        }
    }

    /// <summary>The admin side: any company's numbers, the monthly switch, and sending a report now.</summary>
    [ApiController]
    [Route("api/ai/analytics")]
    [Authorize(Policy = "AdminOnly")]
    public class AiAdminAnalyticsController : AiControllerBase
    {
        private readonly FirestoreDb _firestore;
        private readonly PerformanceService _performance;
        private readonly ReportDelivery _delivery;
        private readonly AiAuditService _audit;

        public AiAdminAnalyticsController(FirestoreDb firestore, PerformanceService performance, ReportDelivery delivery, AiAuditService audit)
        {
            _firestore = firestore;
            _performance = performance;
            _delivery = delivery;
            _audit = audit;
        }

        public class SwitchDto { public bool Enabled { get; set; } }

        public class SendDto
        {
            public bool Test { get; set; }
            public string? Period { get; set; }
        }

        [HttpGet("settings")]
        public async Task<IActionResult> Settings()
        {
            var s = await _delivery.SettingsAsync();
            return Ok(new { enabled = s.Enabled, lastRunAt = s.LastRunAt, lastRun = s.LastRun });
        }

        [HttpPut("settings")]
        public async Task<IActionResult> SetSettings([FromBody] SwitchDto? body)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var enabled = body?.Enabled == true;
            await _delivery.SetEnabledAsync(enabled);
            await _audit.LogAsync(actor, "analytics.monthly_" + (enabled ? "on" : "off"));
            return Ok(new { enabled });
        }

        /// <summary>The companies that can have a report (those that were sent to the platform), by name.</summary>
        [HttpGet("providers")]
        public async Task<IActionResult> Providers()
        {
            var snapshot = await _firestore.Collection(AiCollections.Providers).GetSnapshotAsync();

            var rows = snapshot.Documents
                .Select(d => (Id: d.Id, Data: d.ToDictionary()))
                .Where(x => FirestoreApi.GetString(x.Data, "status") != ProviderStatus.Archived)
                .Select(x => new
                {
                    id = x.Id,
                    name = FirestoreApi.GetString(x.Data, "name"),
                    live = FirestoreApi.GetString(x.Data, "eyEricCompanyId").Length > 0,
                    platform = ReportDelivery.PlatformOf(x.Data)
                })
                .OrderBy(x => x.name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Ok(rows);
        }

        [HttpGet("providers/{providerId}")]
        public async Task<IActionResult> Get(string providerId, [FromQuery] string? period, [FromQuery] int? days, [FromQuery] string? lang, CancellationToken ct)
        {
            var (from, to) = Periods.Resolve(period, days, DateTime.UtcNow);
            var report = await _performance.BuildAsync(providerId, from, to, Periods.Language(lang), true, ct);
            return report == null ? Error(404, "not_found", "Company not found.") : Ok(report);
        }

        [HttpGet("providers/{providerId}/pdf")]
        public async Task<IActionResult> Pdf(string providerId, [FromQuery] string? period, [FromQuery] int? days, [FromQuery] string? lang, CancellationToken ct)
        {
            var (from, to) = Periods.Resolve(period, days, DateTime.UtcNow);
            var rendered = await _delivery.RenderAsync(providerId, from, to, Periods.Language(lang), ct);
            return rendered == null ? Error(404, "not_found", "Company not found.") : File(rendered.Pdf, "application/pdf", $"performance-report-{rendered.Report.From}-{rendered.Report.To}.pdf");
        }

        /// <summary>Sends last month's report to the company's contacts, or (test) only to the signed-in admin.</summary>
        [HttpPost("providers/{providerId}/send")]
        public async Task<IActionResult> Send(string providerId, [FromBody] SendDto? body, CancellationToken ct)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var test = body?.Test == true;
            if (test && string.IsNullOrWhiteSpace(actor.Email)) return Error(400, "no_email", "Your account has no email address.");

            var (from, to) = ReportDelivery.PreviousMonth(DateTime.UtcNow);
            var outcome = await _delivery.SendAsync(providerId, from, to, test ? actor.Email : null, ct);

            if (outcome.Skipped != null) return Error(409, outcome.Skipped, outcome.Skipped == "no_recipients" ? "This company has no active contact yet." : "The report could not be sent.");

            await _audit.LogAsync(actor, "analytics.report_sent", providerId, null, null, new Dictionary<string, object> { ["test"] = test, ["sent"] = outcome.Sent });
            return Ok(new { sent = outcome.Sent, failed = outcome.Failed, test });
        }

        /// <summary>Runs the monthly send now (the same job the schedule runs). Each company still gets a month only once.</summary>
        [HttpPost("run-now")]
        public async Task<IActionResult> RunNow(CancellationToken ct)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var run = await _delivery.RunMonthAsync(DateTime.UtcNow, ct);
            await _audit.LogAsync(actor, "analytics.run_now", null, null, null, new Dictionary<string, object> { ["sent"] = run.Sent });
            return Ok(run);
        }
    }
}
