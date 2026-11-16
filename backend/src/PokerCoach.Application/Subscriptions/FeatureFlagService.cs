using System.Text.Json;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

/// <summary>
/// CRUD for feature flags with audit logging. Caller must already be verified as an administrator.
/// </summary>
public sealed class FeatureFlagService(
    IFeatureFlagStore store,
    IAuditLogStore auditStore,
    TimeProvider time)
{
    public Task<IReadOnlyList<FeatureFlagView>> ListAsync(CancellationToken cancellationToken) =>
        store.ListAsync(cancellationToken);

    public async Task<(FeatureFlagView Flag, bool Created)> UpsertAsync(
        Guid adminId,
        string name,
        string description,
        bool enabled,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var existing = await store.FindAsync(name, cancellationToken);
        var created = existing is null;

        if (created)
        {
            var newFlag = FeatureFlag.Create(name, description, enabled, now);
            await store.SaveAsync(newFlag, cancellationToken);
        }
        else
        {
            existing!.Update(description, enabled, now);
            await store.SaveAsync(existing, cancellationToken);
        }

        await AuditAsync(adminId, created ? AdminAction.FlagCreated : AdminAction.FlagUpdated, null,
            JsonSerializer.Serialize(new { name }), cancellationToken);

        // Fetch the view after save so OverrideCount is fresh from the database.
        var flags = await store.ListAsync(cancellationToken);
        var view = flags.First(f => f.Name == name);
        return (view, created);
    }

    public async Task<bool> DeleteAsync(Guid adminId, string name, CancellationToken cancellationToken)
    {
        if (!await store.DeleteAsync(name, cancellationToken)) return false;
        await AuditAsync(adminId, AdminAction.FlagDeleted, null,
            JsonSerializer.Serialize(new { name }), cancellationToken);
        return true;
    }

    public Task<IReadOnlyList<FeatureFlagOverrideView>> ListOverridesAsync(
        string flagName,
        CancellationToken cancellationToken) =>
        store.ListOverridesAsync(flagName, cancellationToken);

    public async Task SetOverrideAsync(
        Guid adminId,
        string flagName,
        Guid userId,
        bool enabled,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var existing = await store.FindOverrideAsync(flagName, userId, cancellationToken);

        if (existing is null)
        {
            var over = FeatureFlagOverride.Create(flagName, userId, enabled, now);
            await store.SaveOverrideAsync(over, cancellationToken);
        }
        else
        {
            existing.SetEnabled(enabled, now);
            await store.SaveOverrideAsync(existing, cancellationToken);
        }

        await AuditAsync(adminId, AdminAction.FlagOverrideSet, userId,
            JsonSerializer.Serialize(new { flagName, enabled }), cancellationToken);
    }

    public async Task<bool> RemoveOverrideAsync(
        Guid adminId,
        string flagName,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!await store.DeleteOverrideAsync(flagName, userId, cancellationToken)) return false;
        await AuditAsync(adminId, AdminAction.FlagOverrideRemoved, userId,
            JsonSerializer.Serialize(new { flagName }), cancellationToken);
        return true;
    }

    private Task AuditAsync(Guid adminId, AdminAction action, Guid? targetUserId, string? payload, CancellationToken cancellationToken)
    {
        var entry = AdminAuditEntry.Create(adminId, action, targetUserId, payload, time.GetUtcNow());
        return auditStore.AppendAsync(entry, cancellationToken);
    }
}
