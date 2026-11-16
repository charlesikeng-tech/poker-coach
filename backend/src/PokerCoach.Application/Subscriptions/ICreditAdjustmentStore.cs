using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

public sealed record CreditAdjustmentView(Guid Id, int Amount, string Reason, Guid AdjustedBy, DateTimeOffset AdjustedAt);

/// <summary>Credit adjustment row enriched with the target user's email, for CSV export.</summary>
public sealed record CreditAdjustmentExportView(Guid Id, DateTimeOffset AdjustedAt, Guid UserId, string? UserEmail, int Amount, string Reason, Guid AdjustedBy);

public interface ICreditAdjustmentStore
{
    Task SaveAsync(CreditAdjustment adjustment, CancellationToken cancellationToken);

    Task<IReadOnlyList<CreditAdjustmentView>> ListByUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Net sum of all manual adjustments for this user (positive = extra credits).</summary>
    Task<int> BalanceAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>All adjustments across all users ordered by most recent first, capped at 50 000 rows, for CSV export.</summary>
    Task<IReadOnlyList<CreditAdjustmentExportView>> ListAllAsync(CancellationToken cancellationToken);
}
