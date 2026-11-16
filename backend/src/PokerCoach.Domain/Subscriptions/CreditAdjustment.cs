namespace PokerCoach.Domain.Subscriptions;

/// <summary>
/// A manual credit adjustment by an administrator (ADR-0015): support gestures, compensations, tests.
/// Append-only: adjustments are never modified or deleted.
/// </summary>
public sealed class CreditAdjustment
{
    private CreditAdjustment() { }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    /// <summary>Positive: credits given. Negative: credits removed.</summary>
    public int Amount { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid AdjustedBy { get; private set; }
    public DateTimeOffset AdjustedAt { get; private set; }

    public const int ReasonMaxLength = 200;

    public static CreditAdjustment Create(Guid userId, int amount, string reason, Guid adminId, DateTimeOffset now)
    {
        if (amount == 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must not be zero.");
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmed = reason.Trim();
        return new CreditAdjustment
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            Amount = amount,
            Reason = trimmed.Length > ReasonMaxLength ? trimmed[..ReasonMaxLength] : trimmed,
            AdjustedBy = adminId,
            AdjustedAt = now,
        };
    }
}
