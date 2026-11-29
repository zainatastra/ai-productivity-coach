using Microsoft.AspNetCore.Mvc;
using FirebaseAdmin.Auth;
using Microsoft.AspNetCore.Authorization;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.Controllers
{
    /// <summary>
    /// Emergency tool to give an existing account the admin role. It is OFF in production: a standing endpoint that
    /// lets any admin silently create more admins is a persistence tool for anyone who steals one admin session.
    /// Normal admins are defined by the AdminEmails setting. To use this in production on purpose, set
    /// Dev:EnableMakeAdmin=true, make the change, and set it back; every use is written to the audit log.
    /// </summary>
    [ApiController]
    [Route("api/dev")]
    [Authorize(Policy = "AdminOnly")]
    public class DevController : AiControllerBase
    {
        private readonly IWebHostEnvironment _environment;
        private readonly IConfiguration _configuration;
        private readonly AiAuditService _audit;
        private readonly ILogger<DevController> _logger;

        public DevController(IWebHostEnvironment environment, IConfiguration configuration, AiAuditService audit, ILogger<DevController> logger)
        {
            _environment = environment;
            _configuration = configuration;
            _audit = audit;
            _logger = logger;
        }

        /// <summary>Always on outside production; in production only when it was switched on deliberately.</summary>
        public static bool IsEnabled(bool isProduction, bool switchedOn) => !isProduction || switchedOn;

        [HttpPost("make-admin/{uid}")]
        public async Task<IActionResult> MakeAdmin(string uid)
        {
            // Pretends not to exist while it is off.
            if (!IsEnabled(_environment.IsProduction(), _configuration.GetValue<bool>("Dev:EnableMakeAdmin")))
                return NotFound();

            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            if (string.IsNullOrWhiteSpace(uid) || uid.Length > 128)
                return Error(400, "invalid_uid", "Please give a valid user id.");

            UserRecord target;
            try
            {
                target = await FirebaseAuth.DefaultInstance.GetUserAsync(uid);
            }
            catch (FirebaseAuthException)
            {
                return Error(404, "user_not_found", "No account with this id exists.");
            }

            if (target.Disabled) return Error(409, "user_disabled", "This account is disabled.");

            // Keep the claims the account already has (for example its platform); only the role changes.
            var claims = target.CustomClaims != null
                ? new Dictionary<string, object>(target.CustomClaims)
                : new Dictionary<string, object>();
            claims["role"] = "admin";

            await FirebaseAuth.DefaultInstance.SetCustomUserClaimsAsync(uid, claims);

            await _audit.LogAsync(actor, AuditActions.AdminRoleGranted, null, null, null,
                new Dictionary<string, object> { ["targetUid"] = uid, ["targetEmail"] = target.Email ?? string.Empty });

            _logger.LogWarning("[Dev] {Actor} gave the admin role to account {Target}.", actor.UserId, uid);

            return Ok(new { ok = true, uid });
        }
    }
}
