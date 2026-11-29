using Microsoft.AspNetCore.Authorization;

namespace AiProductivityCoach.Api.Auth
{
    /// <summary>
    /// One login, two kinds of use. A regular user account can also be allowed to work as a company (publisher):
    /// the server sets a "canPublish" flag when it accepts an invitation for that email. The account stays a regular
    /// user everywhere except on company endpoints; there, and only there, the request acts as a publisher (with
    /// the stricter publisher session lifetime). The browser can never ask for it: the flag is a server-set claim,
    /// and which endpoint is being called decides.
    /// </summary>
    public static class RoleResolution
    {
        /// <summary>The policies that mean "a company is calling".</summary>
        private static readonly string[] PublisherPolicies = { "PublisherOnly", "PublisherOrAdmin" };

        public static bool NeedsPublisher(IEnumerable<(string? Policy, string? Roles)> requirements) =>
            requirements.Any(r =>
                (r.Policy != null && PublisherPolicies.Contains(r.Policy)) ||
                (r.Roles != null && r.Roles.Split(',').Select(x => x.Trim()).Contains("publisher", StringComparer.OrdinalIgnoreCase)));

        public static bool NeedsPublisher(Microsoft.AspNetCore.Http.Endpoint? endpoint) =>
            endpoint != null && NeedsPublisher(
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => ((string?)a.Policy, (string?)a.Roles)));

        /// <summary>
        /// Does this account carry the company flag at all? (A regular user only: administrators and company
        /// accounts are never affected by it.) Whether it is still in force also depends on the account still
        /// having an active company membership, so removing access takes the company access away immediately.
        /// </summary>
        public static bool IsFlagged(string primaryRole, string? canPublishClaim) =>
            primaryRole == "user" && string.Equals(canPublishClaim, "true", StringComparison.OrdinalIgnoreCase);

        /// <summary>The role this request acts as. Only a plain user with the company flag ever changes, and only on company endpoints.</summary>
        public static string ForRequest(string primaryRole, bool canPublish, bool endpointNeedsPublisher) =>
            primaryRole == "user" && canPublish && endpointNeedsPublisher ? "publisher" : primaryRole;
    }
}
