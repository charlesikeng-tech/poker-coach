using System.Text.Json;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

/// <summary>
/// CRUD for broadcast banners with audit logging and public active-banner queries.
/// Callers of admin methods must already be verified as administrators.
/// </summary>
public sealed class BannerService(
    IBannerStore store,
    IAuditLogStore auditStore,
    TimeProvider time)
{
    public Task<IReadOnlyList<BannerView>> ListAllAsync(CancellationToken cancellationToken) =>
        store.ListAllAsync(cancellationToken);

    public async Task<BannerView> CreateAsync(
        Guid adminId,
        string title,
        string message,
        BannerVariant variant,
        Plan? targetPlan,
        bool isDismissable,
        DateTimeOffset startsAt,
        DateTimeOffset? expiresAt,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var banner = BroadcastBanner.Create(title, message, variant, targetPlan, isDismissable, startsAt, expiresAt, isActive, adminId, now);
        await store.SaveAsync(banner, cancellationToken);

        await AuditAsync(adminId, AdminAction.BannerCreated, null,
            JsonSerializer.Serialize(new { bannerId = banner.Id, title }), cancellationToken);

        var all = await store.ListAllAsync(cancellationToken);
        return all.First(b => b.Id == banner.Id);
    }

    public async Task<BannerView?> UpdateAsync(
        Guid adminId,
        Guid id,
        string title,
        string message,
        BannerVariant variant,
        Plan? targetPlan,
        bool isDismissable,
        DateTimeOffset startsAt,
        DateTimeOffset? expiresAt,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var banner = await store.FindAsync(id, cancellationToken);
        if (banner is null) return null;

        banner.Update(title, message, variant, targetPlan, isDismissable, startsAt, expiresAt, isActive, now);
        await store.SaveAsync(banner, cancellationToken);

        await AuditAsync(adminId, AdminAction.BannerUpdated, null,
            JsonSerializer.Serialize(new { bannerId = id, title }), cancellationToken);

        var all = await store.ListAllAsync(cancellationToken);
        return all.FirstOrDefault(b => b.Id == id);
    }

    public async Task<bool> DeleteAsync(Guid adminId, Guid id, CancellationToken cancellationToken)
    {
        if (!await store.DeleteAsync(id, cancellationToken)) return false;
        await AuditAsync(adminId, AdminAction.BannerDeleted, null,
            JsonSerializer.Serialize(new { bannerId = id }), cancellationToken);
        return true;
    }

    public Task<IReadOnlyList<BannerView>> ListActiveForUserAsync(
        Guid userId,
        Plan userPlan,
        CancellationToken cancellationToken) =>
        store.ListActiveAsync(userPlan, userId, cancellationToken);

    public Task DismissAsync(Guid userId, Guid bannerId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return store.DismissAsync(bannerId, userId, now, cancellationToken);
    }

    private Task AuditAsync(Guid adminId, AdminAction action, Guid? targetUserId, string? payload, CancellationToken cancellationToken)
    {
        var entry = AdminAuditEntry.Create(adminId, action, targetUserId, payload, time.GetUtcNow());
        return auditStore.AppendAsync(entry, cancellationToken);
    }
}
