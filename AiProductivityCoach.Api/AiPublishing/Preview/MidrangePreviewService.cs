using System.Security.Cryptography;
using System.Text;
using Google.Cloud.Firestore;
using AiProductivityCoach.Api.AiPublishing.Acquisition;
using AiProductivityCoach.Api.AiPublishing.Content;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Profile;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.AiPublishing.Preview
{
    /// <summary>
    /// The MIDRANGE preview page: a company contact sees their profile and pieces as they will look on MIDRANGE, before
    /// anything is public. The page itself lives on the MIDRANGE site; it asks this service for the content every time it
    /// is opened, so unapproved drafts are never copied into the client's WordPress.
    /// </summary>
    public sealed class MidrangePreviewService
    {
        public const string Platform = Platforms.Midrange;
        public const string PagePath = "/ai-vorschau/";
        public const string InvitePath = "/ai-einladung/";
        public const string EpochField = "previewEpoch";

        private readonly MidrangeOptions _options;
        private readonly FirestoreDb _firestore;
        private readonly InvitationMailer _mailer;

        public MidrangePreviewService(MidrangeOptions options, FirestoreDb firestore, InvitationMailer mailer)
        {
            _options = options;
            _firestore = firestore;
            _mailer = mailer;
        }

        /// <summary>Only when the preview was switched on and the connection to MIDRANGE is set up.</summary>
        public bool Ready => _options.PreviewReady && !string.IsNullOrWhiteSpace(_options.ApiKey);

        /// <summary>The address of the account screen on the MIDRANGE site for one invitation token.</summary>
        public static string BuildInviteUrl(string siteUrl, string token) =>
            $"{siteUrl.TrimEnd('/')}{InvitePath}?token={Uri.EscapeDataString(token)}";

        /// <summary>
        /// Where a MIDRANGE contact creates their account (the screen lives on the MIDRANGE site). Null while the
        /// MIDRANGE connection is not switched on, so the normal invitation page is used instead.
        /// </summary>
        public string? InviteUrl(string token) => Ready ? BuildInviteUrl(_options.SiteUrl, token) : null;

        private byte[] Key => PreviewToken.DeriveKey(_options.ApiKey);

        private DocumentReference Member(string providerId, string uid) =>
            _firestore.Collection(AiCollections.Members).Document(MembershipService.IdOf(providerId, uid));

        /// <summary>Whether the caller knows the shared key the MIDRANGE site uses to talk to us.</summary>
        public bool ApiKeyMatches(string? supplied)
        {
            if (!Ready || string.IsNullOrEmpty(supplied)) return false;

            var expected = Encoding.UTF8.GetBytes(_options.ApiKey);
            var given = Encoding.UTF8.GetBytes(supplied);

            return CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(expected), SHA256.HashData(given));
        }

        private string UrlFor(string providerId, string uid, long epoch)
        {
            var claims = new PreviewClaims(providerId, uid, Platform, DateTimeOffset.UtcNow.Add(PreviewToken.Lifetime).ToUnixTimeSeconds(), epoch);
            return $"{_options.SiteUrl.TrimEnd('/')}{PagePath}{PreviewToken.Create(Key, claims)}";
        }

        /// <summary>A fresh link for a person who has MIDRANGE access to the provider; null if there is none to give.</summary>
        public async Task<string?> CreateUrlAsync(string providerId, string uid)
        {
            if (!Ready) return null;

            var snap = await Member(providerId, uid).GetSnapshotAsync();
            if (!snap.Exists) return null;

            var data = snap.ToDictionary();
            if (FirestoreApi.GetString(data, "status") != "active") return null;
            if (!PlatformScope.MemberPlatforms(data).Contains(Platform)) return null;

            return UrlFor(providerId, uid, FirestoreApi.GetLong(data, EpochField));
        }

        /// <summary>Cancels every link already handed out to this person (new ones can still be made).</summary>
        public async Task<bool> RevokeAsync(string providerId, string uid)
        {
            var reference = Member(providerId, uid);
            var snap = await reference.GetSnapshotAsync();
            if (!snap.Exists) return false;

            await reference.UpdateAsync(new Dictionary<string, object> { [EpochField] = FieldValue.Increment(1) });
            return true;
        }

        /// <summary>
        /// What the preview page shows for a link, or null when the link is not valid (unknown, expired, tampered with,
        /// cancelled, or its person no longer has access). Nothing in the answer says which.
        /// </summary>
        public async Task<Dictionary<string, object?>?> BuildAsync(string? token)
        {
            if (!Ready) return null;

            var claims = PreviewToken.Read(Key, token, DateTimeOffset.UtcNow);
            if (claims == null || claims.Platform != Platform) return null;

            var member = await Member(claims.ProviderId, claims.Uid).GetSnapshotAsync();
            if (!member.Exists) return null;

            var memberData = member.ToDictionary();
            if (FirestoreApi.GetString(memberData, "status") != "active") return null;
            if (!PlatformScope.MemberPlatforms(memberData).Contains(Platform)) return null;
            if (FirestoreApi.GetLong(memberData, EpochField) != claims.Epoch) return null;

            var provider = await _firestore.Collection(AiCollections.Providers).Document(claims.ProviderId).GetSnapshotAsync();
            if (!provider.Exists) return null;

            var providerData = provider.ToDictionary();
            if (FirestoreApi.GetString(providerData, "status") == ProviderStatus.Archived) return null;

            var snapshot = await _firestore.Collection(AiCollections.Content).WhereEqualTo("providerId", claims.ProviderId).GetSnapshotAsync();
            var pieces = PreviewPieces.Select(snapshot.Documents.Select(doc => (doc.Id, (IDictionary<string, object>)doc.ToDictionary())), Platform);

            return new Dictionary<string, object?>
            {
                ["valid"] = true,
                ["platform"] = Platform,
                ["language"] = FirestoreApi.GetString(providerData, "defaultLanguage", "de"),
                ["expiresAt"] = DateTimeOffset.FromUnixTimeSeconds(claims.ExpiresAt).ToString("O"),
                ["company"] = PreviewPayload.Company(providerData),
                ["counts"] = PreviewPieces.Count(pieces).ToDictionary(
                    pair => pair.Key, pair => (object?)new { total = pair.Value.Total, notApproved = pair.Value.NotApproved }),
                ["pieces"] = pieces.Select(piece => PreviewPayload.Piece(piece, _mailer.ReviewLink)).ToList(),
                ["links"] = new Dictionary<string, object?> { ["review"] = _mailer.ReviewLink, ["login"] = _mailer.LoginLink }
            };
        }
    }
}
