using Google.Cloud.Firestore;
using AiProductivityCoach.Api.AiPublishing.Ai;
using AiProductivityCoach.Api.AiPublishing.Booking;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.AiPublishing.Analytics
{
    /// <summary>
    /// Gathers the real numbers for one company (views, leads, bookings) and hands them to the analyzer.
    /// EY ERIC: everything is counted here. MIDRANGE: leads and bookings are ours, but its public pages live in
    /// WordPress, so their views are not counted (the report says so).
    /// </summary>
    public sealed class PerformanceService
    {
        private const int MaxPieces = 100;

        private readonly FirestoreDb _firestore;
        private readonly StatsStore _stats;
        private readonly BookingStore _bookings;
        private readonly OpenAiClient _openAi;
        private readonly ILogger<PerformanceService> _logger;

        public PerformanceService(FirestoreDb firestore, StatsStore stats, BookingStore bookings, OpenAiClient openAi, ILogger<PerformanceService> logger)
        {
            _firestore = firestore;
            _stats = stats;
            _bookings = bookings;
            _openAi = openAi;
            _logger = logger;
        }

        /// <summary>The report for a period (inclusive days, UTC). Null when the provider does not exist.</summary>
        public async Task<PerformanceReport?> BuildAsync(string providerId, DateTime from, DateTime to, string language, bool withAiSummary, CancellationToken ct)
        {
            var providerDoc = await _firestore.Collection(AiCollections.Providers).Document(providerId).GetSnapshotAsync(ct);
            if (!providerDoc.Exists) return null;

            var provider = providerDoc.ToDictionary();
            var name = FirestoreApi.GetString(provider, "name");
            var companyId = FirestoreApi.GetString(provider, "eyEricCompanyId");
            var platforms = PlatformsOf(provider);
            var viewsTracked = platforms.Contains(Platforms.EyEric) || platforms.Count == 0;

            from = from.Date;
            to = to.Date;
            var length = (to - from).Days + 1;
            var prevFrom = from.AddDays(-length);

            var pieces = new List<PieceInfo>();
            var leads = new List<LeadEvent>();
            var days = new List<DayStats>();
            var published = false;

            if (companyId.Length > 0)
            {
                var companyRef = _firestore.Collection("companies").Document(companyId);
                var companyDoc = await companyRef.GetSnapshotAsync(ct);

                if (companyDoc.Exists)
                {
                    var data = companyDoc.ToDictionary();
                    published = FirestoreApi.GetString(data, "status") == "published" && data.ContainsKey("approvedSnapshot");

                    if (published && data["approvedSnapshot"] is IDictionary<string, object> snapshot)
                    {
                        pieces.AddRange(PiecesOf(snapshot, "posts", "article"));
                        pieces.AddRange(PiecesOf(snapshot, "whitepapers", "whitepaper"));
                        pieces.AddRange(PiecesOf(snapshot, "webinars", "webinar"));
                        if (pieces.Count > MaxPieces) pieces = pieces.Take(MaxPieces).ToList();
                    }

                    var since = Timestamp.FromDateTime(DateTime.SpecifyKind(prevFrom, DateTimeKind.Utc));

                    foreach (var piece in pieces.Where(p => p.Type != "article"))
                    {
                        var collection = piece.Type == "whitepaper" ? "whitepapers" : "webinars";
                        var responses = await companyRef.Collection(collection).Document(piece.Id).Collection("responses")
                            .WhereGreaterThanOrEqualTo("submittedAt", since).GetSnapshotAsync(ct);

                        foreach (var response in responses.Documents)
                            if (FirestoreApi.GetDate(response.ToDictionary(), "submittedAt") is { } at)
                                leads.Add(new LeadEvent(piece.Id, piece.Type, at.ToUniversalTime()));
                    }

                    if (viewsTracked)
                        days = await _stats.LoadAsync(companyId, StatsStore.DayKey(prevFrom), StatsStore.DayKey(to));
                }
            }

            var bookings = (await _bookings.ListForProviderAsync(providerId)).Select(b => new BookingEvent(b.At, b.PriceCents)).ToList();

            var report = PerformanceAnalyzer.Build(providerId, name, from, to, pieces, days, leads, bookings, viewsTracked, published, language);

            if (withAiSummary && published) report = report with { Summary = await SummaryAsync(report, language, ct) };
            return report;
        }

        private async Task<string> SummaryAsync(PerformanceReport report, string language, CancellationToken ct)
        {
            if (!_openAi.IsConfigured) return report.Summary;

            try
            {
                var de = language == "de";
                var system = (de ? "Sie schreiben für ein B2B-Portal eine kurze Zusammenfassung für den Kunden. Antworten Sie auf Deutsch." : "You write a short summary for a customer of a B2B portal. Answer in English.") +
                    " Use 3 or 4 short sentences, plain words, a friendly and professional tone. Use ONLY the numbers given: never invent or round up a number, never promise results. No lists, no headings.";

                var user = System.Text.Json.JsonSerializer.Serialize(new
                {
                    company = report.ProviderName, period = $"{report.From} to {report.To}",
                    viewsTracked = report.ViewsTracked,
                    views = report.Views, profileViews = report.ProfileViews, whitepaperDownloads = report.Downloads, leads = report.Leads, bookings = report.Bookings,
                    byType = report.ByType, topPieces = report.TopPieces.Take(3), tips = report.Tips
                });

                var result = await _openAi.ChatAsync(_openAi.AnalysisModel, system, user, 400, false, ct);
                var text = result.Content.Trim();
                return text.Length is >= 20 and <= 1200 ? text : report.Summary;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[Performance] The AI summary failed; the plain summary is used.");
                return report.Summary;
            }
        }

        private static List<string> PlatformsOf(IDictionary<string, object> provider) =>
            provider.TryGetValue("platforms", out var raw) && raw is IEnumerable<object> list
                ? list.Select(x => x?.ToString()?.Trim().ToLowerInvariant() ?? string.Empty).Where(Platforms.IsValid).Distinct().ToList()
                : new List<string>();

        private static IEnumerable<PieceInfo> PiecesOf(IDictionary<string, object> snapshot, string key, string type)
        {
            if (!snapshot.TryGetValue(key, out var raw) || raw is not IEnumerable<object> list) yield break;

            foreach (var item in list)
            {
                if (item is not IDictionary<string, object> map) continue;
                var id = FirestoreApi.GetString(map, "id");
                if (!StatsStore.IsSafeId(id)) continue;
                yield return new PieceInfo(id, type, FirestoreApi.GetString(map, "title"));
            }
        }
    }
}
