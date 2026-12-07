namespace AiProductivityCoach.Api.AiPublishing.Acquisition
{
    public sealed record CompanySendResult(string CompanyId, string Slug, bool Created, int ContentSynced);

    public sealed record CompanySendStatus(bool Sent, string CompanyId, string Slug, DateTime? SentAt);

    public sealed class PlatformNotSupportedException : Exception
    {
        public PlatformNotSupportedException(string message) : base(message) { }
    }

    /// <summary>
    /// Bridges one AI Publishing provider (collection <c>ai_providers</c>, the engine's own private
    /// workspace) onto a real, platform-owned directory record. Spec section 9: "MIDRANGE built
    /// behind an adapter interface, EY ERIC first". Sending is the admin's explicit "publish" action:
    /// the profile goes live on the target platform. Content pieces are only mirrored once the admin has approved them.
    /// </summary>
    public interface ICompanyPublishAdapter
    {
        string Platform { get; }

        Task<CompanySendResult> SendAsync(string providerId, CancellationToken ct);

        Task<CompanySendStatus> GetStatusAsync(string providerId, CancellationToken ct);

        /// <summary>
        /// Publishes only the live (approved) version of the provider's content - one piece, or all when
        /// <paramref name="onlyContentId"/> is null - and leaves the profile untouched, so edits the company
        /// made to its own profile on the platform are never overwritten. The provider must already have
        /// been sent to this platform.
        /// </summary>
        Task<int> PublishContentAsync(string providerId, string? onlyContentId, CancellationToken ct);
    }
}
