using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PokerCoach.Application.Analytics;
using PokerCoach.Application.Bankroll;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Hands;
using PokerCoach.Application.Identity;
using PokerCoach.Application.Leaderboard;
using PokerCoach.Application.Import;
using PokerCoach.Application.Notifications;
using PokerCoach.Application.Poker;
using PokerCoach.Application.Progress;
using PokerCoach.Application.Ranges;
using PokerCoach.Application.Statistics;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Application.Tournaments;
using PokerCoach.Application.Hud;
using PokerCoach.Application.Training;
using PokerCoach.Infrastructure.Bankroll;
using PokerCoach.Infrastructure.Billing;
using PokerCoach.Infrastructure.Coaching;
using PokerCoach.Infrastructure.Email;
using PokerCoach.Infrastructure.Hands;
using PokerCoach.Infrastructure.Leaderboard;
using PokerCoach.Infrastructure.Identity;
using PokerCoach.Application.Leaks;
using PokerCoach.Infrastructure.Leaks;
using PokerCoach.Infrastructure.Import;
using PokerCoach.Infrastructure.Notifications;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Platform;
using PokerCoach.Infrastructure.Poker;
using PokerCoach.Infrastructure.Progress;
using PokerCoach.Infrastructure.Ranges;
using PokerCoach.Application.Achievements;
using PokerCoach.Application.Opponents;
using PokerCoach.Application.Public;
using PokerCoach.Infrastructure.Achievements;
using PokerCoach.Infrastructure.Opponents;
using PokerCoach.Infrastructure.Public;
using PokerCoach.Infrastructure.Statistics;
using PokerCoach.Infrastructure.Tournaments;
using PokerCoach.Infrastructure.Training;

namespace PokerCoach.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Configure(o => o.ConnectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName) ?? string.Empty)
            .Validate(
                o => !string.IsNullOrWhiteSpace(o.ConnectionString),
                $"Missing connection string 'ConnectionStrings:{DatabaseOptions.ConnectionStringName}'. "
                + "Set it with `dotnet user-secrets` or the ConnectionStrings__PokerCoach environment variable.")
            .ValidateOnStart();

        // AddDbContextFactory registers both IDbContextFactory<T> (singleton, for parallel queries)
        // and T itself (scoped, for single-context callers). StatisticsReadStore uses the factory
        // so that independent queries can run with Task.WhenAll.
        services.AddDbContextFactory<PokerCoachDbContext>((sp, options) =>
        {
            var database = sp.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            options.UseNpgsql(database.ConnectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable(DatabaseOptions.MigrationsHistoryTable, "public");
                npgsql.EnableRetryOnFailure(maxRetryCount: 3);
            });
        });

        services.AddMemoryCache();

        services.AddScoped<IUserAccountStore, UserAccountStore>();
        services.AddScoped<IAccountDataStore, AccountDataStore>();
        services.AddScoped<ILocalAccountStore, LocalAccountStore>();
        services.AddScoped<IAccountCleanupStore, AccountCleanupStore>();
        services.AddScoped<ICoachInvitationStore, CoachInvitationStore>();
        services.AddScoped<ICoachBookmarkStore, CoachBookmarkStore>();
        services.AddScoped<IHudTokenStore, HudTokenStore>();
        services.AddScoped<IHudSyncStore, Hud.HudSyncStore>();
        services.AddScoped<IHudOpponentReader, Hud.HudOpponentReader>();
        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddScoped<IImportStore, ImportStore>();
        services.AddScoped<IPokerAccountStore, PokerAccountStore>();
        services.AddScoped<IHandReplayStore, HandReplayStore>();
        services.AddScoped<IHandBookmarkStore, HandBookmarkStore>();
        services.AddScoped<IOpponentStatsReader, OpponentStatsReader>();
        services.AddScoped<ITrainingStore, TrainingStore>();
        services.AddScoped<ISizingTrainingStore, SizingTrainingStore>();
        services.AddScoped<ICbetTrainingStore, CbetTrainingStore>();
        services.AddScoped<IPostflopTrainingStore, PostflopTrainingStore>();
        services.AddScoped<ILeaderboardReadStore, LeaderboardStore>();
        services.AddScoped<IBankrollStore, BankrollStore>();
        services.AddScoped<IWeeklyPlanStore, WeeklyPlanStore>();
        services.AddScoped<IWeeklyNotificationStore, WeeklyNotificationStore>();
        services.AddScoped<IWeeklySummaryStore, WeeklySummaryStore>();
        services.AddScoped<IActiveUserStore, ActiveUserStore>();
        services.AddScoped<TournamentReadStore>();
        services.AddScoped<ITournamentReadStore>(sp => sp.GetRequiredService<TournamentReadStore>());
        services.AddScoped<ITournamentDetailStore>(sp => sp.GetRequiredService<TournamentReadStore>());
        services.AddScoped<ITournamentDeleteStore, TournamentDeleteStore>();
        services.AddScoped<ICoverageStore, CoverageStore>();
        services.AddScoped<IEntryAttributionStore, EntryAttributionStore>();
        services.AddScoped<IHandFactsStore, HandFactsStore>();
        services.AddScoped<IOpponentStatsBackfillStore, OpponentStatsBackfillStore>();
        services.AddScoped<IOpponentStore, OpponentStore>();
        services.AddScoped<IScoutingStore, ScoutingStore>();
        services.AddScoped<IAchievementReadStore, AchievementReadStore>();
        services.AddScoped<StatisticsReadStore>();
        services.AddScoped<IStatisticsReadStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<IRangeReadStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<IAllInReadStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<IRealSpotStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<IPlayedSizingStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<ICashPerformanceReadStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<ICashSessionReadStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<ISpinSessionHandStore>(sp => sp.GetRequiredService<StatisticsReadStore>());
        services.AddScoped<ICoachingStore, CoachingStore>();
        services.AddScoped<ICoachingMemoryStore, CoachingMemoryStore>();
        services.AddScoped<IAiUsageLedger, AiUsageLedger>();
        services.AddScoped<ICoachingReportStore, CoachingReportStore>();
        services.AddScoped<IFeatureUsageStore, FeatureUsageStore>();
        services.AddScoped<ICustomRangeStore, CustomRangeStore>();
        services.AddScoped<IReferenceOverrideStore, ReferenceOverrideStore>();

        // No API key = coaching unavailable, not a startup failure (ADR-0008).
        services.AddOptions<AnthropicOptions>().BindConfiguration(AnthropicOptions.SectionName);
        services.AddHttpClient<ICoachingModel, AnthropicCoachingModel>(client => client.Timeout = TimeSpan.FromSeconds(90));
        services.AddSingleton<IPromptRegistry, PromptRegistry>();

        // Stripe (ADR-0014); without a secret key billing is off and every account has Pro.
        services.AddScoped<ISubscriptionStore, SubscriptionStore>();
        services.AddScoped<IAdminUserStore, AdminUserStore>();
        services.AddScoped<ICreditAdjustmentStore, CreditAdjustmentStore>();
        services.AddScoped<IAuditLogStore, AuditLogStore>();
        services.AddScoped<IFeatureFlagStore, FeatureFlagStore>();
        services.AddScoped<IBannerStore, BannerStore>();
        services.AddScoped<IDashboardStatsStore, DashboardStatsStore>();
        services.AddScoped<IPublicStatsStore, PublicStatsStore>();
        services.AddScoped<IInvitationStore, InvitationStore>();
        services.AddOptions<StripeOptions>().BindConfiguration(StripeOptions.SectionName);
        services.AddHttpClient<IBillingGateway, StripeBillingGateway>(client => client.Timeout = TimeSpan.FromSeconds(20));

        // Brevo when a key is configured; otherwise the log (links shown in Development only).
        services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.SectionName);
        if (!string.IsNullOrWhiteSpace(configuration[$"{EmailOptions.SectionName}:{nameof(EmailOptions.BrevoApiKey)}"]))
        {
            services.AddHttpClient<IEmailSender, BrevoEmailSender>(client => client.Timeout = TimeSpan.FromSeconds(15));
            services.AddHttpClient<IContactSync, BrevoContactSync>(client => client.Timeout = TimeSpan.FromSeconds(15));
        }
        else
        {
            services.AddSingleton<IEmailSender, LogEmailSender>();
            services.AddSingleton<IContactSync, LogContactSync>();
        }

        // Starts only when Import:WorkerEnabled is true (default); needs ImportProcessor and ImportOptions
        // registered by the host.
        services.AddHostedService<ImportWorker>();

        // Session cookie and anti-forgery keys survive restarts and are shared by every instance (ADR-0011).
        services.AddDataProtection().SetApplicationName("poker-coach");
        services.AddOptions<KeyManagementOptions>()
            .Configure<IServiceScopeFactory>((options, scopes) => options.XmlRepository = new DataProtectionKeyStore(scopes));

        services.AddHealthChecks()
            .AddDbContextCheck<PokerCoachDbContext>("database", tags: [HealthCheckTags.Ready]);

        return services;
    }
}
