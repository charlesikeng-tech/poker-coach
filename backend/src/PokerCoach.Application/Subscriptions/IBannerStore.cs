using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

public sealed record BannerView(
    Guid Id,
    string Title,
    string Message,
    BannerVariant Variant,
    Plan? TargetPlan,
    bool IsDismissable,
    DateTimeOffset StartsAt,
    DateTimeOffset? ExpiresAt,
    bool IsActive,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public interface IBannerStore
{
    Task<IReadOnlyList<BannerView>> ListAllAsync(CancellationToken cancellationToken);
    Task<BroadcastBanner?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task SaveAsync(BroadcastBanner banner, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Returns active, non-expired banners visible to <paramref name="userPlan"/>, excluding those already dismissed by <paramref name="userId"/>.</summary>
    Task<IReadOnlyList<BannerView>> ListActiveAsync(Plan userPlan, Guid userId, CancellationToken cancellationToken);

    Task DismissAsync(Guid bannerId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
