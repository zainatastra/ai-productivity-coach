using AiProductivityCoach.Api.AiPublishing.Content;
using AiProductivityCoach.Api.AiPublishing.Profile;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.AiPublishing.Preview
{
    /// <summary>
    /// The JSON the MIDRANGE preview page receives. Only fields meant for display are ever copied over, one by one, so
    /// internal data (quality reports, AI notes, who created what, model names, sources) can never slip into the answer.
    /// </summary>
    public static class PreviewPayload
    {
        public static Dictionary<string, object?> Company(IDictionary<string, object> provider)
        {
            var profile = ProfileFieldsMapper.Effective(provider);

            return new Dictionary<string, object?>
            {
                ["name"] = FirestoreApi.GetString(provider, "name"),
                ["website"] = FirestoreApi.GetString(provider, "website"),
                ["logoUrl"] = FirestoreApi.GetString(provider, "logoUrl"),
                ["headerImageUrl"] = FirestoreApi.GetString(provider, "headerImageUrl"),
                ["shortDescription"] = profile.ShortDescription,
                ["headline"] = profile.Headline,
                ["overview"] = profile.Overview,
                ["headquarters"] = profile.Headquarters,
                ["foundedYear"] = profile.FoundedYear,
                ["employeeRange"] = profile.EmployeeRange,
                ["specialties"] = profile.Specialties,
                ["categories"] = profile.Categories,
                ["email"] = profile.Email,
                ["phone"] = profile.Phone,
                ["address"] = profile.Address
            };
        }

        public static Dictionary<string, object?> Piece(PreviewPiece piece, string reviewLink)
        {
            var data = piece.Data;
            var type = FirestoreApi.GetString(data, "type");

            return new Dictionary<string, object?>
            {
                ["id"] = piece.Id,
                ["type"] = type,
                ["title"] = FirestoreApi.GetString(data, "title"),
                ["subtitle"] = FirestoreApi.GetString(data, "subtitle"),
                ["excerpt"] = FirestoreApi.GetString(data, "excerpt"),
                ["bodyHtml"] = FirestoreApi.GetString(data, "bodyHtml"),
                ["coverUrl"] = FirestoreApi.GetString(data, "coverUrl"),
                ["wordCount"] = FirestoreApi.GetLong(data, "wordCount"),
                ["status"] = FirestoreApi.GetString(data, "status"),
                ["marker"] = piece.Marker,
                ["hasPendingChanges"] = VersionApproval.HasPendingChanges(data),
                ["liveVersion"] = VersionApproval.ApprovedVersion(data),
                ["currentVersion"] = VersionApproval.CurrentVersion(data),
                ["updatedAt"] = FirestoreApi.Convert(data.TryGetValue("updatedAt", out var updated) ? updated : null),
                ["canBook"] = type is ContentTypes.Whitepaper or ContentTypes.Webinar,
                ["reviewUrl"] = $"{reviewLink}?content={Uri.EscapeDataString(piece.Id)}"
            };
        }
    }
}
