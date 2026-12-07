using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AiProductivityCoach.Api.AiPublishing.Acquisition;
using AiProductivityCoach.Api.AiPublishing.Content;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Pdf;
using AiProductivityCoach.Api.AiPublishing.Preview;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.Controllers
{
    /// <summary>
    /// Admin side of the review workflow: company access (invitations, members), handing a draft to
    /// the company, the admin decision, comments and the review queue. Every status change goes
    /// through the state machine in <see cref="ContentWorkflow"/>.
    /// </summary>
    [ApiController]
    [Route("api/ai")]
    [Authorize(Policy = "AdminOnly")]
    public class AiReviewController : AiControllerBase
    {
        private readonly FirestoreDb _firestore;
        private readonly InvitationService _invitations;
        private readonly MembershipService _members;
        private readonly InvitationMailer _mailer;
        private readonly ReviewStore _review;
        private readonly ContentStore _store;
        private readonly AiAuditService _audit;
        private readonly ContentPdfBuilder _pdfs;
        private readonly ILogger<AiReviewController> _logger;
        private readonly IReadOnlyDictionary<string, ICompanyPublishAdapter> _publishAdapters;
        private readonly MidrangePreviewService _preview;

        public AiReviewController(
            FirestoreDb firestore,
            InvitationService invitations,
            MembershipService members,
            InvitationMailer mailer,
            ReviewStore review,
            ContentStore store,
            AiAuditService audit,
            ContentPdfBuilder pdfs,
            ILogger<AiReviewController> logger,
            IEnumerable<ICompanyPublishAdapter> publishAdapters,
            MidrangePreviewService preview)
        {
            _preview = preview;
            _publishAdapters = publishAdapters.ToDictionary(a => a.Platform);
            _firestore = firestore;
            _invitations = invitations;
            _members = members;
            _mailer = mailer;
            _review = review;
            _store = store;
            _audit = audit;
            _pdfs = pdfs;
            _logger = logger;
        }

        public class InviteDto
        {
            public string? Email { get; set; }
            public string? Platform { get; set; }
            public bool SendEmail { get; set; }
        }

        public class HandoverDto
        {
            public bool Notify { get; set; }
            public string? Note { get; set; }

            /// <summary>The platforms this piece is for. Empty = the platforms the profile was already sent to.</summary>
            public List<string>? Platforms { get; set; }
        }

        public class DecisionDto
        {
            public string? Decision { get; set; }
            public string? Note { get; set; }
        }

        private sealed record DecisionPlan(string[] From, string To, bool NoteRequired);

        public class CommentDto
        {
            public string? Text { get; set; }
        }

        // ───────────── company access ─────────────

        private async Task<DocumentSnapshot?> ProviderAsync(string providerId)
        {
            var snap = await _firestore.Collection(AiCollections.Providers).Document(providerId).GetSnapshotAsync();
            return snap.Exists ? snap : null;
        }

        [HttpGet("providers/{providerId}/access")]
        public async Task<IActionResult> GetAccess(string providerId)
        {
            var provider = await ProviderAsync(providerId);
            if (provider == null) return Error(404, "provider_not_found", "Provider not found.");

            return Ok(new
            {
                invitations = await _invitations.ListAsync(providerId),
                members = await _members.ListAsync(providerId),
                emailConfigured = _mailer.IsConfigured,
                previewReady = _preview.Ready,
                sentTo = PlatformAccess.SentStates(provider.ToDictionary())
            });
        }

        [HttpPost("providers/{providerId}/invitations")]
        public async Task<IActionResult> Invite(string providerId, [FromBody] InviteDto? request)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var provider = await ProviderAsync(providerId);
            if (provider == null) return Error(404, "provider_not_found", "Provider not found.");

            var data = provider.ToDictionary();
            if (FirestoreApi.GetString(data, "status") == ProviderStatus.Archived)
                return Error(409, "provider_archived", "Archived providers cannot be changed.");

            var email = InvitationTokens.NormalizeEmail(request?.Email);
            if (email == null) return Error(400, "invalid_email", "Please enter a valid email address.");

            // The company is invited to ONE platform, chosen here - not to whichever one the admin belongs to.
            var platform = request?.Platform?.Trim().ToLowerInvariant();
            if (!Platforms.IsValid(platform)) return Error(400, "invalid_platform", "Choose the platform to invite the company to.");

            // Each platform has its own preview: nobody can be invited before the profile was sent there.
            if (!PlatformAccess.IsSentTo(data, platform!))
                return Error(409, "not_sent_to_platform", "Send the profile to this platform first.");

            // A person belongs to one platform: someone who already has access on the other one cannot be invited here.
            if (PlatformScope.ConflictsWithHeld(await _members.PlatformsHeldByEmailAsync(email), platform!))
                return Error(409, "already_on_other_platform", "This person already has access on the other platform. Remove that access first or use another email address.");

            var (id, token) = await _invitations.CreateAsync(providerId, email, platform!, actor.UserId);
            // A MIDRANGE contact creates their account on the MIDRANGE site itself (once that connection is on).
            var link = (platform == Platforms.Midrange ? _preview.InviteUrl(token) : null) ?? _mailer.InviteLink(token);

            await _audit.LogAsync(actor, AuditActions.InvitationCreated, providerId, null, null,
                new Dictionary<string, object> { ["invitationId"] = id, ["email"] = email, ["platform"] = platform! });

            var emailed = new MailResult(false, null);

            if (request?.SendEmail == true)
            {
                var documents = await InviteDocumentsAsync(providerId, platform!);
                emailed = await _mailer.SendInvitationAsync(email, FirestoreApi.GetString(data, "name"), link, FirestoreApi.GetString(data, "defaultLanguage", "de"), platform, documents);

                if (emailed.Sent)
                    await _audit.LogAsync(actor, AuditActions.InvitationEmailSent, providerId, null, null,
                        new Dictionary<string, object> { ["invitationId"] = id });
            }

            // The link is only ever shown here: afterwards just its hash exists.
            return StatusCode(201, new { id, email, platform, acceptUrl = link, emailSent = emailed.Sent, emailError = emailed.Error });
        }

        /// <summary>Titles and links (not the texts) of what the company will find on this platform; at most 30, never fails the invite.</summary>
        private async Task<IReadOnlyList<InviteDocument>> InviteDocumentsAsync(string providerId, string platform)
        {
            try
            {
                var snapshot = await _firestore.Collection(AiCollections.Content).WhereEqualTo("providerId", providerId).GetSnapshotAsync();
                var pieces = PreviewPieces.Select(snapshot.Documents.Select(d => (d.Id, (IDictionary<string, object>)d.ToDictionary())), platform);

                return pieces
                    .Select(piece => new InviteDocument(
                        FirestoreApi.GetString(piece.Data, "type"),
                        FirestoreApi.GetString(piece.Data, "title"),
                        $"{_mailer.ReviewLink}?content={Uri.EscapeDataString(piece.Id)}"))
                    .Where(d => d.Title.Length > 0 && d.Type is "whitepaper" or "webinar" or "article")
                    .Take(30)
                    .ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[Invite] Could not list the content for the invitation email of {ProviderId}.", providerId);
                return Array.Empty<InviteDocument>();
            }
        }

        [HttpPost("providers/{providerId}/invitations/{invitationId}/revoke")]
        public async Task<IActionResult> Revoke(string providerId, string invitationId)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            if (!await _invitations.RevokeAsync(providerId, invitationId))
                return Error(404, "invitation_not_found", "No open invitation found.");

            await _audit.LogAsync(actor, AuditActions.InvitationRevoked, providerId, null, null,
                new Dictionary<string, object> { ["invitationId"] = invitationId });

            return NoContent();
        }

        /// <summary>A fresh MIDRANGE preview link for one of the company's contacts (to hand to them yourself).</summary>
        [HttpPost("providers/{providerId}/members/{uid}/preview-link")]
        public async Task<IActionResult> MemberPreviewLink(string providerId, string uid)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            if (!_preview.Ready) return Error(503, "preview_not_available", "The preview is not available yet.");

            var url = await _preview.CreateUrlAsync(providerId, uid);
            return url == null ? Error(404, "preview_not_found", "This person has no MIDRANGE access.") : Ok(new { url });
        }

        /// <summary>Cancels every preview link already given to this contact.</summary>
        [HttpPost("providers/{providerId}/members/{uid}/preview-revoke")]
        public async Task<IActionResult> RevokeMemberPreviewLinks(string providerId, string uid)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            if (!await _preview.RevokeAsync(providerId, uid)) return Error(404, "member_not_found", "This person has no access.");

            await _audit.LogAsync(actor, AuditActions.PreviewLinksRevoked, providerId, null, null,
                new Dictionary<string, object> { ["uid"] = uid });

            return NoContent();
        }

        [HttpDelete("providers/{providerId}/members/{uid}")]
        public async Task<IActionResult> RemoveMember(string providerId, string uid)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            if (!await _members.RemoveAsync(providerId, uid))
                return Error(404, "member_not_found", "This person has no access.");

            await _audit.LogAsync(actor, AuditActions.MemberRemoved, providerId, null, null,
                new Dictionary<string, object> { ["uid"] = uid });

            return NoContent();
        }

        // ───────────── handing over and deciding ─────────────

        [HttpPost("content/{contentId}/send-to-company")]
        public async Task<IActionResult> SendToCompany(string contentId, [FromBody] HandoverDto? request)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var doc = await _store.GetAsync(contentId);
            if (doc == null) return Error(404, "content_not_found", "Content not found.");

            var data = doc.ToDictionary();
            var providerId = FirestoreApi.GetString(data, "providerId");

            var provider = await ProviderAsync(providerId);
            var providerData = provider?.ToDictionary() ?? new Dictionary<string, object>();

            // Which platforms this piece is for: only platforms the profile was already sent to can be named.
            var choice = PlatformScope.ChooseHandover(request?.Platforms, platform => PlatformAccess.IsSentTo(providerData, platform));
            if (!choice.Ok) return Error(choice.Code == "invalid_platform" ? 400 : 409, choice.Code!, "This piece cannot be handed over for that platform.");

            var allMembers = await _members.ListAsync(providerId);
            if (allMembers.Count == 0)
                return Error(409, "no_company_access", "Invite a company contact first.");

            // Only contacts on one of those platforms get it (everybody, when it is not tied to a platform yet).
            var members = allMembers
                .Where(m => PlatformScope.ShouldReceive(choice.Platforms,
                    PlatformScope.MemberPlatforms(m.Where(pair => pair.Value != null).ToDictionary(pair => pair.Key, pair => pair.Value!))))
                .ToList();
            if (members.Count == 0)
                return Error(409, "no_company_access_on_platform", "Nobody has access on that platform yet. Invite a contact for it first.");

            return await Guard(async () =>
            {
                await _review.TransitionAsync(contentId, new[] { ContentStatus.Draft, ContentStatus.ChangesRequested },
                    ContentStatus.CompanyReview, actor, request?.Note, CommentKinds.Handover);

                // Remember which platforms this piece is for; that is what decides who can see it.
                await _firestore.Collection(AiCollections.Content).Document(contentId).UpdateAsync(new Dictionary<string, object>
                {
                    ["reviewPlatforms"] = choice.Platforms.Count > 0 ? choice.Platforms : (object)FieldValue.Delete
                });

                await _audit.LogAsync(actor, AuditActions.ContentSentToCompany, providerId, contentId, null,
                    new Dictionary<string, object> { ["members"] = members.Count, ["platforms"] = string.Join(",", choice.Platforms) });

                var emailed = 0;
                var failed = 0;

                if (request?.Notify == true && _mailer.IsConfigured)
                {
                    var name = FirestoreApi.GetString(providerData, "name");
                    var language = FirestoreApi.GetString(providerData, "defaultLanguage", "de");
                    var title = FirestoreApi.GetString(data, "title");
                    var type = FirestoreApi.GetString(data, "type");

                    // Fetched once for everybody; a failure here only means the email goes out with the link alone.
                    PreparedContentPdf? prepared = null;
                    try
                    {
                        prepared = await _pdfs.PrepareAsync(providerData, contentId, data, language, HttpContext.RequestAborted);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogWarning(ex, "[Review] Could not prepare the PDF for {ContentId}; sending the link only.", contentId);
                    }

                    var link = $"{_mailer.ReviewLink}?content={Uri.EscapeDataString(contentId)}";

                    foreach (var member in members)
                    {
                        var email = member.GetValueOrDefault("email")?.ToString() ?? string.Empty;
                        // The email comes from the platform the piece is for, among those this person holds.
                        var memberPlatforms = PlatformScope.MemberPlatforms(member.Where(pair => pair.Value != null).ToDictionary(pair => pair.Key, pair => pair.Value!));
                        var memberPlatform = choice.Platforms.FirstOrDefault(memberPlatforms.Contains) ?? memberPlatforms.FirstOrDefault();

                        InvitationMailer.MailAttachment? attachment = null;
                        if (prepared != null)
                        {
                            try
                            {
                                var watermark = $"{email} \u2022 {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
                                attachment = new InvitationMailer.MailAttachment(ContentPdfBuilder.FileName(title), ContentPdfBuilder.Render(prepared, watermark, _logger));
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning(ex, "[Review] Could not render the PDF for {ContentId}; sending the link only.", contentId);
                            }
                        }

                        var result = await _mailer.SendReviewRequestAsync(email, name, title, type, language, link, attachment, memberPlatform);
                        if (result.Sent) emailed++; else failed++;
                    }
                }

                return Ok(new { status = ContentStatus.CompanyReview, emailed, failed });
            });
        }

        public class PlatformsDto
        {
            public List<string>? Platforms { get; set; }
        }

        /// <summary>
        /// Sets which platforms a piece is for. Company contacts only see pieces that belong to their platform, so this is
        /// also how an older piece (without a platform) is made visible to the right contacts. An empty list hides it.
        /// </summary>
        [HttpPut("content/{contentId}/platforms")]
        public async Task<IActionResult> SetPlatforms(string contentId, [FromBody] PlatformsDto? request)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var doc = await _store.GetAsync(contentId);
            if (doc == null) return Error(404, "content_not_found", "Content not found.");

            var data = doc.ToDictionary();
            var providerId = FirestoreApi.GetString(data, "providerId");
            var provider = await ProviderAsync(providerId);
            var providerData = provider?.ToDictionary() ?? new Dictionary<string, object>();

            var choice = PlatformScope.ChooseAssignment(request?.Platforms, platform => PlatformAccess.IsSentTo(providerData, platform));
            if (!choice.Ok) return Error(choice.Code == "invalid_platform" ? 400 : 409, choice.Code!, "This piece cannot be assigned to that platform.");

            await _firestore.Collection(AiCollections.Content).Document(contentId).UpdateAsync(new Dictionary<string, object>
            {
                ["reviewPlatforms"] = choice.Platforms.Count > 0 ? choice.Platforms : (object)FieldValue.Delete
            });

            await _audit.LogAsync(actor, AuditActions.ContentPlatformsChanged, providerId, contentId, null,
                new Dictionary<string, object> { ["platforms"] = string.Join(",", choice.Platforms) });

            // What it belongs to now also includes any platform it was already published to.
            var updated = new Dictionary<string, object>(data) { ["reviewPlatforms"] = choice.Platforms };
            return Ok(new { scopePlatforms = PlatformScope.PiecePlatforms(updated) });
        }

        [HttpPost("content/{contentId}/decision")]
        public async Task<IActionResult> Decide(string contentId, [FromBody] DecisionDto? request, CancellationToken ct)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var decision = request?.Decision?.Trim().ToLowerInvariant();
            var note = request?.Note?.Trim();

            var plan = decision switch
            {
                "approve" => new DecisionPlan(new[] { ContentStatus.PendingAdminReview, ContentStatus.Draft }, ContentStatus.Approved, false),
                "request_changes" => new DecisionPlan(new[] { ContentStatus.PendingAdminReview }, ContentStatus.ChangesRequested, true),
                "reject" => new DecisionPlan(new[] { ContentStatus.PendingAdminReview }, ContentStatus.Rejected, true),
                "reopen" => new DecisionPlan(new[] { ContentStatus.Rejected }, ContentStatus.Draft, false),
                _ => new DecisionPlan(Array.Empty<string>(), string.Empty, false)
            };

            if (plan.To.Length == 0) return Error(400, "invalid_decision", "Unknown decision.");
            if (plan.NoteRequired && (note?.Length ?? 0) < 3) return Error(400, "note_required", "Please add a short reason.");

            var doc = await _store.GetAsync(contentId);
            if (doc == null) return Error(404, "content_not_found", "Content not found.");

            var providerId = FirestoreApi.GetString(doc.ToDictionary(), "providerId");

            return await Guard(async () =>
            {
                await _review.TransitionAsync(contentId, plan.From, plan.To, actor, note, CommentKinds.Decision);

                await _audit.LogAsync(actor, AuditActions.ContentDecision, providerId, contentId, null,
                    new Dictionary<string, object> { ["decision"] = decision!, ["status"] = plan.To });

                if (decision == "approve") await AutoPublishAsync(contentId, actor, ct);

                return Ok(new { status = plan.To });
            });
        }

        // ───────────── trail and queue ─────────────

        [HttpGet("content/{contentId}/review")]
        public async Task<IActionResult> GetReview(string contentId)
        {
            var doc = await _store.GetAsync(contentId);
            if (doc == null) return Error(404, "content_not_found", "Content not found.");

            var data = doc.ToDictionary();
            var providerDoc = await ProviderAsync(FirestoreApi.GetString(data, "providerId"));
            var sentTo = providerDoc == null
                ? new Dictionary<string, bool>()
                : PlatformAccess.SentStates(providerDoc.ToDictionary());

            return Ok(new
            {
                sentTo,
                scopePlatforms = PlatformScope.PiecePlatforms(data),
                publishedVersions = Platforms.All.ToDictionary(platform => platform, platform => VersionApproval.PublishedVersion(data, platform)),
                status = FirestoreApi.GetString(data, "status"),
                reviewRound = FirestoreApi.GetLong(data, "reviewRound"),
                companyRevisions = FirestoreApi.GetLong(data, "companyRevisions"),
                maxCompanyRevisions = ReviewStore.MaxCompanyRevisionsPerRound,
                currentVersion = VersionApproval.CurrentVersion(data),
                approvedVersion = VersionApproval.ApprovedVersion(data),
                hasPendingChanges = VersionApproval.HasPendingChanges(data),
                approvalRequest = data.TryGetValue(VersionApproval.RequestField, out var rawRequest) && rawRequest is Dictionary<string, object> requestMap
                    ? FirestoreApi.Convert(requestMap)
                    : null,
                comments = await _review.ListCommentsAsync(contentId),
                statusLog = await _review.ListStatusLogAsync(contentId)
            });
        }

        [HttpPost("content/{contentId}/comments")]
        public async Task<IActionResult> Comment(string contentId, [FromBody] CommentDto? request)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var doc = await _store.GetAsync(contentId);
            if (doc == null) return Error(404, "content_not_found", "Content not found.");

            return await Guard(async () =>
            {
                await _review.AddCommentAsync(contentId, actor, request?.Text ?? string.Empty);

                await _audit.LogAsync(actor, AuditActions.ContentCommented, FirestoreApi.GetString(doc.ToDictionary(), "providerId"), contentId);

                return NoContent();
            });
        }

        public class ApprovalDecisionDto
        {
            public string? Decision { get; set; }
            public string? Note { get; set; }
        }

        /// <summary>Approve, send back or reject the pending changes of a live piece.</summary>
        [HttpPost("content/{contentId}/approval-decision")]
        public async Task<IActionResult> DecideApproval(string contentId, [FromBody] ApprovalDecisionDto? request, CancellationToken ct)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var decision = request?.Decision?.Trim().ToLowerInvariant();
            if (!VersionApproval.IsValidDecision(decision)) return Error(400, "invalid_decision", "Unknown decision.");

            var doc = await _store.GetAsync(contentId);
            if (doc == null) return Error(404, "content_not_found", "Content not found.");

            var providerId = FirestoreApi.GetString(doc.ToDictionary(), "providerId");

            return await Guard(async () =>
            {
                var live = await _review.DecideApprovalAsync(contentId, decision!, actor, request?.Note);

                await _audit.LogAsync(actor, AuditActions.ApprovalDecided, providerId, contentId, null,
                    new Dictionary<string, object> { ["decision"] = decision!, ["liveVersion"] = live });

                if (decision == "approve") await AutoPublishAsync(contentId, actor, ct);

                return Ok(new { liveVersion = live, decision });
            });
        }

        /// <summary>
        /// After an approval the live version goes out by itself to the platforms this piece belongs to and the profile was
        /// already sent to. A failure never undoes the approval: the admin can still use "Publish live version".
        /// </summary>
        private async Task AutoPublishAsync(string contentId, AiProductivityCoach.Api.AiPublishing.Security.TenantContext actor, CancellationToken ct)
        {
            try
            {
                var doc = await _store.GetAsync(contentId);
                if (doc == null) return;

                var data = doc.ToDictionary();
                var providerId = FirestoreApi.GetString(data, "providerId");
                var providerDoc = await ProviderAsync(providerId);
                if (providerDoc == null) return;

                var provider = providerDoc.ToDictionary();
                var live = VersionApproval.ApprovedVersion(data);

                foreach (var platform in PlatformScope.PiecePlatforms(data))
                {
                    if (!_publishAdapters.ContainsKey(platform) || !PlatformAccess.IsSentTo(provider, platform)) continue;

                    var synced = await _publishAdapters[platform].PublishContentAsync(providerId, contentId, ct);

                    await _audit.LogAsync(actor, AuditActions.ContentPublishedToPlatform, providerId, contentId, null,
                        new Dictionary<string, object> { ["platform"] = platform, ["version"] = live, ["synced"] = synced, ["auto"] = true });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[Review] Automatic publishing of {ContentId} failed.", contentId);
            }
        }

        public class PublishDto
        {
            public List<string>? Platforms { get; set; }
        }

        /// <summary>
        /// Publishes the live version of this piece to platforms the provider was already sent to.
        /// Only this piece goes out, and the profile is never touched. One platform failing does not
        /// stop the others; each gets its own result.
        /// </summary>
        [HttpPost("content/{contentId}/publish")]
        public async Task<IActionResult> Publish(string contentId, [FromBody] PublishDto? request, CancellationToken ct)
        {
            var actor = Actor;
            if (actor == null || !actor.IsAdmin) return Unauthorized();

            var platforms = (request?.Platforms ?? new List<string>())
                .Select(p => p?.Trim().ToLowerInvariant() ?? string.Empty).Distinct().ToList();
            if (platforms.Count == 0 || platforms.Any(p => !Platforms.IsValid(p) || !_publishAdapters.ContainsKey(p)))
                return Error(400, "invalid_platform", "Unknown platform.");

            var doc = await _store.GetAsync(contentId);
            if (doc == null) return Error(404, "content_not_found", "Content not found.");

            var data = doc.ToDictionary();
            if (!VersionApproval.IsLive(FirestoreApi.GetString(data, "status")))
                return Error(409, "content_not_live", "Only approved content can be published.");

            var providerId = FirestoreApi.GetString(data, "providerId");
            var providerDoc = await ProviderAsync(providerId);
            if (providerDoc == null) return Error(404, "provider_not_found", "Provider not found.");

            var provider = providerDoc.ToDictionary();
            var live = VersionApproval.ApprovedVersion(data);
            var results = new List<object>();

            foreach (var platform in platforms)
            {
                if (!PlatformAccess.IsSentTo(provider, platform))
                {
                    results.Add(new { platform, ok = false, error = "not_sent_to_platform" });
                    continue;
                }

                try
                {
                    var synced = await _publishAdapters[platform].PublishContentAsync(providerId, contentId, ct);

                    await _audit.LogAsync(actor, AuditActions.ContentPublishedToPlatform, providerId, contentId, null,
                        new Dictionary<string, object> { ["platform"] = platform, ["version"] = live, ["synced"] = synced });

                    results.Add(new { platform, ok = true, version = live, synced });
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "[Review] Publishing {ContentId} to {Platform} failed.", contentId, platform);
                    results.Add(new { platform, ok = false, error = "publish_failed" });
                }
            }

            return Ok(new { liveVersion = live, results });
        }

        /// <summary>Live pieces whose changes wait for an admin decision.</summary>
        [HttpGet("approval-queue")]
        public async Task<IActionResult> ApprovalQueue()
        {
            var snapshot = await _firestore.Collection(AiCollections.Content)
                .WhereEqualTo($"{VersionApproval.RequestField}.state", ApprovalStates.Requested)
                .Limit(50)
                .GetSnapshotAsync();

            var names = new Dictionary<string, string>();
            var rows = new List<Dictionary<string, object?>>();

            foreach (var doc in snapshot.Documents)
            {
                var data = doc.ToDictionary();
                var providerId = FirestoreApi.GetString(data, "providerId");

                if (!names.TryGetValue(providerId, out var name))
                {
                    var provider = await ProviderAsync(providerId);
                    name = provider == null ? string.Empty : FirestoreApi.GetString(provider.ToDictionary(), "name");
                    names[providerId] = name;
                }

                var request = data.TryGetValue(VersionApproval.RequestField, out var raw) && raw is IDictionary<string, object> map
                    ? FirestoreApi.Convert(new Dictionary<string, object>(map))
                    : null;

                rows.Add(new Dictionary<string, object?>
                {
                    ["id"] = doc.Id, ["providerId"] = providerId, ["providerName"] = name,
                    ["type"] = FirestoreApi.GetString(data, "type"), ["title"] = FirestoreApi.GetString(data, "title"),
                    ["status"] = FirestoreApi.GetString(data, "status"),
                    ["liveVersion"] = VersionApproval.ApprovedVersion(data), ["requestedVersion"] = VersionApproval.RequestedVersion(data),
                    ["request"] = request
                });
            }

            return Ok(rows.OrderByDescending(r => (r["request"] as Dictionary<string, object?>)?.GetValueOrDefault("requestedAt")?.ToString()).ToList());
        }

        [HttpGet("review-queue")]
        public async Task<IActionResult> Queue()
        {
            var snapshot = await _firestore.Collection(AiCollections.Content)
                .WhereEqualTo("status", ContentStatus.PendingAdminReview)
                .Limit(50)
                .GetSnapshotAsync();

            var names = new Dictionary<string, string>();
            var rows = new List<Dictionary<string, object?>>();

            foreach (var doc in snapshot.Documents)
            {
                var row = FirestoreApi.ToApi(doc, "blocks", "bodyHtml", "data", "sources", "quality", "notes");
                var providerId = row.GetValueOrDefault("providerId")?.ToString() ?? string.Empty;

                if (!names.TryGetValue(providerId, out var name))
                {
                    var provider = await ProviderAsync(providerId);
                    name = provider == null ? string.Empty : FirestoreApi.GetString(provider.ToDictionary(), "name");
                    names[providerId] = name;
                }

                row["providerName"] = name;
                rows.Add(row);
            }

            return Ok(rows.OrderByDescending(r => r.GetValueOrDefault("updatedAt")?.ToString()).ToList());
        }

        private async Task<IActionResult> Guard(Func<Task<IActionResult>> action)
        {
            try
            {
                return await action();
            }
            catch (ContentGenerationException ex)
            {
                return ex.Code switch
                {
                    "content_not_found" => Error(404, ex.Code, "Content not found."),
                    "invalid_transition" => Error(409, ex.Code, "This step is not possible in the current status."),
                    "comment_required" => Error(400, ex.Code, "Please write a comment."),
                    "no_pending_approval" => Error(409, ex.Code, "There are no pending changes to decide on."),
                    "note_required" => Error(400, ex.Code, "Please add a short reason."),
                    "invalid_decision" => Error(400, ex.Code, "Unknown decision."),
                    _ => Error(400, ex.Code, "The request is not valid.")
                };
            }
        }
    }
}
