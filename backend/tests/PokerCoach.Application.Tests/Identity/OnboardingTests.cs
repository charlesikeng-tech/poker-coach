using PokerCoach.Domain.Identity;

namespace PokerCoach.Application.Tests.Identity;

public sealed class OnboardingTests
{
    private static User CreateUser() =>
        User.Register("Player", "p@test.com", "en", DateTimeOffset.UtcNow);

    [Fact]
    public void NewUser_HasNoCompletedSteps()
    {
        var user = CreateUser();

        Assert.Empty(user.CompletedSteps());
        Assert.Equal(0, user.OnboardingMask);
        Assert.False(user.OnboardingDismissed);
    }

    [Fact]
    public void CompleteStep_SetsFlag()
    {
        var user = CreateUser();

        var changed = user.CompleteOnboardingStep(OnboardingStep.ImportHands);

        Assert.True(changed);
        Assert.True(user.HasCompletedStep(OnboardingStep.ImportHands));
        Assert.False(user.HasCompletedStep(OnboardingStep.ViewLeaks));
        Assert.Single(user.CompletedSteps());
    }

    [Fact]
    public void CompleteStep_Twice_ReturnsFalse()
    {
        var user = CreateUser();
        user.CompleteOnboardingStep(OnboardingStep.ViewLeaks);

        var second = user.CompleteOnboardingStep(OnboardingStep.ViewLeaks);

        Assert.False(second);
    }

    [Fact]
    public void CompleteMultipleSteps_AccumulatesMask()
    {
        var user = CreateUser();

        user.CompleteOnboardingStep(OnboardingStep.ImportHands);
        user.CompleteOnboardingStep(OnboardingStep.GetCoaching);
        user.CompleteOnboardingStep(OnboardingStep.CheckOpponent);

        Assert.Equal(3, user.CompletedSteps().Count);
        Assert.Equal(
            (int)OnboardingStep.ImportHands | (int)OnboardingStep.GetCoaching | (int)OnboardingStep.CheckOpponent,
            user.OnboardingMask);
    }

    [Fact]
    public void CompleteStep_AfterDismiss_ReturnsFalse()
    {
        var user = CreateUser();
        user.DismissOnboarding();

        var changed = user.CompleteOnboardingStep(OnboardingStep.TryDrill);

        Assert.False(changed);
        Assert.Empty(user.CompletedSteps());
    }

    [Fact]
    public void DismissOnboarding_SetsFlag()
    {
        var user = CreateUser();
        user.CompleteOnboardingStep(OnboardingStep.ImportHands);

        user.DismissOnboarding();

        Assert.True(user.OnboardingDismissed);
        // Completed steps are preserved even after dismiss (data integrity).
        Assert.Single(user.CompletedSteps());
    }

    [Fact]
    public void AllOnboardingSteps_ContainsFiveEntries()
    {
        Assert.Equal(5, User.AllOnboardingSteps.Count);
    }

    [Theory]
    [InlineData(OnboardingStep.ImportHands)]
    [InlineData(OnboardingStep.ViewLeaks)]
    [InlineData(OnboardingStep.GetCoaching)]
    [InlineData(OnboardingStep.TryDrill)]
    [InlineData(OnboardingStep.CheckOpponent)]
    public void EachStep_IsPowerOfTwo(OnboardingStep step)
    {
        var value = (int)step;
        Assert.True(value > 0 && (value & (value - 1)) == 0, $"{step} = {value} is not a power of 2");
    }
}
