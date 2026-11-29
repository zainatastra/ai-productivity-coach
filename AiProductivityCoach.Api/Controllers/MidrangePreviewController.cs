using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AiProductivityCoach.Api.AiPublishing.Preview;
using AiProductivityCoach.Api.AiPublishing.Review;

namespace AiProductivityCoach.Api.Controllers
{
    /// <summary>
    /// What the MIDRANGE preview page shows. It is called by the MIDRANGE website itself (server to server), never by a
    /// visitor's browser: the caller has to know the shared key AND hold a valid link. Every failure looks the same.
    /// </summary>
    [ApiController]
    [Route("api/midrange-preview")]
    [AllowAnonymous]
    public class MidrangePreviewController : AiControllerBase
    {
        private readonly MidrangePreviewService _preview;

        public MidrangePreviewController(MidrangePreviewService preview)
        {
            _preview = preview;
        }

        [HttpGet("{token}")]
        public async Task<IActionResult> Get(string token)
        {
            Response.Headers.CacheControl = "no-store";

            if (!_preview.Ready || !_preview.ApiKeyMatches(Request.Headers["X-API-Key"].FirstOrDefault()))
                return NotFound(new { valid = false });

            // One link cannot be hammered (every visitor arrives from the MIDRANGE server, so the limit is per link).
            var prefix = token.Length > 24 ? token[..24] : token;
            if (!AttemptLimiter.Allow($"midrange-preview:{prefix}", 240, TimeSpan.FromHours(1)))
                return Error(429, "too_many_attempts", "Too many attempts. Please try again later.");

            var payload = await _preview.BuildAsync(token);

            return payload == null ? NotFound(new { valid = false }) : Ok(payload);
        }
    }
}
