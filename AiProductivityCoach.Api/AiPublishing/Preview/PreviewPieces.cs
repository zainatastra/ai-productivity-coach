using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.AiPublishing.Preview
{
    public sealed record PreviewPiece(string Id, IDictionary<string, object> Data, string Marker, List<string> Platforms);

    public sealed record PreviewCount(int Total, int NotApproved);

    /// <summary>
    /// Which pieces a platform's contact sees on their preview page. The same rules as the review area: only what was
    /// handed over or approved, and only what belongs to their platform; a piece without a platform is never shown.
    /// </summary>
    public static class PreviewPieces
    {
        public static List<PreviewPiece> Select(IEnumerable<(string Id, IDictionary<string, object> Data)> pieces, string platform)
        {
            var mine = new[] { platform };

            return pieces
                .Where(piece => CompanyVisibility.Statuses.Contains(FirestoreApi.GetString(piece.Data, "status")))
                .Select(piece => new PreviewPiece(piece.Id, piece.Data, ContentMarkers.Of(piece.Data), PlatformScope.PiecePlatforms(piece.Data)))
                .Where(piece => PlatformScope.IsVisible(piece.Platforms, mine))
                .ToList();
        }

        /// <summary>Per type: how many pieces there are, and how many of them are not (fully) approved yet.</summary>
        public static Dictionary<string, PreviewCount> Count(IEnumerable<PreviewPiece> pieces) =>
            pieces
                .GroupBy(piece => FirestoreApi.GetString(piece.Data, "type"))
                .Where(group => group.Key.Length > 0)
                .ToDictionary(
                    group => group.Key,
                    group => new PreviewCount(group.Count(), group.Count(piece => ContentMarkers.IsPreview(piece.Marker))));
    }
}
