using System.Text.Json;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Identity;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

public enum GrantResult { Granted, UserNotFound, InvalidReason, InvalidPlan, EndInPast }

public enum CreditAdjustmentResult { Adjusted, UserNotFound, InvalidAmount, InvalidReason, WouldGoNegative }

public enum BanResult { Banned, UserNotFound, AlreadyBanned }

public enum UnbanResult { Unbanned, UserNotFound, NotBanned }

/// <summary>
/// What administrators do in the app (ADR-0015): offered Pro access, user management, credit adjustments,
/// and the list of subscribers. The caller checks <see cref="PlanAccess.IsAdminAsync"/> first.
/// </summary>
public sealed class AdminService(
    ISubscriptionStore store,
    ILocalAccountStore accounts,
    IAdminUserStore userStore,
    ICreditAdjustmentStore creditStore,
    IAuditLogStore auditStore,
    AiUsageGuard aiGuard,
    PlanAccess planAccess,
    TimeProvider time)
{
    /// <summary>Subscribers listed at most: enough for the product's size; Stripe has the full list.</summary>
    public const int MaxSubscribers = 500;

    // ── Existing methods ──────────────────────────────────────────────────

    public Task<IReadOnlyList<GrantView>> ListGrantsAsync(CancellationToken cancellationToken) =>
        store.ListGrantsAsync(cancellationToken);

    public Task<IReadOnlyList<SubscriberView>> ListSubscribersAsync(CancellationToken cancellationToken) =>
        store.ListSubscribersAsync(MaxSubscribers, cancellationToken);

    /// <param name="endsAt">Null: until revoked.</param>
    public async Task<GrantResult> GrantAsync(Guid adminId, string email, Plan plan, string reason, DateTimeOffset? endsAt, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return GrantResult.InvalidReason;
        }

        if (plan == Plan.Starter)
        {
            return GrantResult.InvalidPlan;
        }

        var now = time.GetUtcNow();
        if (endsAt is { } end && end <= now)
        {
            return GrantResult.EndInPast;
        }

        if (!EmailAddresses.IsValid(email)
            || await accounts.FindUserByEmailAsync(EmailAddresses.Normalize(email), cancellationToken) is not { } user)
        {
            return GrantResult.UserNotFound;
        }

        await store.SaveGrantAsync(ProGrant.Give(user.Id, plan, reason, endsAt, adminId, now), cancellationToken);
        await AuditAsync(adminId, AdminAction.GrantCreated, user.Id, JsonSerializer.Serialize(new { plan = plan.ToString(), reason, endsAt }), cancellationToken);
        return GrantResult.Granted;
    }

    public async Task<bool> RevokeAsync(Guid adminId, Guid userId, CancellationToken cancellationToken)
    {
        if (!await store.DeleteGrantAsync(userId, cancellationToken)) return false;
        await AuditAsync(adminId, AdminAction.GrantRevoked, userId, null, cancellationToken);
        return true;
    }

    // ── User management ───────────────────────────────────────────────────

    public Task<AdminUserPage> SearchUsersAsync(string? query, Plan? plan, bool? banned, int page, int pageSize, CancellationToken cancellationToken) =>
        userStore.SearchUsersAsync(query, plan, banned, page, pageSize, cancellationToken);

    public async Task<AdminUserDetail?> GetUserDetailAsync(Guid userId, CancellationToken cancellationToken)
    {
        var summary = await userStore.FindUserAsync(userId, cancellationToken);
        if (summary is null) return null;

        var access = await planAccess.GetAccessAsync(userId, cancellationToken);
        var creditsUsed = await aiGuard.CreditsUsedThisMonthAsync(userId, cancellationToken);
        var purchasedBalance = await aiGuard.PurchasedCreditsBalanceAsync(userId, cancellationToken);
        var manualBalance = await creditStore.BalanceAsync(userId, cancellationToken);
        var limits = planAccess.Limits.For(access.Plan);

        var grants = await store.ListGrantsAsync(cancellationToken);
        var grant = grants.FirstOrDefault(g => g.UserId == userId);

        var subscription = await store.FindByUserAsync(userId, cancellationToken);
        SubscriberView? subView = null;
        if (subscription is { Status: not null })
        {
            subView = new SubscriberView(
                subscription.UserId,
                summary.DisplayName,
                summary.Email,
                subscription.CustomerId,
                subscription.Status,
                subscription.Tier,
                subscription.Interval,
                subscription.CurrentPeriodEnd,
                subscription.CancelAtPeriodEnd);
        }

        return new AdminUserDetail(
            summary.UserId,
            summary.DisplayName,
            summary.Email,
            access.Plan,
            access.Source,
            summary.CreatedAt,
            summary.LastLoginAt,
            summary.IsBanned,
            creditsUsed,
            limits.MonthlyCredits,
            purchasedBalance,
            manualBalance,
            grant,
            subView);
    }

    // ── Credit management ─────────────────────────────────────────────────

    public async Task<CreditAdjustmentResult> AdjustCreditsAsync(Guid adminId, Guid userId, int amount, string reason, CancellationToken cancellationToken)
    {
        if (amount == 0) return CreditAdjustmentResult.InvalidAmount;
        if (string.IsNullOrWhiteSpace(reason)) return CreditAdjustmentResult.InvalidReason;

        var user = await accounts.FindUserAsync(userId, cancellationToken);
        if (user is null) return CreditAdjustmentResult.UserNotFound;

        if (amount < 0)
        {
            var currentBalance = await creditStore.BalanceAsync(userId, cancellationToken);
            if (currentBalance + amount < 0) return CreditAdjustmentResult.WouldGoNegative;
        }

        var now = time.GetUtcNow();
        var adjustment = CreditAdjustment.Create(userId, amount, reason, adminId, now);
        await creditStore.SaveAsync(adjustment, cancellationToken);
        await AuditAsync(adminId, AdminAction.CreditAdjusted, userId, JsonSerializer.Serialize(new { amount, reason }), cancellationToken);
        return CreditAdjustmentResult.Adjusted;
    }

    public Task<IReadOnlyList<CreditAdjustmentView>> ListCreditAdjustmentsAsync(Guid userId, CancellationToken cancellationToken) =>
        creditStore.ListByUserAsync(userId, cancellationToken);

    // ── Ban management ────────────────────────────────────────────────────

    public async Task<BanResult> BanUserAsync(Guid adminId, Guid userId, CancellationToken cancellationToken)
    {
        var user = await accounts.FindUserAsync(userId, cancellationToken);
        if (user is null) return BanResult.UserNotFound;
        if (user.IsBanned) return BanResult.AlreadyBanned;
        user.Ban();
        await accounts.SaveChangesAsync(cancellationToken);
        await AuditAsync(adminId, AdminAction.UserBanned, userId, null, cancellationToken);
        return BanResult.Banned;
    }

    public async Task<UnbanResult> UnbanUserAsync(Guid adminId, Guid userId, CancellationToken cancellationToken)
    {
        var user = await accounts.FindUserAsync(userId, cancellationToken);
        if (user is null) return UnbanResult.UserNotFound;
        if (!user.IsBanned) return UnbanResult.NotBanned;
        user.Unban();
        await accounts.SaveChangesAsync(cancellationToken);
        await AuditAsync(adminId, AdminAction.UserUnbanned, userId, null, cancellationToken);
        return UnbanResult.Unbanned;
    }

    // ── Audit ─────────────────────────────────────────────────────────────

    public Task<AuditLogPage> ListAuditLogAsync(int page, int pageSize, AdminAction? action, CancellationToken cancellationToken) =>
        auditStore.ListAsync(page, pageSize, action, cancellationToken);

    public Task AuditAsync(Guid adminId, AdminAction action, Guid? targetUserId, string? payload, CancellationToken cancellationToken)
    {
        var entry = AdminAuditEntry.Create(adminId, action, targetUserId, payload, time.GetUtcNow());
        return auditStore.AppendAsync(entry, cancellationToken);
    }
}
