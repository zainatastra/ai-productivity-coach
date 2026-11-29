namespace AiProductivityCoach.Api.AiPublishing.Domain
{
    /// <summary>Roles used inside the shared AI Publishing Engine.</summary>
    public static class AiRoles
    {
        public const string Admin = "admin";
        public const string CompanyPublisher = "company_publisher";
        public const string System = "system";
    }

    /// <summary>The two platforms served by the shared engine. Each keeps its own login.</summary>
    public static class Platforms
    {
        public const string EyEric = "eyeric";
        public const string Midrange = "midrange";

        public static readonly string[] All = { EyEric, Midrange };

        public static bool IsValid(string? value) =>
            !string.IsNullOrWhiteSpace(value) &&
            All.Contains(value.Trim().ToLowerInvariant());
    }

    public static class ProviderStatus
    {
        public const string Created = "created";
        public const string Archived = "archived";
    }

    public static class SourceStatus
    {
        public const string Pending = "pending";
        public const string Checking = "checking";
        public const string Available = "available";
        public const string Unavailable = "unavailable";
    }

    public static class SourceTypes
    {
        public const string Homepage = "homepage";
        public const string Other = "other";

        public static readonly string[] All =
        {
            "homepage", "product", "documentation", "support", "press",
            "case_study", "event", "article", "tutorial", "partner", "other"
        };

        public static string Normalize(string? value)
        {
            var candidate = value?.Trim().ToLowerInvariant() ?? string.Empty;
            return All.Contains(candidate) ? candidate : Other;
        }
    }

    public static class JobTypes
    {
        public const string SourceCheck = "source.check";
        public const string Research = "research";
        public const string Generate = "content.generate";
        public const string GenerateMedia = "media.generate";
        public const string Revise = "content.revise";
    }

    public static class JobStatus
    {
        public const string Queued = "queued";
        public const string Researching = "researching";
        public const string Indexing = "indexing";
        public const string Planning = "planning";
        public const string Generating = "generating";
        public const string GeneratingMedia = "generating_media";
        public const string Completed = "completed";
        public const string PartiallyCompleted = "partially_completed";
        public const string Failed = "failed";
        public const string Cancelled = "cancelled";

        public static readonly string[] Active =
        {
            Researching, Indexing, Planning, Generating, GeneratingMedia
        };

        public static readonly string[] Terminal =
        {
            Completed, PartiallyCompleted, Failed, Cancelled
        };

        public static bool IsActive(string? s) => s != null && Active.Contains(s);
        public static bool IsTerminal(string? s) => s != null && Terminal.Contains(s);
        public static bool IsRunnable(string? s) => s == Queued || IsActive(s);
    }

    public static class AuditActions
    {
        public const string ProviderCreated = "PROVIDER_CREATED";
        public const string ProviderUpdated = "PROVIDER_UPDATED";
        public const string ProviderArchived = "PROVIDER_ARCHIVED";
        public const string ProviderRestored = "PROVIDER_RESTORED";
        public const string ProviderDeleted = "PROVIDER_DELETED";
        public const string ProviderProfileEdited = "PROVIDER_PROFILE_EDITED";
        public const string ProviderLogoCandidatesRefreshed = "PROVIDER_LOGO_CANDIDATES_REFRESHED";
        public const string ProviderLogoSelected = "PROVIDER_LOGO_SELECTED";
        public const string ProviderLogoRemoved = "PROVIDER_LOGO_REMOVED";
        public const string ProviderHeaderGenerated = "PROVIDER_HEADER_GENERATED";
        public const string ProviderHeaderRemoved = "PROVIDER_HEADER_REMOVED";
        public const string ProviderPreviewLinkCreated = "PROVIDER_PREVIEW_LINK_CREATED";
        public const string ProviderPreviewLinkRevoked = "PROVIDER_PREVIEW_LINK_REVOKED";
        public const string ProviderSentToPlatform = "PROVIDER_SENT_TO_PLATFORM";
        public const string SourceAdded = "SOURCE_ADDED";
        public const string SourceRemoved = "SOURCE_REMOVED";
        public const string SourceCrawlStarted = "SOURCE_CRAWL_STARTED";
        public const string SourceCrawlCompleted = "SOURCE_CRAWL_COMPLETED";
        public const string SourceCrawlFailed = "SOURCE_CRAWL_FAILED";
        public const string JobCreated = "JOB_CREATED";
        public const string JobCancelled = "JOB_CANCELLED";
        public const string JobRetried = "JOB_RETRIED";
        public const string ResearchStarted = "RESEARCH_STARTED";
        public const string ResearchCompleted = "RESEARCH_COMPLETED";
        public const string ResearchFailed = "RESEARCH_FAILED";
        public const string KnowledgeUpdated = "KNOWLEDGE_BASE_UPDATED";
        public const string ContentPlanGenerated = "CONTENT_PLAN_GENERATED";
        public const string ContentPlanUpdated = "CONTENT_PLAN_UPDATED";
        public const string ContentPlanApproved = "CONTENT_PLAN_APPROVED";
        public const string ContentGenerationStarted = "CONTENT_GENERATION_STARTED";
        public const string ContentGenerated = "CONTENT_GENERATED";
        public const string ContentGenerationFailed = "CONTENT_GENERATION_FAILED";
        public const string ContentDeleted = "CONTENT_DELETED";
        public const string ContentEdited = "CONTENT_EDITED";
        public const string ContentRevisionStarted = "CONTENT_REVISION_STARTED";
        public const string ContentRevised = "CONTENT_REVISED";
        public const string ContentRevisionFailed = "CONTENT_REVISION_FAILED";
        public const string ContentVersionRestored = "CONTENT_VERSION_RESTORED";
        public const string InvitationCreated = "INVITATION_CREATED";
        public const string InvitationEmailSent = "INVITATION_EMAIL_SENT";
        public const string InvitationRevoked = "INVITATION_REVOKED";
        public const string InvitationAccepted = "INVITATION_ACCEPTED";
        public const string MemberRemoved = "MEMBER_REMOVED";
        public const string ContentSentToCompany = "CONTENT_SENT_TO_COMPANY";
        public const string ContentSubmittedByCompany = "CONTENT_SUBMITTED_BY_COMPANY";
        public const string ContentDecision = "CONTENT_DECISION";
        public const string ContentCommented = "CONTENT_COMMENTED";
        public const string ApprovalRequested = "CONTENT_APPROVAL_REQUESTED";
        public const string ApprovalDecided = "CONTENT_APPROVAL_DECIDED";
        public const string ContentPublishedToPlatform = "CONTENT_PUBLISHED_TO_PLATFORM";
        public const string BookingCreated = "BOOKING_CREATED";
        public const string ClaimDecided = "CLAIM_DECIDED";
        public const string PricingChanged = "PRICING_CHANGED";
        public const string AdminRoleGranted = "ADMIN_ROLE_GRANTED";
        public const string CompanyAccessAdded = "COMPANY_ACCESS_ADDED";
        public const string ContentPlatformsChanged = "CONTENT_PLATFORMS_CHANGED";
        public const string PreviewLinksRevoked = "PREVIEW_LINKS_REVOKED";
        public const string EmailTemplateSaved = "EMAIL_TEMPLATE_SAVED";
        public const string EmailTemplateReset = "EMAIL_TEMPLATE_RESET";
        public const string EmailSenderChanged = "EMAIL_SENDER_CHANGED";
        public const string EmailDomainAdded = "EMAIL_DOMAIN_ADDED";
        public const string EmailDomainVerifyRequested = "EMAIL_DOMAIN_VERIFY_REQUESTED";
        public const string CompanyRevisionRequested = "COMPANY_REVISION_REQUESTED";
        public const string MediaGenerationStarted = "MEDIA_GENERATION_STARTED";
        public const string MediaGenerated = "MEDIA_GENERATED";
        public const string MediaGenerationFailed = "MEDIA_GENERATION_FAILED";
        public const string MediaDeleted = "MEDIA_DELETED";
        public const string MediaCoverChanged = "MEDIA_COVER_CHANGED";
    }

    public static class AiCollections
    {
        public const string Providers = "ai_providers";
        public const string Sources = "sources";
        public const string Jobs = "ai_jobs";
        public const string Notifications = "ai_notifications";
        public const string AuditLogs = "ai_audit_logs";
        public const string Runs = "ai_runs";
        public const string Pages = "pages";
        public const string Chunks = "knowledge_chunks";
        public const string ContentPlan = "content_plan";
        public const string Content = "ai_content";
        public const string ContentVersions = "versions";
        public const string ContentMedia = "media";
        public const string ContentComments = "comments";
        public const string ContentStatusLog = "status_log";
        public const string Invitations = "ai_invitations";
        public const string Members = "ai_provider_members";
        public const string Bookings = "ai_bookings";
    }
}
