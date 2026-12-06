using System.Text.RegularExpressions;
using Google.Cloud.Firestore;

namespace AiProductivityCoach.Api.AiPublishing.Analytics
{
    /// <summary>What a visitor looked at. The same words the public pages send.</summary>
    public static class TrackKinds
    {
        public const string Profile = "profile";
        public const string Post = "post";
        public const string Whitepaper = "whitepaper";
        public const string Webinar = "webinar";

        public static bool IsPiece(string? kind) => kind is Post or Whitepaper or Webinar;
        public static bool IsValid(string? kind) => kind == Profile || IsPiece(kind);

        /// <summary>The name a kind gets in reports ("post" is an article there).</summary>
        public static string ReportType(string kind) => kind == Post ? "article" : kind;
    }

    /// <summary>The views of one day: the profile page, and each piece by "kind_id".</summary>
    public sealed record DayStats(string Day, long ProfileViews, IReadOnlyDictionary<string, long> PieceViews);

    /// <summary>
    /// Daily view counters, one small document per company and day (ai_stats/{companyId}/days/{yyyyMMdd}).
    /// A view is an atomic increment, so many visitors at once never lose a count, and a month of data
    /// is at most ~31 documents to read - never one document per visit.
    /// </summary>
    public sealed class StatsStore
    {
        private static readonly Regex SafeId = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);

        private readonly FirestoreDb _firestore;

        public StatsStore(FirestoreDb firestore)
        {
            _firestore = firestore;
        }

        public static string DayKey(DateTime utc) => utc.ToString("yyyyMMdd");

        public static bool IsSafeId(string? id) => id != null && SafeId.IsMatch(id);

        public static string PieceKey(string kind, string id) => $"{kind}_{id}";

        private DocumentReference DayRef(string companyId, string day) =>
            _firestore.Collection("ai_stats").Document(companyId).Collection("days").Document(day);

        /// <summary>Counts one view. Callers have already checked the kind and the id.</summary>
        public Task RecordAsync(string companyId, string kind, string? pieceId, DateTime utcNow)
        {
            var fields = new Dictionary<string, object> { ["day"] = DayKey(utcNow) };

            if (kind == TrackKinds.Profile)
                fields["profile"] = FieldValue.Increment(1);
            else
                fields["pieces"] = new Dictionary<string, object> { [PieceKey(kind, pieceId!)] = FieldValue.Increment(1) };

            return DayRef(companyId, DayKey(utcNow)).SetAsync(fields, SetOptions.MergeAll);
        }

        /// <summary>All days from <paramref name="fromDay"/> to <paramref name="toDay"/> (both "yyyyMMdd", inclusive) that have any views.</summary>
        public async Task<List<DayStats>> LoadAsync(string companyId, string fromDay, string toDay)
        {
            var snapshot = await _firestore.Collection("ai_stats").Document(companyId).Collection("days")
                .WhereGreaterThanOrEqualTo("day", fromDay)
                .WhereLessThanOrEqualTo("day", toDay)
                .GetSnapshotAsync();

            return snapshot.Documents.Select(doc =>
            {
                var data = doc.ToDictionary();
                var pieces = new Dictionary<string, long>();

                if (data.TryGetValue("pieces", out var raw) && raw is IDictionary<string, object> map)
                    foreach (var pair in map)
                        if (pair.Value != null && long.TryParse(pair.Value.ToString(), out var n)) pieces[pair.Key] = n;

                var profile = data.TryGetValue("profile", out var p) && p != null && long.TryParse(p.ToString(), out var pn) ? pn : 0;
                return new DayStats(doc.Id, profile, pieces);
            }).ToList();
        }
    }
}
