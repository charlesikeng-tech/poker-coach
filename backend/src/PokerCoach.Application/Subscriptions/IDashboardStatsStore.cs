using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

public sealed record DashboardStats(
    int DailyActiveUsers,
    int WeeklyActiveUsers,
    int MonthlyActiveUsers,
    int TotalUsers,
    int SignupsLast30Days,
    int ChurnedLast30Days,
    decimal AiSpendThisMonthUsd,
    int CreditsConsumedThisMonth,
    int ActiveSubscriptions,
    IReadOnlyDictionary<Plan, int> SubscribersByPlan,
    DateTimeOffset GeneratedAt);

public interface IDashboardStatsStore
{
    Task<DashboardStats> GetAsync(CancellationToken cancellationToken);
}
