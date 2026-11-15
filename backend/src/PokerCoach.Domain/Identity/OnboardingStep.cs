namespace PokerCoach.Domain.Identity;

/// <summary>
/// Onboarding milestones. Persisted as a bitmask on <see cref="User.OnboardingMask"/>: never renumber.
/// </summary>
[Flags]
public enum OnboardingStep
{
    ImportHands = 1,
    ViewLeaks = 2,
    GetCoaching = 4,
    TryDrill = 8,
    CheckOpponent = 16,
}
