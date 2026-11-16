using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

/// <summary>How administrators see a user in search results.</summary>
public sealed record AdminUserSummary(
    Guid UserId,
    string DisplayName,
    string? Email,
    Plan Plan,
    PlanSource PlanSource,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastLoginAt,
    bool IsBanned);

/// <summary>The full detail an administrator sees for one user.</summary>
public sealed record AdminUserDetail(
    Guid UserId,
    string DisplayName,
    string? Email,
    Plan Plan,
    PlanSource PlanSource,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastLoginAt,
    bool IsBanned,
    int CreditsUsedThisMonth,
    int MonthlyCredits,
    int PurchasedCreditsBalance,
    int ManualCreditsBalance,
    GrantView? Grant,
    SubscriberView? Subscription);

/// <summary>Paginated result for admin user search.</summary>
public sealed record AdminUserPage(IReadOnlyList<AdminUserSummary> Items, int Page, int PageSize, int TotalCount);

/// <summary>Persistence port for admin user queries. Read-only projections, no tracking.</summary>
public interface IAdminUserStore
{
    Task<AdminUserPage> SearchUsersAsync(string? query, Plan? plan, bool? banned, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Core user data for the detail view; null when the user does not exist.</summary>
    Task<AdminUserSummary?> FindUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>All users ordered by most recent login, capped at 50 000 rows, for CSV export.</summary>
    Task<IReadOnlyList<AdminUserSummary>> ListAllUsersAsync(CancellationToken cancellationToken);
}
