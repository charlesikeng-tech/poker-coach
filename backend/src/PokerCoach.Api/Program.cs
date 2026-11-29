using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using PokerCoach.Api.Account;
using PokerCoach.Api.Achievements;
using PokerCoach.Api.Admin;
using PokerCoach.Api.Analytics;
using PokerCoach.Application.Notifications;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Bankroll;
using PokerCoach.Api.Billing;
using PokerCoach.Api.CoachAccess;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Api.Hands;
using PokerCoach.Api.Leaderboard;
using PokerCoach.Api.Hud;
using PokerCoach.Api.Health;
using PokerCoach.Api.Hosting;
using PokerCoach.Api.Import;
using PokerCoach.Api.Leaks;
using PokerCoach.Api.Opponents;
using PokerCoach.Api.Poker;
using PokerCoach.Api.Progress;
using PokerCoach.Api.Ranges;
using PokerCoach.Api.Statistics;
using PokerCoach.Api.Tournaments;
using PokerCoach.Api.Public;
using PokerCoach.Api.Training;
using PokerCoach.Application.Bankroll;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Leaderboard;
using PokerCoach.Application.Hands;
using PokerCoach.Application.Identity;
using PokerCoach.Application.Import;
using PokerCoach.Application.Opponents;
using PokerCoach.Application.Leaks;
using PokerCoach.Application.Poker;
using PokerCoach.Application.Progress;
using PokerCoach.Application.Ranges;
using PokerCoach.Application.Statistics;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Application.Achievements;
using PokerCoach.Application.Tournaments;
using PokerCoach.Application.Training;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PokerCoach.HandHistories;
using PokerCoach.HandHistories.Betclic;
using PokerCoach.HandHistories.Pmu;
using PokerCoach.HandHistories.PokerStars;
using PokerCoach.HandHistories.Unibet;
using PokerCoach.HandHistories.Winamax;
using PokerCoach.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseSentry(o =>
{
    o.Dsn ??= "";
    o.TracesSampleRate = 0.1;
    o.SendDefaultPii = false;
});

// OpenTelemetry: traces + metrics exported to Grafana Cloud via OTLP.
// Configured via standard OTEL_* environment variables (endpoint, headers, service name).
var otelEndpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
if (!string.IsNullOrEmpty(otelEndpoint))
{
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(r => r.AddService(
            serviceName: Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME") ?? "nutsiq-api",
            serviceVersion: typeof(Program).Assembly.GetName().Version?.ToString()))
        .WithTracing(t => t
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSource("Npgsql")
            .AddOtlpExporter())
        .WithMetrics(m => m
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation()
            .AddMeter("Npgsql")
            .AddOtlpExporter());
}

builder.Services.AddOpenApi();
// Enums travel as camelCase strings ("pending", "winamax"): readable and stable when members are added.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddApiProblemDetails();
builder.Services.AddApiAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ExternalSignInService>();
builder.Services.AddScoped<LocalAccountService>();
builder.Services.AddOptions<TurnstileOptions>()
    .BindConfiguration(TurnstileOptions.SectionName);
builder.Services.AddHttpClient(nameof(TurnstileService));
builder.Services.AddScoped(sp =>
    new TurnstileService(
        sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(TurnstileService)),
        sp.GetRequiredService<IOptions<TurnstileOptions>>().Value));
builder.Services.AddOptions<AppOptions>()
    .BindConfiguration(AppOptions.SectionName)
    .Validate(
        o => builder.Environment.IsDevelopment() || o.PublicUrl is { IsAbsoluteUri: true },
        "App:PublicUrl (the web app's public address) is required outside Development: emailed links use it.")
    .ValidateOnStart();

// Sign-in, sign-up and recovery: 10 requests a minute per client address (behind the proxy, the forwarded
// address). Password guessing is also capped per account (lockout).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(LocalAccountEndpoints.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    // AI coaching endpoints: 20 requests a minute per authenticated user. The credit system already prevents
    // abuse, but rate limiting adds a first line of defence against runaway clients and credential theft.
    options.AddPolicy(CoachingEndpoints.AiRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(AuthenticationSetup.UserIdClaim)?.Value
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddScoped<CoachInvitationService>();
builder.Services.AddScoped<CoachDashboardService>();
builder.Services.AddScoped<UserProfileService>();
builder.Services.AddScoped<AccountDataService>();

builder.Services.AddOptions<ImportOptions>()
    .BindConfiguration(ImportOptions.SectionName)
    .Validate(
        o => o.MaxFileBytes > 0 && o.MaxFilesPerUpload > 0 && o.MaxUploadBytes > 0 && o.MaxExpandedBytes > 0 && o.MaxProcessingAttempts > 0,
        "Import limits must be positive.")
    .ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<ImportOptions>>().Value);
builder.Services.AddSingleton<IHandHistoryProvider, WinamaxHandHistoryProvider>();
builder.Services.AddSingleton<IHandHistoryProvider, PokerStarsHandHistoryProvider>();
builder.Services.AddSingleton<IHandHistoryProvider, BetclicHandHistoryProvider>();
builder.Services.AddSingleton<IHandHistoryProvider, PmuHandHistoryProvider>();
builder.Services.AddSingleton<IHandHistoryProvider, UnibetHandHistoryProvider>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<ImportProcessor>();
builder.Services.AddScoped<PokerAccountService>();
builder.Services.AddScoped<TournamentListService>();
builder.Services.AddScoped<TournamentDetailService>();
builder.Services.AddScoped<ScoutingService>();
builder.Services.AddScoped<AchievementSnapshotService>();
builder.Services.AddScoped<HandReplayService>();
builder.Services.AddScoped<RangeService>();
builder.Services.AddScoped<DefenceRangeService>();
builder.Services.AddScoped<VsThreeBetRangeService>();
builder.Services.AddScoped<CustomRangeService>();
builder.Services.AddScoped<OpeningTrainingService>();
builder.Services.AddScoped<SizingTrainingService>();
builder.Services.AddScoped<CbetTrainingService>();
builder.Services.AddScoped<PostflopBarrelTrainingService>();
// Thread-safe shared generator: drills only need variety, not cryptographic randomness.
builder.Services.AddSingleton(Random.Shared);
builder.Services.AddScoped<BankrollService>();
builder.Services.AddScoped<ProgressService>();
builder.Services.AddScoped<PerformanceService>();
builder.Services.AddScoped<HandFactsBackfill>();
builder.Services.AddScoped<OpponentStatsBackfill>();
builder.Services.AddScoped<OpponentService>();
builder.Services.AddScoped<CoverageBackfill>();
builder.Services.AddScoped<EntryAttributionBackfill>();
builder.Services.AddScoped<ReferenceService>();
builder.Services.AddScoped<StatisticsService>();
builder.Services.AddScoped<AllInLuckService>();
builder.Services.AddScoped<CashPerformanceService>();
builder.Services.AddScoped<CashSessionService>();
builder.Services.AddScoped<TiltAnalysisService>();
builder.Services.AddScoped<SpinSessionService>();
builder.Services.AddScoped<SpinPerformanceService>();
builder.Services.AddScoped<ILeakService, LeakService>();
builder.Services.AddOptions<CoachingOptions>()
    .BindConfiguration(CoachingOptions.SectionName)
    .Validate(o => o.MonthlyBudgetUsd >= 0 && o.DailyExplanationsPerUser >= 0 && o.ExampleHands is > 0 and <= 10, "Invalid coaching limits.")
    .ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<CoachingOptions>>().Value);
builder.Services.AddOptions<PlanOptions>()
    .BindConfiguration(PlanOptions.SectionName)
    .Validate(
        o => o.Starter.HistoryDays > 0 && new[] { o.Starter, o.Pro, o.Elite }.All(l => l.MonthlyCredits >= 0 && l.HistoryDays is null or > 0),
        "Invalid plan limits.")
    .ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<PlanOptions>>().Value);
builder.Services.AddOptions<AdminOptions>().BindConfiguration(AdminOptions.SectionName);
builder.Services.AddOptions<CleanupOptions>().BindConfiguration(CleanupOptions.SectionName);
builder.Services.AddHostedService<UnconfirmedAccountCleanupService>();
builder.Services.AddScoped<WeeklyNotificationService>();
builder.Services.AddScoped<WeeklySummaryService>();
builder.Services.AddHostedService<WeeklyNotificationBackgroundService>();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<AdminOptions>>().Value);
builder.Services.AddScoped<PlanAccess>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<FeatureFlagService>();
builder.Services.AddScoped<BannerService>();
builder.Services.AddScoped<InvitationService>();
builder.Services.AddScoped<SubscriptionService>();
builder.Services.AddScoped<AiUsageGuard>();
builder.Services.AddScoped<LeakCoachService>();
builder.Services.AddScoped<TournamentDebriefService>();
builder.Services.AddScoped<CashSessionDebriefService>();
builder.Services.AddScoped<SpinSessionDebriefService>();
builder.Services.AddScoped<WeekReviewService>();
builder.Services.AddScoped<BankrollCoachService>();
builder.Services.AddScoped<MonthlyReportService>();
builder.Services.AddScoped<TournamentSelectionService>();
builder.Services.AddScoped<StrategyPlanService>();
builder.Services.AddScoped<PhaseStrategyService>();
builder.Services.AddScoped<PlayerProfileService>();
builder.Services.AddScoped<OpponentCoachService>();
builder.Services.AddScoped<TournamentReviewService>();
builder.Services.AddScoped<HandCommentaryService>();
builder.Services.AddScoped<CoachingQaService>();
builder.Services.AddScoped<LeaderboardService>();
builder.Services.AddSingleton<FeatureUsageTracker>();

// Behind the platform's TLS-terminating proxy, ASPNETCORE_FORWARDEDHEADERS_ENABLED=true makes the app see
// the original scheme (Secure cookies, Google redirect URI) and client address (ADR-0011).
builder.Services.AddCors(options =>
{
    options.AddPolicy(PublicStatsEndpoints.CorsPolicyName, policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().WithMethods("GET"));
});
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

var app = builder.Build();

if (args is ["migrate"])
{
    await app.MigrateDatabaseAsync();
    return;
}

app.UseExceptionHandler();
app.UseSentryTracing();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseSecurityHeaders();
var servesWebApp = app.UseWebApp();

app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();

// The fallback authorization policy also applies to requests matching no endpoint: answer 404, not 401.
// Placed after UseAuthentication on purpose: the Google callback (/signin-google) has no endpoint and is
// handled by the authentication middleware itself.
app.Use(async (context, next) =>
{
    if (context.GetEndpoint() is null)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next(context);
});

app.UseAuthorization();
app.UseMiddleware<ImpersonationReadOnlyMiddleware>();
app.UseFeatureUsageTracking();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.MapHealthEndpoints();
app.MapAuthEndpoints();
app.MapHudAuthEndpoints();
app.MapHudEndpoints();
app.MapLocalAccountEndpoints();
app.MapAccountEndpoints();
app.MapImportEndpoints();
app.MapPokerAccountEndpoints();
app.MapTournamentEndpoints();
app.MapTournamentReviewEndpoints();
app.MapHandEndpoints();
app.MapBookmarkEndpoints();
app.MapStatisticsEndpoints();
app.MapCashPerformanceEndpoints();
app.MapCashSessionEndpoints();
app.MapSpinSessionEndpoints();
app.MapRangeEndpoints();
app.MapTrainingEndpoints();
app.MapSizingEndpoints();
app.MapBankrollEndpoints();
app.MapProgressEndpoints();
app.MapLeakEndpoints();
app.MapReferenceEndpoints();
app.MapCoachAccessEndpoints();
app.MapCoachDashboardEndpoints();
app.MapCoachingEndpoints();
app.MapCoachingQaEndpoints();
app.MapLeaderboardEndpoints();
app.MapBillingEndpoints();
app.MapAdminEndpoints();
app.MapOpponentEndpoints();
app.MapIcmEndpoints();
app.MapBubbleFactorEndpoints();
app.MapEquityEndpoints();
app.MapVarianceEndpoints();
app.MapCbetEndpoints();
app.MapPostflopEndpoints();
app.MapAchievementEndpoints();
app.MapPublicStatsEndpoints();
if (servesWebApp)
{
    app.MapWebAppFallback();
}

await app.RunAsync();

// Exposes the entry point to WebApplicationFactory in tests.
public partial class Program;
