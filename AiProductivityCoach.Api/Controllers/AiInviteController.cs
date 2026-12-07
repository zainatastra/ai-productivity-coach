using FirebaseAdmin.Auth;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AiProductivityCoach.Api.AiPublishing.Content;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Preview;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Security;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.Controllers
{
    /// <summary>
    /// Public side of an invitation. Everything here needs the secret token from the email; the
    /// token is checked by its hash, belongs to ONE email address and can be used once.
    /// </summary>
    [ApiController]
    [Route("api/ai/invitations")]
    [AllowAnonymous]
    public class AiInviteController : AiControllerBase
    {
        private static readonly TimeSpan Window = TimeSpan.FromHours(1);

        private readonly FirestoreDb _firestore;
        private readonly InvitationService _invitations;
        private readonly MembershipService _members;
        private readonly InvitationMailer _mailer;
        private readonly AiAuditService _audit;
        private readonly MidrangePreviewService _preview;

        public AiInviteController(
            FirestoreDb firestore, InvitationService invitations, MembershipService members,
            InvitationMailer mailer, AiAuditService audit, MidrangePreviewService preview)
        {
            _preview = preview;
            _firestore = firestore;
            _invitations = invitations;
            _members = members;
            _mailer = mailer;
            _audit = audit;
        }

        public class AcceptNewDto
        {
            public string? Token { get; set; }
            public string? Password { get; set; }
            public string? FullName { get; set; }
        }

        private string Caller => AiProductivityCoach.Api.AiPublishing.Security.ClientIp.Of(HttpContext);

        private async Task<string> ProviderNameAsync(string providerId)
        {
            var snap = await _firestore.Collection(AiCollections.Providers).Document(providerId).GetSnapshotAsync();
            return snap.Exists ? FirestoreApi.GetString(snap.ToDictionary(), "name") : string.Empty;
        }

        [HttpGet("preview")]
        public async Task<IActionResult> Preview([FromQuery] string? token)
        {
            if (!AttemptLimiter.Allow($"inv-preview:{Caller}", 60, Window))
                return Error(429, "too_many_attempts", "Too many attempts. Please try again later.");

            var info = await _invitations.FindByTokenAsync(token ?? string.Empty);

            // An unknown, used, revoked or expired link all look the same from outside.
            if (info == null || !info.IsUsable) return Ok(new { valid = false });

            var (accountExists, kind) = await AccountStateAsync(info.Email);

            return Ok(new { valid = true, email = info.Email, providerName = await ProviderNameAsync(info.ProviderId), accountExists, accountKind = kind });
        }

        /// <summary>Whether an account exists for this email on the platform login, and what kind it is.</summary>
        private async Task<(bool Exists, string Kind)> AccountStateAsync(string email)
        {
            try
            {
                var user = await FirebaseAuth.DefaultInstance.GetUserByEmailAsync(email);

                var role = user.CustomClaims != null && user.CustomClaims.TryGetValue("role", out var raw) ? raw?.ToString() : null;
                var configuredAdmin = (HttpContext.RequestServices.GetRequiredService<IConfiguration>().GetSection("AdminEmails").Get<List<string>>() ?? new())
                    .Any(a => string.Equals(a, email, StringComparison.OrdinalIgnoreCase));

                var canPublish = user.CustomClaims != null && user.CustomClaims.TryGetValue("canPublish", out var rawFlag) &&
                                 string.Equals(rawFlag?.ToString(), "true", StringComparison.OrdinalIgnoreCase);

                return (true, InviteAccounts.KindOf(true, user.Disabled, role, configuredAdmin, canPublish));
            }
            catch (FirebaseAuthException)
            {
                return (false, InviteAccounts.None);
            }
        }

        /// <summary>The MIDRANGE site calls the two "midrange" actions below with the shared key (never a browser).</summary>
        private bool MidrangeKeyOk() =>
            _preview.Ready && _preview.ApiKeyMatches(Request.Headers["X-API-Key"].FirstOrDefault());

        private static string LimitKeyOf(string? token)
        {
            var value = token ?? string.Empty;
            return value.Length > 24 ? value[..24] : value;
        }

        /// <summary>
        /// For the account screen on the MIDRANGE site: what the invitation is for. Only MIDRANGE invitations, only with
        /// the shared key, and limited per invitation (every visitor arrives from the MIDRANGE server's address).
        /// </summary>
        [HttpGet("midrange-info")]
        public async Task<IActionResult> MidrangeInfo([FromQuery] string? token)
        {
            Response.Headers.CacheControl = "no-store";

            if (!MidrangeKeyOk()) return NotFound(new { valid = false });

            if (!AttemptLimiter.Allow($"inv-mr-info:{LimitKeyOf(token)}", 120, Window))
                return Error(429, "too_many_attempts", "Too many attempts. Please try again later.");

            var info = await _invitations.FindByTokenAsync(token ?? string.Empty);
            if (info == null || !info.IsUsable || !string.Equals(info.Platform, Platforms.Midrange, StringComparison.OrdinalIgnoreCase))
                return Ok(new { valid = false });

            var (accountExists, kind) = await AccountStateAsync(info.Email);
            var provider = await _firestore.Collection(AiCollections.Providers).Document(info.ProviderId).GetSnapshotAsync();
            var data = provider.Exists ? provider.ToDictionary() : new Dictionary<string, object>();

            return Ok(new
            {
                valid = true,
                email = info.Email,
                providerId = info.ProviderId,
                providerName = FirestoreApi.GetString(data, "name"),
                language = FirestoreApi.GetString(data, "defaultLanguage", "de"),
                accountExists,
                accountKind = kind,
                // Someone who already has an account signs in on the platform instead of creating a new one.
                signInUrl = _mailer.InviteLink(token ?? string.Empty)
            });
        }

        /// <summary>The same account creation as "accept-new", asked for by the MIDRANGE site on behalf of the visitor.</summary>
        [HttpPost("accept-midrange")]
        public async Task<IActionResult> AcceptMidrange([FromBody] AcceptNewDto? request)
        {
            Response.Headers.CacheControl = "no-store";

            if (!MidrangeKeyOk()) return NotFound(new { valid = false });

            if (!AttemptLimiter.Allow($"inv-mr-accept:{LimitKeyOf(request?.Token)}", 10, Window))
                return Error(429, "too_many_attempts", "Too many attempts. Please try again later.");

            return await AcceptCoreAsync(request, Platforms.Midrange);
        }

        public class AcceptExistingDto
        {
            public string? Token { get; set; }
            public string? Password { get; set; }
        }

        private static readonly HttpClient PasswordCheckClient = new() { Timeout = TimeSpan.FromSeconds(15) };

        /// <summary>Checks an email + password pair with Firebase. Returns the user id, or null when it is wrong / not possible.</summary>
        private async Task<string?> VerifyPasswordAsync(string email, string password)
        {
            var apiKey = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Firebase:WebApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey)) return null;

            try
            {
                using var response = await PasswordCheckClient.PostAsJsonAsync(
                    $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={Uri.EscapeDataString(apiKey)}",
                    new { email, password, returnSecureToken = false });
                if (!response.IsSuccessStatusCode) return null;

                var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
                return body.TryGetProperty("localId", out var id) ? id.GetString() : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// A person who already has a company login accepts the MIDRANGE invitation by entering that password on the
        /// MIDRANGE site. Tightly limited per invitation, because it checks a password.
        /// </summary>
        [HttpPost("accept-midrange-existing")]
        public async Task<IActionResult> AcceptMidrangeExisting([FromBody] AcceptExistingDto? request)
        {
            Response.Headers.CacheControl = "no-store";

            if (!MidrangeKeyOk()) return NotFound(new { valid = false });

            if (!AttemptLimiter.Allow($"inv-mr-existing:{LimitKeyOf(request?.Token)}", 8, Window))
                return Error(429, "too_many_attempts", "Too many attempts. Please try again later.");

            var info = await _invitations.FindByTokenAsync(request?.Token ?? string.Empty);
            if (info == null || !info.IsUsable || !string.Equals(info.Platform, Platforms.Midrange, StringComparison.OrdinalIgnoreCase))
                return Error(400, "invalid_invitation", "This invitation is not valid any more.");

            var (exists, kind) = await AccountStateAsync(info.Email);
            if (!exists) return Error(409, "no_account", "There is no account for this email yet.");
            if (kind != InviteAccounts.Publisher) return Error(409, "use_platform_sign_in", "Please sign in on the platform to accept this invitation.");

            if (string.IsNullOrEmpty(request?.Password)) return Error(400, "wrong_password", "The password is not correct.");

            var configured = !string.IsNullOrWhiteSpace(HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Firebase:WebApiKey"]);
            if (!configured) return Error(503, "not_configured", "Sign-in on this page is not available right now.");

            var uid = await VerifyPasswordAsync(info.Email, request!.Password!);
            if (uid == null) return Error(401, "wrong_password", "The password is not correct.");

            if (PlatformScope.ConflictsWithHeld(await _members.PlatformsHeldAsync(uid), info.Platform))
                return Error(409, "platform_mismatch", "This person already has access on the other platform.");

            if (!await _invitations.MarkAcceptedAsync(info.Id, uid))
                return Error(409, "invalid_invitation", "This invitation was already used.");

            await _members.AddAsync(info.ProviderId, uid, info.Email, info.Platform, info.Id);

            var actor = new TenantContext(uid, info.Email, AiRoles.CompanyPublisher, info.Platform);
            await _audit.LogAsync(actor, AuditActions.InvitationAccepted, info.ProviderId, null, null,
                new Dictionary<string, object> { ["invitationId"] = info.Id, ["existingAccount"] = true });

            string fullName = string.Empty;
            try { fullName = (await FirebaseAuth.DefaultInstance.GetUserAsync(uid)).DisplayName ?? string.Empty; } catch { }

            var previewUrl = await _preview.CreateUrlAsync(info.ProviderId, uid);
            return Ok(new { email = info.Email, providerId = info.ProviderId, fullName, loginUrl = $"{_mailer.FrontendBaseUrl}/publisher/login", previewUrl });
        }

        [HttpPost("accept-new")]
        public async Task<IActionResult> AcceptNew([FromBody] AcceptNewDto? request)
        {
            if (!AttemptLimiter.Allow($"inv-accept:{Caller}", 10, Window))
                return Error(429, "too_many_attempts", "Too many attempts. Please try again later.");

            return await AcceptCoreAsync(request, null);
        }

        /// <summary>Creates the account for an invitation. When a platform is required, the invitation must be for it.</summary>
        private async Task<IActionResult> AcceptCoreAsync(AcceptNewDto? request, string? requiredPlatform)
        {
            var info = await _invitations.FindByTokenAsync(request?.Token ?? string.Empty);
            if (info == null || !info.IsUsable ||
                (requiredPlatform != null && !string.Equals(info.Platform, requiredPlatform, StringComparison.OrdinalIgnoreCase)))
                return Error(400, "invalid_invitation", "This invitation is not valid any more.");

            if (!InvitationTokens.IsAcceptablePassword(request?.Password))
                return Error(400, "weak_password", "Use at least 10 characters with letters and numbers.");

            var fullName = DocumentParser.Clean(request?.FullName, 100);
            if (fullName.Length == 0) fullName = info.Email.Split('@')[0];

            // An existing account must sign in instead: a link must never reset someone else's password.
            try
            {
                await FirebaseAuth.DefaultInstance.GetUserByEmailAsync(info.Email);
                return Error(409, "account_exists", "An account with this email already exists. Please sign in.");
            }
            catch (FirebaseAuthException)
            {
            }

            UserRecord? user = null;

            try
            {
                user = await FirebaseAuth.DefaultInstance.CreateUserAsync(new UserRecordArgs
                {
                    Email = info.Email,
                    Password = request!.Password,
                    DisplayName = fullName,
                    EmailVerified = true,   // the invitation was delivered to this address
                    Disabled = false
                });

                await FirebaseAuth.DefaultInstance.SetCustomUserClaimsAsync(user.Uid, new Dictionary<string, object>
                {
                    ["role"] = "publisher",
                    ["platform"] = info.Platform
                });

                await _firestore.Collection("users").Document(user.Uid).SetAsync(new Dictionary<string, object>
                {
                    ["email"] = info.Email,
                    ["fullName"] = fullName,
                    ["role"] = "publisher",
                    ["status"] = "active",
                    ["createdBy"] = "invitation",
                    ["createdAt"] = Timestamp.GetCurrentTimestamp(),
                    ["updatedAt"] = Timestamp.GetCurrentTimestamp()
                });

                if (!await _invitations.MarkAcceptedAsync(info.Id, user.Uid))
                {
                    await FirebaseAuth.DefaultInstance.DeleteUserAsync(user.Uid);
                    return Error(409, "invalid_invitation", "This invitation was already used.");
                }

                await _members.AddAsync(info.ProviderId, user.Uid, info.Email, info.Platform, info.Id);

                var actor = new TenantContext(user.Uid, info.Email, AiRoles.CompanyPublisher, info.Platform);
                await _audit.LogAsync(actor, AuditActions.InvitationAccepted, info.ProviderId, null, null,
                    new Dictionary<string, object> { ["invitationId"] = info.Id, ["existingAccount"] = false });

                // A MIDRANGE contact is sent on to the preview of their page (only once that page exists and is switched on).
                var previewUrl = info.Platform == Platforms.Midrange ? await _preview.CreateUrlAsync(info.ProviderId, user.Uid) : null;

                return Ok(new { email = info.Email, providerId = info.ProviderId, loginUrl = $"{_mailer.FrontendBaseUrl}/publisher/login", previewUrl });
            }
            catch (FirebaseAuthException ex)
            {
                return Error(409, "account_failed", $"The account could not be created ({ex.AuthErrorCode}).");
            }
            catch (Exception)
            {
                // Do not leave a half-created account behind.
                if (user != null)
                {
                    try { await FirebaseAuth.DefaultInstance.DeleteUserAsync(user.Uid); } catch { }
                }

                return Error(500, "account_failed", "The account could not be created.");
            }
        }
    }
}
