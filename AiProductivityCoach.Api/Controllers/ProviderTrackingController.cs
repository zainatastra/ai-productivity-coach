using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AiProductivityCoach.Api.AiPublishing.Analytics;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Security;
using AiProductivityCoach.Api.AiPublishing.Services;
using Google.Cloud.Firestore;

namespace AiProductivityCoach.Api.Controllers
{
    /// <summary>
    /// Counts a visit to a public profile or piece. The public pages call it once per visitor and page. It only
    /// accepts a published company's own pieces, is throttled per address, and answers 204 whatever happens, so a
    /// broken counter can never disturb a page.
    /// </summary>
    [ApiController]
    [Route("api/providers/{slug}/track")]
    [AllowAnonymous]
    public class ProviderTrackingController : ControllerBase
    {
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);
        private static readonly ConcurrentDictionary<string, Known> Cache = new();

        private sealed record Known(string? CompanyId, HashSet<string> Pieces, DateTime At);

        private readonly FirestoreDb _firestore;
        private readonly StatsStore _stats;
        private readonly ILogger<ProviderTrackingController> _logger;

        public ProviderTrackingController(FirestoreDb firestore, StatsStore stats, ILogger<ProviderTrackingController> logger)
        {
            _firestore = firestore;
            _stats = stats;
            _logger = logger;
        }

        public class TrackDto
        {
            public string? Kind { get; set; }
            public string? PieceId { get; set; }
        }

        [HttpPost]
        public async Task<IActionResult> Track(string slug, [FromBody] TrackDto? body)
        {
            var normalized = slug?.Trim().ToLowerInvariant() ?? string.Empty;
            var kind = body?.Kind?.Trim().ToLowerInvariant();
            var pieceId = body?.PieceId?.Trim();

            if (normalized.Length is 0 or > 120 || !TrackKinds.IsValid(kind)) return NoContent();
            if (TrackKinds.IsPiece(kind) && !StatsStore.IsSafeId(pieceId)) return NoContent();
            var ip = ClientIp.Of(HttpContext);
            if (!AttemptLimiter.Allow($"track-ip:{ip}", 240, TimeSpan.FromHours(1))) return NoContent();

            // The same visitor opening the same page again and again counts a few times at most per half hour,
            // so the numbers cannot be pumped up with a loop.
            if (!AttemptLimiter.Allow($"track-page:{ip}:{normalized}:{kind}:{pieceId}", 3, TimeSpan.FromMinutes(30))) return NoContent();

            try
            {
                var known = await FindAsync(normalized);
                if (known.CompanyId == null) return NoContent();

                if (kind != TrackKinds.Profile && !known.Pieces.Contains(StatsStore.PieceKey(kind!, pieceId!))) return NoContent();

                await _stats.RecordAsync(known.CompanyId, kind!, pieceId, DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[Track] Could not count a visit.");
            }

            return NoContent();
        }

        private async Task<Known> FindAsync(string slug)
        {
            if (Cache.TryGetValue(slug, out var cached) && DateTime.UtcNow - cached.At < CacheLifetime) return cached;

            if (Cache.Count > 2000) Cache.Clear();

            var snapshot = await _firestore.Collection("companies")
                .WhereEqualTo("status", "published").WhereEqualTo("approvedSlug", slug).GetSnapshotAsync();

            if (snapshot.Count == 0)
                snapshot = await _firestore.Collection("companies").WhereEqualTo("status", "published").GetSnapshotAsync();

            foreach (var doc in snapshot.Documents)
            {
                var data = doc.ToDictionary();
                if (!data.TryGetValue("approvedSnapshot", out var raw) || raw is not IDictionary<string, object> approved) continue;
                if (!approved.TryGetValue("company", out var rawCompany) || rawCompany is not IDictionary<string, object> company) continue;
                if (!string.Equals(FirestoreApi.GetString(company, "slug"), slug, StringComparison.OrdinalIgnoreCase)) continue;

                var pieces = new HashSet<string>();
                Add(pieces, approved, "posts", TrackKinds.Post);
                Add(pieces, approved, "whitepapers", TrackKinds.Whitepaper);
                Add(pieces, approved, "webinars", TrackKinds.Webinar);

                return Cache[slug] = new Known(doc.Id, pieces, DateTime.UtcNow);
            }

            return Cache[slug] = new Known(null, new HashSet<string>(), DateTime.UtcNow);
        }

        private static void Add(HashSet<string> into, IDictionary<string, object> approved, string key, string kind)
        {
            if (!approved.TryGetValue(key, out var raw) || raw is not IEnumerable<object> list) return;

            foreach (var item in list)
                if (item is IDictionary<string, object> map && FirestoreApi.GetString(map, "id") is { Length: > 0 } id && StatsStore.IsSafeId(id))
                    into.Add(StatsStore.PieceKey(kind, id));
        }
    }
}
