using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Subscriptions;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Billing;

internal sealed class AdminUserStore(PokerCoachDbContext db) : IAdminUserStore
{
    public async Task<AdminUserPage> SearchUsersAsync(
        string? query,
        Plan? plan,
        bool? banned,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var users = db.Set<User>().AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query))
        {
            var q = query.Trim().ToLower();
            users = users.Where(u =>
                (u.Email != null && u.Email.ToLower().Contains(q))
                || u.DisplayName.ToLower().Contains(q));
        }

        if (banned == true)
        {
            users = users.Where(u => u.Status == UserStatus.Banned);
        }
        else if (banned == false)
        {
            users = users.Where(u => u.Status == UserStatus.Active);
        }

        var totalCount = await users.CountAsync(cancellationToken);

        var items = await users
            .OrderByDescending(u => u.LastLoginAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.DisplayName,
                u.Email,
                u.CreatedAt,
                u.LastLoginAt,
                u.Status,
            })
            .ToListAsync(cancellationToken);

        // Batch-load subscriptions and grants for the page of users (N+1 avoidance).
        var userIds = items.Select(i => i.Id).ToList();

        var subscriptions = await db.Set<Subscription>().AsNoTracking()
            .Where(s => userIds.Contains(s.UserId) && s.Status != null)
            .ToDictionaryAsync(s => s.UserId, cancellationToken);

        var grants = await db.Set<ProGrant>().AsNoTracking()
            .Where(g => userIds.Contains(g.UserId))
            .ToDictionaryAsync(g => g.UserId, cancellationToken);

        var summaries = items.Select(u =>
        {
            var (resolvedPlan, source) = ResolvePlan(u.Id, subscriptions, grants);
            return new AdminUserSummary(
                u.Id,
                u.DisplayName,
                u.Email,
                resolvedPlan,
                source,
                u.CreatedAt,
                u.LastLoginAt,
                u.Status == UserStatus.Banned);
        }).ToList();

        // Plan filter applied in memory on the bounded page (plan-filtering is rare in admin search).
        IReadOnlyList<AdminUserSummary> filtered = plan is not null
            ? summaries.Where(s => s.Plan == plan).ToList()
            : summaries;

        return new AdminUserPage(filtered, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<AdminUserSummary>> ListAllUsersAsync(CancellationToken cancellationToken)
    {
        var items = await db.Set<User>().AsNoTracking()
            .OrderByDescending(u => u.LastLoginAt)
            .Take(50_000)
            .Select(u => new { u.Id, u.DisplayName, u.Email, u.CreatedAt, u.LastLoginAt, u.Status })
            .ToListAsync(cancellationToken);

        // Load all subscriptions and grants in bulk to avoid a large IN-clause.
        var subscriptions = await db.Set<Subscription>().AsNoTracking()
            .Where(s => s.Status != null)
            .ToDictionaryAsync(s => s.UserId, cancellationToken);

        var grants = await db.Set<ProGrant>().AsNoTracking()
            .ToDictionaryAsync(g => g.UserId, cancellationToken);

        return items.Select(u =>
        {
            var (resolvedPlan, source) = ResolvePlan(u.Id, subscriptions, grants);
            return new AdminUserSummary(
                u.Id,
                u.DisplayName,
                u.Email,
                resolvedPlan,
                source,
                u.CreatedAt,
                u.LastLoginAt,
                u.Status == UserStatus.Banned);
        }).ToList();
    }

    public async Task<AdminUserSummary?> FindUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.DisplayName, u.Email, u.CreatedAt, u.LastLoginAt, u.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null) return null;

        var subscription = await db.Set<Subscription>().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId && s.Status != null, cancellationToken);

        var grant = await db.Set<ProGrant>().AsNoTracking()
            .FirstOrDefaultAsync(g => g.UserId == userId, cancellationToken);

        var subs = subscription is not null
            ? new Dictionary<Guid, Subscription> { [userId] = subscription }
            : new Dictionary<Guid, Subscription>();

        var gs = grant is not null
            ? new Dictionary<Guid, ProGrant> { [userId] = grant }
            : new Dictionary<Guid, ProGrant>();

        var (resolvedPlan, source) = ResolvePlan(userId, subs, gs);

        return new AdminUserSummary(
            user.Id,
            user.DisplayName,
            user.Email,
            resolvedPlan,
            source,
            user.CreatedAt,
            user.LastLoginAt,
            user.Status == UserStatus.Banned);
    }

    /// <summary>
    /// Lightweight plan resolution without admin-status check (admins get Ultimate via PlanAccess at request time).
    /// </summary>
    private static (Plan Plan, PlanSource Source) ResolvePlan(
        Guid userId,
        IReadOnlyDictionary<Guid, Subscription> subscriptions,
        IReadOnlyDictionary<Guid, ProGrant> grants)
    {
        var paid = subscriptions.TryGetValue(userId, out var sub) ? sub.Plan : Plan.Starter;
        var granted = grants.TryGetValue(userId, out var g) && g.Plan > paid ? g.Plan : Plan.Starter;

        if (granted > paid)
            return (granted, PlanSource.Grant);
        if (paid > Plan.Starter)
            return (paid, PlanSource.Subscription);
        return (Plan.Starter, PlanSource.Starter);
    }
}
