namespace PokerCoach.Domain.Subscriptions;

/// <summary>A named toggle that can be enabled globally or per user.</summary>
public sealed class FeatureFlag
{
    private FeatureFlag() { }

    public string Name { get; private set; } = string.Empty;
    public bool EnabledGlobally { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public const int NameMaxLength = 64;
    public const int DescriptionMaxLength = 200;

    public static FeatureFlag Create(string name, string description, bool enabled, DateTimeOffset now) => new()
    {
        Name = name.Trim().ToLowerInvariant(),
        EnabledGlobally = enabled,
        Description = description.Trim(),
        CreatedAt = now,
        UpdatedAt = now,
    };

    public void Update(string description, bool enabled, DateTimeOffset now)
    {
        Description = description.Trim();
        EnabledGlobally = enabled;
        UpdatedAt = now;
    }
}

/// <summary>Per-user override for a feature flag.</summary>
public sealed class FeatureFlagOverride
{
    private FeatureFlagOverride() { }

    public string FlagName { get; private set; } = string.Empty;
    public Guid UserId { get; private set; }
    public bool Enabled { get; private set; }
    public DateTimeOffset SetAt { get; private set; }

    public static FeatureFlagOverride Create(string flagName, Guid userId, bool enabled, DateTimeOffset now) => new()
    {
        FlagName = flagName,
        UserId = userId,
        Enabled = enabled,
        SetAt = now,
    };

    public void SetEnabled(bool enabled, DateTimeOffset now)
    {
        Enabled = enabled;
        SetAt = now;
    }
}
