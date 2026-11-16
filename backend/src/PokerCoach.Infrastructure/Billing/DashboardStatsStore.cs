using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Subscriptions;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Platform;

namespace PokerCoach.Infrastructure.Billing;

internal sealed class DashboardStatsStore(
    PokerCoachDbContext db,
    IAiUsageLedger aiLedger,
    IMemoryCache cache,
    TimeProvider time) : IDashboardStatsStore
{
    private const string CacheKey = "admin:dashboard-stats";

    public async Task<DashboardStats> GetAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out DashboardStats? cached) && cached is not null)
            return cached;

        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var sevenDaysAgo = today.AddDays(-7);
        var thirtyDaysAgo = today.AddDays(-30);
        var thirtyDaysAgoUtc = now.AddDays(-30);

        // Active users from feature_usage table
        var usageQuery = db.Set<FeatureUsageRecord>();
        var dau = await usageQuery.Where(u => u.Day == today).Select(u => u.UserId).Distinct().CountAsync(cancellationToken);
        var wau = await usageQuery.Where(u => u.Day >= sevenDaysAgo).Select(u => u.UserId).Distinct().CountAsync(cancellationToken);
        var mau = await usageQuery.Where(u => u.Day >= thirtyDaysAgo).Select(u => u.UserId).Distinct().CountAsync(cancellationToken);

        // Users
        var users = db.Set<User>();
        var totalUsers = await users.CountAsync(cancellationToken);
        var signups = await users.CountAsync(u => u.CreatedAt >= thirtyDaysAgoUtc, cancellationToken);

        // Subscriptions
        var subs = db.Set<Subscription>();
        var churned = await subs.CountAsync(s => s.Status == SubscriptionStatus.Canceled && s.SyncedAt >= thirtyDaysAgoUtc, cancellationToken);

        // Active subscriptions by plan
        var activeSubs = await subs
            .Where(s => s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing || s.Status == SubscriptionStatus.PastDue)
            .GroupBy(s => s.Tier)
            .Select(g => new { Plan = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var activeCount = activeSubs.Sum(x => x.Count);
        IReadOnlyDictionary<Plan, int> byPlan = activeSubs
            .Where(x => x.Plan.HasValue)
            .ToDictionary(x => x.Plan!.Value, x => x.Count);

        // AI usage this month
        var monthStart = new DateTimeOffset(now.UtcDateTime.Year, now.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var aiReport = await aiLedger.ReportAsync(monthStart, 0, cancellationToken);

        var stats = new DashboardStats(
            dau, wau, mau, totalUsers, signups, churned,
            aiReport.SpendUsd, aiReport.Tasks.Sum(t => t.Credits),
            activeCount, byPlan, now);

        cache.Set(CacheKey, stats, TimeSpan.FromMinutes(5));
        return stats;
    }
}
