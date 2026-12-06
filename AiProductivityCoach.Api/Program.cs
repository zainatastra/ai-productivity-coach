using Microsoft.AspNetCore.HttpOverrides;
using AiProductivityCoach.Api.AiPublishing.Review;
using AiProductivityCoach.Api.AiPublishing.Media;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;
using AiProductivityCoach.Api.Auth;
using AiProductivityCoach.Api.Services;
using AiProductivityCoach.Api.AiPublishing.Ai;
using AiProductivityCoach.Api.AiPublishing.Content;
using AiProductivityCoach.Api.AiPublishing.Jobs;
using AiProductivityCoach.Api.AiPublishing.Knowledge;
using AiProductivityCoach.Api.AiPublishing.Security;
using AiProductivityCoach.Api.AiPublishing.Services;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// 🔥 CONFIGURATION
// ==========================================

builder.Configuration
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

// ==========================================
// 🔑 OPENAI KEY
// ==========================================

var openAiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? builder.Configuration["OpenAI:ApiKey"];

if (string.IsNullOrWhiteSpace(openAiKey))
{
    throw new InvalidOperationException(
        "OpenAI API key is not configured. " +
        "Set the OPENAI_API_KEY environment variable or OpenAI:ApiKey in appsettings."
    );
}

builder.Configuration["OpenAI:ApiKey"] = openAiKey;

// ==========================================
// 🔥 CORE SERVICES
// ==========================================

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// ==========================================
// 🌍 CORS
// ==========================================

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>()
    ?? new[]
    {
        "http://localhost:3000",
        "https://localhost:3000",
        "https://ai-productivity-coach-zeta.vercel.app"
    };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// ==========================================
// 🔐 FIREBASE CREDENTIAL RESOLUTION
// Priority: ENV var → local firebase-key.json (dev only)
// ==========================================

var firebaseJson = Environment.GetEnvironmentVariable("FIREBASE_CREDENTIALS");

if (string.IsNullOrWhiteSpace(firebaseJson))
{
    if (builder.Environment.IsDevelopment())
    {
        // ✅ Local dev: load from file inside Firebase/ folder
        var localKeyPath = Path.Combine(
            Directory.GetCurrentDirectory(),
            "Firebase",
            "firebase-key.json"
        );

        if (File.Exists(localKeyPath))
        {
            firebaseJson = File.ReadAllText(localKeyPath);
            Console.WriteLine("[Firebase] Loaded credentials from local firebase-key.json");
        }
        else
        {
            throw new InvalidOperationException(
                $"[Firebase] Running in Development but no credentials found. " +
                $"Set FIREBASE_CREDENTIALS env var OR place firebase-key.json at: {localKeyPath}"
            );
        }
    }
    else
    {
        // ❌ Production/Staging must always use env var — never ship key files
        throw new InvalidOperationException(
            "[Firebase] FIREBASE_CREDENTIALS environment variable is required in non-development environments. " +
            "Set it in your hosting provider (Render, Railway, etc.) as a secret environment variable."
        );
    }
}

// ==========================================
// 🔐 FIREBASE INITIALIZATION
// ==========================================

GoogleCredential credential;

try
{
    credential = GoogleCredential
        .FromJson(firebaseJson)
        .CreateScoped("https://www.googleapis.com/auth/cloud-platform");
}
catch (Exception ex)
{
    throw new InvalidOperationException(
        "[Firebase] Failed to parse Firebase credentials JSON. Ensure it is a valid service account key.", ex
    );
}

if (FirebaseApp.DefaultInstance == null)
{
    FirebaseApp.Create(new AppOptions
    {
        Credential = credential
    });

    Console.WriteLine("[Firebase] FirebaseApp initialized.");
}

// ==========================================
// 🗄 FIRESTORE  (✅ FIX: explicit generic type)
// ==========================================

var firestoreProjectId = builder.Configuration["Firebase:ProjectId"]
    ?? "ai-productivity-coach-d40b7";


builder.Services.AddSingleton<FirestoreDb>(_ =>
    new FirestoreDbBuilder
    {
        ProjectId = firestoreProjectId,
        Credential = credential
    }.Build()
);

Console.WriteLine($"[Firestore] Registered in DI (Project = {firestoreProjectId})");

// ==========================================
// 🖼 PROVIDER MEDIA STORAGE
// Physical files live in Vercel Blob.
// ASP.NET remains authoritative for ownership,
// workflow, Firestore metadata and cleanup requests.
// ==========================================

builder.Services.AddHttpClient<ProviderMediaStorage>();
builder.Services.AddHttpClient();

var vercelMediaBaseUrl = Environment.GetEnvironmentVariable("VERCEL_MEDIA_BASE_URL")
    ?? builder.Configuration["VercelMedia:FrontendBaseUrl"]
    ?? string.Empty;

Console.WriteLine(
    string.IsNullOrWhiteSpace(vercelMediaBaseUrl)
        ? "[Storage] Vercel Blob bridge registered; VERCEL_MEDIA_BASE_URL is not configured yet."
        : $"[Storage] Vercel Blob bridge registered (Frontend = {vercelMediaBaseUrl})"
);

if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VERCEL_MEDIA_INTERNAL_SECRET")) &&
    string.IsNullOrWhiteSpace(builder.Configuration["VercelMedia:InternalSecret"]))
    Console.WriteLine("[Storage] ⚠️ VercelMedia:InternalSecret is not set - media uploads and AI images will not work.");

// ==========================================
// 🤖 AI PUBLISHING ENGINE (shared by EY ERIC + MIDRANGE)
// Background jobs, audit trail, notifications, safe source fetching.
// ==========================================

builder.Services.AddSingleton<SafeHttpFetcher>();
builder.Services.AddSingleton<AiAuditService>();
builder.Services.AddSingleton<AiNotificationService>();
builder.Services.AddSingleton<AiJobSignal>();
builder.Services.AddSingleton<AiJobService>();
builder.Services.AddSingleton<OpenAiClient>();
builder.Services.AddSingleton<AiRunService>();
builder.Services.AddSingleton<IAiRunRecorder>(sp => sp.GetRequiredService<AiRunService>());
builder.Services.AddSingleton<KnowledgeStore>();
builder.Services.AddSingleton<KnowledgeSearchService>();
builder.Services.AddSingleton<ClaudeLlmClient>();
builder.Services.AddSingleton<OpenAiLlmClient>();
builder.Services.AddSingleton<ILlmClient, LlmRouter>();
builder.Services.AddSingleton<ContentStore>();
builder.Services.AddSingleton<ContentPlanService>();
builder.Services.AddSingleton<DocumentWriter>();
builder.Services.AddSingleton<ContentGenerationService>();
builder.Services.AddSingleton<ContentRevisionService>();
builder.Services.AddSingleton<IAiJobHandler, RevisionJobHandler>();
builder.Services.AddSingleton<MediaStore>();
builder.Services.AddSingleton<IImageClient, OpenAiImageClient>();
builder.Services.AddHttpClient<GeneratedMediaStorage>();
builder.Services.AddSingleton<MediaGenerationService>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Media.WhitepaperDiagramService>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Pdf.ContentPdfBuilder>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Review.ResendDomainService>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Booking.PricingStore>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Booking.BookingStore>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Claims.ClaimStore>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Analytics.StatsStore>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Analytics.PerformanceService>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Analytics.ReportDelivery>();
builder.Services.AddHostedService<AiProductivityCoach.Api.AiPublishing.Analytics.MonthlyReportWorker>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Preview.MidrangePreviewService>();
builder.Services.AddSingleton<ProfileMediaService>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Profile.ProfilePreviewService>();
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Acquisition.ICompanyPublishAdapter, AiProductivityCoach.Api.AiPublishing.Acquisition.EyEricCompanyAdapter>();

var midrangeOptions = builder.Configuration.GetSection("Midrange").Get<AiProductivityCoach.Api.AiPublishing.Acquisition.MidrangeOptions>()
    ?? new AiProductivityCoach.Api.AiPublishing.Acquisition.MidrangeOptions();
builder.Services.AddSingleton(midrangeOptions);
builder.Services.AddHttpClient(AiProductivityCoach.Api.AiPublishing.Acquisition.MidrangeOptions.HttpClientName, client =>
{
    if (!midrangeOptions.IsConfigured) return;

    client.BaseAddress = new Uri(midrangeOptions.SiteUrl);
    var basicAuth = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{midrangeOptions.BasicAuthUsername}:{midrangeOptions.BasicAuthPassword}"));
    client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", basicAuth);
    client.DefaultRequestHeaders.Add("X-API-Key", midrangeOptions.ApiKey);
});
builder.Services.AddSingleton<AiProductivityCoach.Api.AiPublishing.Acquisition.ICompanyPublishAdapter, AiProductivityCoach.Api.AiPublishing.Acquisition.MidrangeCompanyAdapter>();
builder.Services.AddSingleton<ProviderPurgeService>();
builder.Services.AddSingleton<ProviderCreationService>();
builder.Services.AddSingleton<InvitationService>();
builder.Services.AddSingleton<MembershipService>();
builder.Services.AddSingleton<ReviewStore>();
builder.Services.AddSingleton<EmailTemplateStore>();
builder.Services.AddSingleton<InvitationMailer>();
builder.Services.AddSingleton<IAiJobHandler, MediaJobHandler>();
builder.Services.AddSingleton<IAiJobHandler, GenerationJobHandler>();
builder.Services.AddSingleton<IAiJobHandler, SourceCheckJobHandler>();
builder.Services.AddSingleton<IAiJobHandler, ResearchJobHandler>();
builder.Services.AddHostedService<AiJobWorker>();

// ==========================================
// 🔐 AUTHENTICATION
// ==========================================

builder.Services
    .AddAuthentication("Firebase")
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, FirebaseAuthenticationHandler>("Firebase", null);

builder.Services.AddAuthorization(options =>
{
    // Central RBAC policies. Roles are supplied only by the trusted
    // FirebaseAuthenticationHandler after Firebase token verification.
    options.AddPolicy("AdminOnly", policy =>
        policy.RequireRole("admin"));

    options.AddPolicy("PublisherOnly", policy =>
        policy.RequireRole("publisher"));

    options.AddPolicy("PublisherOrAdmin", policy =>
        policy.RequireRole("publisher", "admin"));
});

// ==========================================
// 🚀 BUILD APP
// ==========================================

// The host (Render) puts a proxy in front of the API and appends the visitor's address to X-Forwarded-For.
// Reading it makes the per-address rate limits (password reset, invitations, claims, whitepaper form) apply
// per visitor instead of to the proxy as a whole. ForwardLimit 1 takes only the entry the proxy itself
// appended, so a client cannot choose its own address by sending the header.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

// ==========================================
// 🔧 MIDDLEWARE PIPELINE
// ==========================================

app.UseForwardedHeaders();

app.UseRouting();

app.UseCors("AllowFrontend");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Swagger only in non-production to avoid exposing API surface
if (!app.Environment.IsProduction())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/", () => Results.Ok(new
{
    status = "running",
    app = "AI Productivity Coach API",
    environment = app.Environment.EnvironmentName,
    timestamp = DateTime.UtcNow
}));

// Health check endpoint for Render / uptime monitors
app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow }));

// ==========================================
// 🧪 STARTUP DIAGNOSTICS (non-production only)
// ==========================================

if (!app.Environment.IsProduction())
{
    Console.WriteLine("===========================================");
    Console.WriteLine($"  Environment : {app.Environment.EnvironmentName}");
    Console.WriteLine($"  OpenAI Key  : {(string.IsNullOrEmpty(openAiKey) ? "❌ MISSING" : "✅ Loaded")}");
    Console.WriteLine($"  Firebase    : ✅ Loaded");
    Console.WriteLine($"  Firestore   : Project = {firestoreProjectId}");
    Console.WriteLine($"  Storage     : {(string.IsNullOrWhiteSpace(vercelMediaBaseUrl) ? "⚠️ Vercel media base URL not configured" : "✅ Vercel Blob")}");
    Console.WriteLine($"  CORS Origins: {string.Join(", ", allowedOrigins)}");
    Console.WriteLine("===========================================");
}

app.Run();