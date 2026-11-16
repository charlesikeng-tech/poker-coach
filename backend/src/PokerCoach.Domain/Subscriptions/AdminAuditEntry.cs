namespace PokerCoach.Domain.Subscriptions;

/// <summary>Actions tracked in the admin audit log.</summary>
public enum AdminAction
{
    GrantCreated = 1,
    GrantRevoked = 2,
    InvitationSent = 3,
    InvitationDeleted = 4,
    CreditAdjusted = 5,
    UserBanned = 6,
    UserUnbanned = 7,
    ImpersonationStarted = 8,
    ImpersonationStopped = 9,
    FlagCreated = 10,
    FlagUpdated = 11,
    FlagDeleted = 12,
    FlagOverrideSet = 13,
    FlagOverrideRemoved = 14,
    BannerCreated = 15,
    BannerUpdated = 16,
    BannerDeleted = 17,
}

/// <summary>
/// An immutable record of an administrator action. Append-only: entries are never modified or deleted.
/// </summary>
public sealed class AdminAuditEntry
{
    private AdminAuditEntry() { }

    public Guid Id { get; private set; }
    public Guid AdminUserId { get; private set; }
    public AdminAction Action { get; private set; }
    public Guid? TargetUserId { get; private set; }
    /// <summary>Contextual details serialized as JSON (plan granted, credit amount, reason…).</summary>
    public string? Payload { get; private set; }
    public DateTimeOffset Timestamp { get; private set; }

    public const int PayloadMaxLength = 2000;

    public static AdminAuditEntry Create(Guid adminUserId, AdminAction action, Guid? targetUserId, string? payload, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            AdminUserId = adminUserId,
            Action = action,
            TargetUserId = targetUserId,
            Payload = payload is { Length: > PayloadMaxLength } ? payload[..PayloadMaxLength] : payload,
            Timestamp = now,
        };
}
