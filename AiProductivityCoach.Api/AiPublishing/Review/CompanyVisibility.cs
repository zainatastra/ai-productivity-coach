using AiProductivityCoach.Api.AiPublishing.Domain;

namespace AiProductivityCoach.Api.AiPublishing.Review
{
    /// <summary>Which statuses a company contact may see at all: only what was handed over to the company or is already approved.</summary>
    public static class CompanyVisibility
    {
        public static readonly string[] Statuses =
        {
            ContentStatus.CompanyReview, ContentStatus.PendingAdminReview, ContentStatus.ChangesRequested,
            ContentStatus.Rejected, ContentStatus.Approved, ContentStatus.Published
        };
    }
}
