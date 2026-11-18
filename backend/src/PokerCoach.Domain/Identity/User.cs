namespace PokerCoach.Domain.Identity;

/// <summary>
/// A Poker Coach account. <see cref="Id"/> is internal and immutable; external providers (Google today)
/// are linked through <see cref="ExternalIdentity"/> and the email is informational only, never a key.
/// </summary>
public sealed class User
{
    // For EF Core materialization.
    private User()
    {
    }

    private User(Guid id, string displayName, string? email, string preferredLanguage, DateTimeOffset now)
    {
        Id = id;
        DisplayName = displayName;
        Email = email;
        PreferredLanguage = preferredLanguage;
        CreatedAt = now;
        LastLoginAt = now;
        Status = UserStatus.Active;
    }

    public Guid Id { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string PreferredLanguage { get; private set; } = UserLanguages.Default;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastLoginAt { get; private set; }

    public UserStatus Status { get; private set; }

    public StakesLevel StakesLevel { get; private set; }

    /// <summary>Bitmask of completed <see cref="OnboardingStep"/> milestones.</summary>
    public int OnboardingMask { get; private set; }

    /// <summary>True when the user permanently dismissed the onboarding checklist.</summary>
    public bool OnboardingDismissed { get; private set; }

    /// <summary>True when the user wants to receive the weekly AI summary email (default: opted in).</summary>
    public bool EmailWeeklySummary { get; private set; } = true;

    /// <summary>
    /// Rotated on every sign-in. The cookie carries this value; a mismatch means someone else has
    /// signed in since — the session is rejected, which prevents account sharing.
    /// </summary>
    public Guid SessionSerial { get; private set; }

    public static User Register(string displayName, string? email, string preferredLanguage, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        EnsureSupported(preferredLanguage);
        return new User(Guid.CreateVersion7(), displayName.Trim(), email, preferredLanguage, now);
    }

    public void RotateSessionSerial() => SessionSerial = Guid.NewGuid();

    /// <summary>Keeps the email in sync with the provider; the display name stays the user's choice.</summary>
    public void RecordLogin(DateTimeOffset now, string? email)
    {
        LastLoginAt = now;
        if (!string.IsNullOrWhiteSpace(email))
        {
            Email = email;
        }
    }

    public const int MaxDisplayNameLength = 50;

    public void ChangeDisplayName(string displayName)
    {
        var trimmed = displayName?.Trim() ?? string.Empty;
        ArgumentException.ThrowIfNullOrEmpty(trimmed);
        if (trimmed.Length > MaxDisplayNameLength)
        {
            throw new ArgumentOutOfRangeException(nameof(displayName), $"Display name must be at most {MaxDisplayNameLength} characters.");
        }

        DisplayName = trimmed;
    }

    public void ChangePreferredLanguage(string language)
    {
        EnsureSupported(language);
        PreferredLanguage = language;
    }

    public void ChangeStakesLevel(StakesLevel level)
    {
        if (!Enum.IsDefined(level))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown stakes level.");
        }

        StakesLevel = level;
    }

    // ── Onboarding ────────────────────────────────────────────────────────

    public bool HasCompletedStep(OnboardingStep step) => (OnboardingMask & (int)step) != 0;

    /// <summary>Marks a step as completed. Returns true when the step was newly completed.</summary>
    public bool CompleteOnboardingStep(OnboardingStep step)
    {
        if (OnboardingDismissed || HasCompletedStep(step)) return false;
        OnboardingMask |= (int)step;
        return true;
    }

    public void DismissOnboarding() => OnboardingDismissed = true;

    public void SetEmailWeeklySummary(bool enabled) => EmailWeeklySummary = enabled;

    // ── Moderation ────────────────────────────────────────────────────────

    public bool IsBanned => Status == UserStatus.Banned;

    public void Ban()
    {
        if (Status == UserStatus.Banned) throw new InvalidOperationException("Already banned.");
        Status = UserStatus.Banned;
    }

    public void Unban()
    {
        if (Status != UserStatus.Banned) throw new InvalidOperationException("Not banned.");
        Status = UserStatus.Active;
    }

    /// <summary>All defined steps, for enumeration.</summary>
    public static readonly IReadOnlyList<OnboardingStep> AllOnboardingSteps =
        [OnboardingStep.ImportHands, OnboardingStep.ViewLeaks, OnboardingStep.GetCoaching, OnboardingStep.TryDrill, OnboardingStep.CheckOpponent];

    public IReadOnlyList<OnboardingStep> CompletedSteps() =>
        AllOnboardingSteps.Where(HasCompletedStep).ToList();

    private static void EnsureSupported(string language)
    {
        if (!UserLanguages.IsSupported(language))
        {
            throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language.");
        }
    }
}
