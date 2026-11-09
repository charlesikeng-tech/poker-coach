using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Ranges;

public sealed class ReferenceHuStrategyTests
{
    private static readonly StackBand[] LimpBands = [StackBand.Deep, StackBand.Mid];

    [Theory]
    [InlineData(StakesLevel.Low, StackBand.Deep)]
    [InlineData(StakesLevel.Low, StackBand.Mid)]
    [InlineData(StakesLevel.Mid, StackBand.Deep)]
    [InlineData(StakesLevel.Mid, StackBand.Mid)]
    [InlineData(StakesLevel.High, StackBand.Deep)]
    [InlineData(StakesLevel.High, StackBand.Mid)]
    public void Every_limp_hand_is_in_the_corresponding_opening_range(StakesLevel stakes, StackBand band)
    {
        var limp = ReferenceHuStrategy.SbLimp(stakes, band);
        Assert.NotNull(limp);
        Assert.True(limp.Count > 0, $"Limp range for {stakes}/{band} is empty");

        var opening = ReferenceOpeningRanges.For(band, TableFormat.HeadsUp, PokerPosition.SmallBlind, stakesLevel: stakes);
        Assert.NotNull(opening);

        foreach (var hand in limp)
        {
            Assert.True(opening.Contains(hand),
                $"{hand} is in the {stakes}/{band} limp range but not in the opening range");
        }
    }

    [Theory]
    [InlineData(StakesLevel.Low)]
    [InlineData(StakesLevel.Mid)]
    [InlineData(StakesLevel.High)]
    public void No_limp_at_short_or_push_stacks(StakesLevel stakes)
    {
        Assert.Null(ReferenceHuStrategy.SbLimp(stakes, StackBand.Short));
        Assert.Null(ReferenceHuStrategy.SbLimp(stakes, StackBand.Push));
    }

    [Theory]
    [InlineData(StakesLevel.Low)]
    [InlineData(StakesLevel.Mid)]
    [InlineData(StakesLevel.High)]
    public void Deep_limp_range_is_wider_than_mid(StakesLevel stakes)
    {
        var deep = ReferenceHuStrategy.SbLimpShare(stakes, StackBand.Deep);
        var mid = ReferenceHuStrategy.SbLimpShare(stakes, StackBand.Mid);

        Assert.True(deep > mid,
            $"{stakes}: Deep limp ({deep:P1}) should be wider than Mid limp ({mid:P1})");
    }

    [Fact]
    public void Low_stakes_limp_is_wider_than_high_stakes()
    {
        foreach (var band in LimpBands)
        {
            var low = ReferenceHuStrategy.SbLimpShare(StakesLevel.Low, band);
            var high = ReferenceHuStrategy.SbLimpShare(StakesLevel.High, band);

            Assert.True(low >= high,
                $"{band}: Low limp ({low:P1}) should be >= High limp ({high:P1})");
        }
    }

    [Fact]
    public void Bb_raise_vs_limp_exists_for_deep_and_mid()
    {
        var deep = ReferenceHuStrategy.BbRaiseVsLimp(StackBand.Deep);
        var mid = ReferenceHuStrategy.BbRaiseVsLimp(StackBand.Mid);

        Assert.NotNull(deep);
        Assert.NotNull(mid);
        Assert.True(deep.Count > mid.Count,
            $"Deep BB raise-vs-limp ({deep.Count}) should be wider than Mid ({mid.Count})");
    }

    [Fact]
    public void No_bb_raise_vs_limp_at_short_stacks()
    {
        Assert.Null(ReferenceHuStrategy.BbRaiseVsLimp(StackBand.Short));
        Assert.Null(ReferenceHuStrategy.BbRaiseVsLimp(StackBand.Push));
    }

    [Theory]
    [InlineData(StakesLevel.Low, StackBand.Deep)]
    [InlineData(StakesLevel.Mid, StackBand.Deep)]
    [InlineData(StakesLevel.High, StackBand.Mid)]
    public void Sb_limp_fact_contains_notation_and_share(StakesLevel stakes, StackBand band)
    {
        var fact = ReferenceHuStrategy.SbLimpFact(stakes, band);
        Assert.NotNull(fact);
        Assert.Contains("HU SB limp range", fact);
        Assert.Contains("% of hands", fact);
        Assert.Contains("Raise the rest", fact);
    }

    [Theory]
    [InlineData(StackBand.Deep)]
    [InlineData(StackBand.Mid)]
    public void Bb_vs_limp_fact_contains_raise_notation(StackBand band)
    {
        var fact = ReferenceHuStrategy.BbVsLimpFact(band);
        Assert.NotNull(fact);
        Assert.Contains("BB raise for value", fact);
        Assert.Contains("Check the rest", fact);
    }
}
