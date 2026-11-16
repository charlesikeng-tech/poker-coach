namespace PokerCoach.Domain.Subscriptions;

public enum BannerVariant
{
    Info,
    Warning,
    Maintenance,
    Changelog,
}

/// <summary>A site-wide announcement displayed to users matching the target plan filter.</summary>
public sealed class BroadcastBanner
{
    public const int TitleMaxLength = 100;
    public const int MessageMaxLength = 500;

    public Guid Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public BannerVariant Variant { get; private set; }

    /// <summary>Null means the banner targets all users regardless of plan.</summary>
    public Plan? TargetPlan { get; private set; }
    public bool IsDismissable { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public bool IsActive { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private BroadcastBanner() { }

    public static BroadcastBanner Create(
        string title,
        string message,
        BannerVariant variant,
        Plan? targetPlan,
        bool isDismissable,
        DateTimeOffset startsAt,
        DateTimeOffset? expiresAt,
        bool isActive,
        Guid createdBy,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            Title = title,
            Message = message,
            Variant = variant,
            TargetPlan = targetPlan,
            IsDismissable = isDismissable,
            StartsAt = startsAt,
            ExpiresAt = expiresAt,
            IsActive = isActive,
            CreatedBy = createdBy,
            CreatedAt = now,
            UpdatedAt = now,
        };

    public void Update(
        string title,
        string message,
        BannerVariant variant,
        Plan? targetPlan,
        bool isDismissable,
        DateTimeOffset startsAt,
        DateTimeOffset? expiresAt,
        bool isActive,
        DateTimeOffset now)
    {
        Title = title;
        Message = message;
        Variant = variant;
        TargetPlan = targetPlan;
        IsDismissable = isDismissable;
        StartsAt = startsAt;
        ExpiresAt = expiresAt;
        IsActive = isActive;
        UpdatedAt = now;
    }
}

/// <summary>Records that a user dismissed a dismissable banner. Composite PK (BannerId, UserId).</summary>
public sealed class BannerDismissal
{
    public Guid BannerId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTimeOffset DismissedAt { get; private set; }

    private BannerDismissal() { }

    public static BannerDismissal Create(Guid bannerId, Guid userId, DateTimeOffset now) =>
        new() { BannerId = bannerId, UserId = userId, DismissedAt = now };
}
