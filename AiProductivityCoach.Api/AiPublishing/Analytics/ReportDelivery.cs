using Google.Cloud.Firestore;
using Grpc.Core;
using System.Globalization;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Pdf;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.AiPublishing.Analytics
{
    public sealed record RenderedReport(PerformanceReport Report, byte[] Pdf, string Platform, string Language);

    public sealed record SendOutcome(int Sent, int Failed, string? Skipped);

    public sealed record MonthRun(int Providers, int Sent, int Skipped, int Failed);

    /// <summary>
    /// Makes the PDF and the email of the performance report, and runs the monthly send. The monthly send is off until an admin
    /// switches it on (ai_settings/performance), and each company gets one report per month: a log document per
    /// company and month is created first, so a second server or a restart can never send it twice.
    /// </summary>
    public sealed class ReportDelivery
    {
        private readonly FirestoreDb _firestore;
        private readonly PerformanceService _performance;
        private readonly MembershipService _members;
        private readonly InvitationMailer _mailer;
        private readonly IHttpClientFactory _http;
        private readonly ILogger<ReportDelivery> _logger;

        public ReportDelivery(FirestoreDb firestore, PerformanceService performance, MembershipService members, InvitationMailer mailer, IHttpClientFactory http, ILogger<ReportDelivery> logger)
        {
            _firestore = firestore;
            _performance = performance;
            _members = members;
            _mailer = mailer;
            _http = http;
            _logger = logger;
        }

        private DocumentReference SettingsDoc => _firestore.Collection("ai_settings").Document("performance");

        // ───────────── the on/off switch ─────────────

        public async Task<(bool Enabled, DateTime? LastRunAt, string? LastRun)> SettingsAsync()
        {
            var snap = await SettingsDoc.GetSnapshotAsync();
            if (!snap.Exists) return (false, null, null);

            var data = snap.ToDictionary();
            return (data.TryGetValue("enabled", out var e) && e is true, FirestoreApi.GetDate(data, "lastRunAt"), FirestoreApi.GetString(data, "lastRun"));
        }

        public Task SetEnabledAsync(bool enabled) =>
            SettingsDoc.SetAsync(new Dictionary<string, object> { ["enabled"] = enabled, ["updatedAt"] = Timestamp.GetCurrentTimestamp() }, SetOptions.MergeAll);

        // ───────────── one report ─────────────

        public static string LanguageOf(IDictionary<string, object> provider) =>
            string.Equals(FirestoreApi.GetString(provider, "language"), "de", StringComparison.OrdinalIgnoreCase) ? "de" : "en";

        public static string PlatformOf(IDictionary<string, object> provider) =>
            provider.TryGetValue("platforms", out var raw) && raw is IEnumerable<object> list
                ? list.Select(x => x?.ToString()?.Trim().ToLowerInvariant() ?? string.Empty).FirstOrDefault(Platforms.IsValid) ?? Platforms.EyEric
                : Platforms.EyEric;

        public async Task<RenderedReport?> RenderAsync(string providerId, DateTime from, DateTime to, string? language, CancellationToken ct)
        {
            var providerDoc = await _firestore.Collection(AiCollections.Providers).Document(providerId).GetSnapshotAsync(ct);
            if (!providerDoc.Exists) return null;

            var provider = providerDoc.ToDictionary();
            var lang = language ?? LanguageOf(provider);
            var platform = PlatformOf(provider);

            var report = await _performance.BuildAsync(providerId, from, to, lang, true, ct);
            if (report == null) return null;

            var logoUrl = platform == Platforms.Midrange ? InvitationMailer.MidrangeLogoUrl : InvitationMailer.LogoUrl;
            byte[]? logo = null;

            try
            {
                var client = _http.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(20);
                logo = await client.GetByteArrayAsync(logoUrl, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogWarning(ex, "[Performance] Could not fetch the platform logo; the report is made without it.");
            }

            var pdf = PerformanceReportPdf.Generate(report, InvitationMailer.PlatformLabel(platform), logo, BrandColorExtractor.ExtractAccentColor(logo), lang);
            return new RenderedReport(report, pdf, platform, lang);
        }

        // ───────────── sending ─────────────

        /// <summary>Sends one report to every active contact of the company, or only to <paramref name="onlyTo"/> (a test).</summary>
        public async Task<SendOutcome> SendAsync(string providerId, DateTime from, DateTime to, string? onlyTo, CancellationToken ct)
        {
            if (!_mailer.IsConfigured) return new SendOutcome(0, 0, "email_not_configured");

            var recipients = onlyTo != null
                ? new List<string> { onlyTo }
                : (await _members.ListAsync(providerId)).Select(m => m.GetValueOrDefault("email")?.ToString() ?? string.Empty)
                    .Where(e => e.Contains('@')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            if (recipients.Count == 0) return new SendOutcome(0, 0, "no_recipients");

            var rendered = await RenderAsync(providerId, from, to, null, ct);
            if (rendered == null) return new SendOutcome(0, 0, "provider_not_found");

            var r = rendered.Report;
            var en = rendered.Language != "de";
            var culture = en ? CultureInfo.GetCultureInfo("en-GB") : CultureInfo.GetCultureInfo("de-DE");
            string N(long v) => v.ToString("N0", culture);

            var numbers = new List<string>
            {
                r.ViewsTracked ? $"{N(r.Views.Value)}|{(en ? "Views" : "Aufrufe")}" : $"–|{(en ? "Views" : "Aufrufe")}",
                $"{N(r.Downloads.Value)}|Downloads", $"{N(r.Leads.Value)}|Leads", $"{N(r.Bookings.Value)}|{(en ? "Bookings" : "Buchungen")}"
            };

            var period = $"{DateTime.Parse(r.From, CultureInfo.InvariantCulture).ToString("d", culture)} – {DateTime.Parse(r.To, CultureInfo.InvariantCulture).ToString("d", culture)}";
            var notice = new InvitationMailer.PerformanceNotice(r.ProviderName, period, r.Summary, numbers, r.Tips, _mailer.ReviewLink);
            var file = new InvitationMailer.MailAttachment($"performance-report-{r.From}-{r.To}.pdf", rendered.Pdf);

            int sent = 0, failed = 0;
            foreach (var address in recipients)
            {
                var result = await _mailer.SendPerformanceReportAsync(address, notice, rendered.Language, rendered.Platform, file);
                if (result.Sent) sent++; else failed++;
            }

            return new SendOutcome(sent, failed, null);
        }

        // ───────────── the monthly run ─────────────

        public static (DateTime From, DateTime To) PreviousMonth(DateTime utcNow)
        {
            var first = new DateTime(utcNow.Year, utcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-1);
            return (first, first.AddMonths(1).AddDays(-1));
        }

        public static string MonthKey(DateTime from) => from.ToString("yyyyMM");

        /// <summary>Sends last month's report to every company that has not had it yet. Safe to call as often as you like.</summary>
        public async Task<MonthRun> RunMonthAsync(DateTime utcNow, CancellationToken ct)
        {
            var (from, to) = PreviousMonth(utcNow);
            var snapshot = await _firestore.Collection(AiCollections.Providers).GetSnapshotAsync(ct);

            int providers = 0, sent = 0, skipped = 0, failed = 0;

            foreach (var doc in snapshot.Documents)
            {
                ct.ThrowIfCancellationRequested();

                var data = doc.ToDictionary();
                if (FirestoreApi.GetString(data, "status") == ProviderStatus.Archived) continue;
                if (FirestoreApi.GetString(data, "eyEricCompanyId").Length == 0) continue;

                providers++;
                var log = _firestore.Collection("ai_report_log").Document($"{doc.Id}_{MonthKey(from)}");

                try
                {
                    await log.CreateAsync(new Dictionary<string, object> { ["providerId"] = doc.Id, ["month"] = MonthKey(from), ["startedAt"] = Timestamp.GetCurrentTimestamp() }, ct);
                }
                catch (RpcException ex) when (ex.StatusCode == StatusCode.AlreadyExists)
                {
                    skipped++; // already sent (or being sent by another server)
                    continue;
                }

                try
                {
                    var outcome = await SendAsync(doc.Id, from, to, null, ct);

                    if (outcome.Sent > 0)
                    {
                        sent++;
                        await log.UpdateAsync(new Dictionary<string, object> { ["sent"] = outcome.Sent, ["failed"] = outcome.Failed, ["sentAt"] = Timestamp.GetCurrentTimestamp() }, cancellationToken: ct);
                    }
                    else if (outcome.Skipped == "no_recipients")
                    {
                        skipped++; // nobody to send to: keep the log, there is nothing to retry
                        await log.UpdateAsync(new Dictionary<string, object> { ["skipped"] = "no_recipients" }, cancellationToken: ct);
                    }
                    else
                    {
                        failed++;
                        await log.DeleteAsync(cancellationToken: ct); // let the next run try again
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed++;
                    _logger.LogWarning(ex, "[Performance] The monthly report for {ProviderId} failed.", doc.Id);
                    await log.DeleteAsync(cancellationToken: ct);
                }
            }

            await SettingsDoc.SetAsync(new Dictionary<string, object>
            {
                ["lastRunAt"] = Timestamp.GetCurrentTimestamp(),
                ["lastRun"] = $"{MonthKey(from)}: {sent} sent, {skipped} skipped, {failed} failed"
            }, SetOptions.MergeAll, ct);

            return new MonthRun(providers, sent, skipped, failed);
        }
    }

    /// <summary>Checks a few times a day whether the monthly reports are due; does nothing while the admin switch is off.</summary>
    public sealed class MonthlyReportWorker : BackgroundService
    {
        private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

        private readonly ReportDelivery _delivery;
        private readonly ILogger<MonthlyReportWorker> _logger;

        public MonthlyReportWorker(ReportDelivery delivery, ILogger<MonthlyReportWorker> logger)
        {
            _delivery = delivery;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try { await Task.Delay(StartDelay, stoppingToken); } catch (OperationCanceledException) { return; }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var settings = await _delivery.SettingsAsync();
                    if (settings.Enabled)
                    {
                        var run = await _delivery.RunMonthAsync(DateTime.UtcNow, stoppingToken);
                        _logger.LogInformation("[Performance] Monthly reports: {Sent} sent, {Skipped} skipped, {Failed} failed.", run.Sent, run.Skipped, run.Failed);
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[Performance] The monthly check failed; it will try again later.");
                }

                try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { return; }
            }
        }
    }
}
