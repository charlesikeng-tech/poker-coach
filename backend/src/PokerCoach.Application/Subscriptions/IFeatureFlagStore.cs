using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

public sealed record FeatureFlagView(string Name, bool EnabledGlobally, string Description, DateTimeOffset UpdatedAt, int OverrideCount);
public sealed record FeatureFlagOverrideView(string FlagName, Guid UserId, string? UserEmail, bool Enabled, DateTimeOffset SetAt);

public interface IFeatureFlagStore
{
    Task<IReadOnlyList<FeatureFlagView>> ListAsync(CancellationToken cancellationToken);
    Task<FeatureFlag?> FindAsync(string name, CancellationToken cancellationToken);
    Task SaveAsync(FeatureFlag flag, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<FeatureFlagOverrideView>> ListOverridesAsync(string flagName, CancellationToken cancellationToken);
    Task<FeatureFlagOverride?> FindOverrideAsync(string flagName, Guid userId, CancellationToken cancellationToken);
    Task SaveOverrideAsync(FeatureFlagOverride over, CancellationToken cancellationToken);
    Task<bool> DeleteOverrideAsync(string flagName, Guid userId, CancellationToken cancellationToken);

    /// <summary>Is the flag on for this user? Checks per-user override first, then global.</summary>
    Task<bool> IsEnabledAsync(string flagName, Guid userId, CancellationToken cancellationToken);
}
