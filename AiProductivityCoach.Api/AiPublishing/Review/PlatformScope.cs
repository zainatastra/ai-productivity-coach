using System.Collections;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.AiPublishing.Review
{
    /// <summary>
    /// Which platforms a company contact holds, which platforms a piece belongs to, and who may see what.
    /// A contact can hold several platforms; a piece belongs to the platforms it was handed over for (plus any it was
    /// published to). A contact sees a piece only when their platforms overlap with the piece's. A piece that belongs
    /// to no platform yet (older content, or a profile not sent anywhere) stays visible to every contact.
    /// </summary>
    public static class PlatformScope
    {
        private static List<string> Clean(IEnumerable<string?> values)
        {
            var wanted = new HashSet<string>(
                values.Select(v => v?.Trim().ToLowerInvariant() ?? string.Empty).Where(v => Platforms.IsValid(v)));

            // Always in the same order, whatever order they were added in.
            return Platforms.All.Where(wanted.Contains).ToList();
        }

        private static IEnumerable<string?> ListOf(IDictionary<string, object> data, string key) =>
            data.TryGetValue(key, out var raw) && raw is IEnumerable items && raw is not string
                ? items.Cast<object?>().Select(x => x?.ToString())
                : Enumerable.Empty<string?>();

        /// <summary>The platforms a member holds. Older entries only have a single "platform" field.</summary>
        public static List<string> MemberPlatforms(IDictionary<string, object> member)
        {
            var list = Clean(ListOf(member, "platforms"));

            return list.Count > 0 ? list : Clean(new[] { FirestoreApi.GetString(member, "platform") });
        }

        /// <summary>The platforms after one more is added (nothing changes if it is unknown or already there).</summary>
        public static List<string> Merge(IEnumerable<string> existing, string? add) => Clean(existing.Append(add));

        /// <summary>The platforms a piece belongs to: those it was handed over for, plus those it was published to.</summary>
        public static List<string> PiecePlatforms(IDictionary<string, object> content)
        {
            var published = Platforms.All.Where(platform => VersionApproval.PublishedVersion(content, platform) > 0);

            return Clean(ListOf(content, "reviewPlatforms").Concat(published));
        }

        /// <summary>Visible when the piece belongs to no platform yet, or shares one with the member.</summary>
        public static bool IsVisible(IReadOnlyCollection<string> piecePlatforms, IReadOnlyCollection<string> memberPlatforms) =>
            piecePlatforms.Count == 0 || piecePlatforms.Any(memberPlatforms.Contains);

        public sealed record Handover(bool Ok, string? Code, List<string> Platforms);

        /// <summary>
        /// The platforms a piece is handed over for. When none are named, the platforms the provider was already sent
        /// to are used (possibly none). Naming one the provider was not sent to, or an unknown one, is refused.
        /// </summary>
        public static Handover ChooseHandover(IEnumerable<string?>? requested, Func<string, bool> sentTo)
        {
            var named = (requested ?? Enumerable.Empty<string?>()).Where(r => !string.IsNullOrWhiteSpace(r)).ToList();

            if (named.Count == 0) return new(true, null, Platforms.All.Where(sentTo).ToList());

            if (named.Any(r => !Platforms.IsValid(r!.Trim().ToLowerInvariant()))) return new(false, "invalid_platform", new());

            var chosen = Clean(named);
            if (chosen.Any(p => !sentTo(p))) return new(false, "not_sent_to_platform", new());

            return new(true, null, chosen);
        }

        /// <summary>The members who should get a piece: everybody when it has no platform, otherwise those who share one.</summary>
        public static bool ShouldReceive(IReadOnlyCollection<string> handoverPlatforms, IReadOnlyCollection<string> memberPlatforms) =>
            IsVisible(handoverPlatforms, memberPlatforms);
    }
}
