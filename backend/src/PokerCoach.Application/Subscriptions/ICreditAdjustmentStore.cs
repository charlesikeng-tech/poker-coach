using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

public sealed record CreditAdjustmentView(Guid Id, int Amount, string Reason, Guid AdjustedBy, DateTimeOffset AdjustedAt);

public interface ICreditAdjustmentStore
{
    Task SaveAsync(CreditAdjustment adjustment, CancellationToken cancellationToken);

    Task<IReadOnlyList<CreditAdjustmentView>> ListByUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Net sum of all manual adjustments for this user (positive = extra credits).</summary>
    Task<int> BalanceAsync(Guid userId, CancellationToken cancellationToken);
}
