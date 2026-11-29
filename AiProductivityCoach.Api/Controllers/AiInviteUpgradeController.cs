using System.Security.Claims;
using FirebaseAdmin.Auth;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Preview;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Security;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.Controllers
{
    /// <summary>
    /// Accepting an invitation with an account that is a regular user account. The same login may then also be used
    /// as a company: the account keeps being a regular user, and gets a server-set "canPublish" flag that only
    /// takes effect on company endpoints. This needs a login (the person proves they own the account), the
    /// invitation for exactly that email, and an explicit confirmation. Administrators are not given this. It is
    /// a separate controller because the invitation controller is public as a whole, and a public marker would
    /// override the login requirement here.
    /// </summary>
    [ApiController]
    [Route("api/ai/invitations/upgrade")]
    [Authorize]
    public class AiInviteUpgradeController : AiControllerBase
    {
        private readonly FirestoreDb _firestore;
        private readonly InvitationService _invitations;
        private readonly MembershipService _members;
        private readonly AiAuditService _audit;
        private readonly MidrangePreviewService _preview;

        public AiInviteUpgradeController(FirestoreDb firestore, InvitationService invitations, MembershipService members, AiAuditService audit, MidrangePreviewService preview)
        {
            _firestore = firestore;
            _invitations = invitations;
            _members = members;
            _audit = audit;
            _preview = preview;
        }

        public class UpgradeDto
        {
            public string? Token { get; set; }
            public bool Confirm { get; set; }
        }

        [HttpPost]
        public async Task<IActionResult> Upgrade([FromBody] UpgradeDto? request)
        {
            if (!AttemptLimiter.Allow($"inv-upgrade:{ClientIp.Of(HttpContext)}", 10, TimeSpan.FromHours(1)))
                return Error(429, "too_many_attempts", "Too many attempts. Please try again later.");

            var uid = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var email = User.FindFirst(ClaimTypes.Email)?.Value ?? string.Empty;
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "user";
            if (string.IsNullOrWhiteSpace(uid)) return Unauthorized();

            // Never silently change an account: the person has to say yes to exactly this.
            if (request?.Confirm != true) return Error(400, "confirm_required", "Please confirm the conversion.");

            if (role == "admin") return Error(409, "admin_account", "An administrator account cannot be used as a company account.");

            var info = await _invitations.FindByTokenAsync(request.Token ?? string.Empty);
            if (info == null || !info.IsUsable)
                return Error(400, "invalid_invitation", "This invitation is not valid any more.");

            // The invitation belongs to one email address: nobody else can use the link.
            if (!string.Equals(info.Email, email.Trim(), StringComparison.OrdinalIgnoreCase))
                return Error(403, "wrong_account", "This invitation was sent to a different email address.");

            var record = await FirebaseAuth.DefaultInstance.GetUserAsync(uid);
            if (record.Disabled) return Error(403, "account_disabled", "This account is disabled.");

            var original = record.CustomClaims != null
                ? new Dictionary<string, object>(record.CustomClaims)
                : new Dictionary<string, object>();

            // A person belongs to one platform: access on the other one is never added to it.
            if (PlatformScope.ConflictsWithHeld(await _members.PlatformsHeldAsync(uid), info.Platform))
                return Error(409, "platform_mismatch", "This person already has access on the other platform.");

            if (!InviteAccounts.CanGetCompanyAccess(role))
                return Error(409, "already_company_account", "This account already is a company account. Please accept the invitation normally.");

            // The regular role stays as it is; only the company flag and platform are added.
            // The account's own "platform" claim only names the first platform; the access entries hold all of them.
            var keptPlatform = original.TryGetValue("platform", out var firstPlatform) && Platforms.IsValid(firstPlatform?.ToString())
                ? firstPlatform!.ToString()!
                : info.Platform;
            var withAccess = new Dictionary<string, object>(original) { ["canPublish"] = true, ["platform"] = keptPlatform };

            await FirebaseAuth.DefaultInstance.SetCustomUserClaimsAsync(uid, withAccess);

            // The invitation can only be used once; if somebody else was faster, put the account back as it was.
            if (!await _invitations.MarkAcceptedAsync(info.Id, uid))
            {
                await FirebaseAuth.DefaultInstance.SetCustomUserClaimsAsync(uid, original);
                return Error(409, "invalid_invitation", "This invitation was already used.");
            }

            await _firestore.Collection("users").Document(uid).SetAsync(new Dictionary<string, object>
            {
                ["companyAccess"] = true,
                ["updatedAt"] = Timestamp.GetCurrentTimestamp()
            }, SetOptions.MergeAll);

            await _members.AddAsync(info.ProviderId, uid, info.Email, info.Platform, info.Id);

            var actor = new TenantContext(uid, info.Email, AiRoles.CompanyPublisher, info.Platform);
            await _audit.LogAsync(actor, AuditActions.InvitationAccepted, info.ProviderId, null, null,
                new Dictionary<string, object> { ["invitationId"] = info.Id, ["existingAccount"] = true, ["companyAccessAdded"] = true });
            await _audit.LogAsync(actor, AuditActions.CompanyAccessAdded, info.ProviderId, null, null,
                new Dictionary<string, object> { ["invitationId"] = info.Id });

            var previewUrl = info.Platform == Platforms.Midrange ? await _preview.CreateUrlAsync(info.ProviderId, uid) : null;

            return Ok(new { providerId = info.ProviderId, previewUrl });
        }
    }
}
