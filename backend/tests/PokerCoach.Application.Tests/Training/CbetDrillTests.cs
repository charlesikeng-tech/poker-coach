using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Tests.Training;

public sealed class CbetDrillTests
{
    [Fact]
    public void Deal_returns_a_valid_spot()
    {
        var spot = CbetDrill.Deal(new Random(1), TableFormat.SixMax);

        Assert.NotNull(spot);
        Assert.Equal(TableFormat.SixMax, spot.Format);
        Assert.Equal(3, spot.Flop.Count);
        Assert.NotEqual(spot.First, spot.Second);
        // Flop cards don't overlap hero's cards.
        Assert.DoesNotContain(spot.First, spot.Flop);
        Assert.DoesNotContain(spot.Second, spot.Flop);
        // All 5 cards are distinct.
        var allCards = new[] { spot.First, spot.Second }.Concat(spot.Flop).ToList();
        Assert.Equal(5, allCards.Distinct().Count());
    }

    [Fact]
    public void Spot_texture_matches_classified_flop()
    {
        var spot = CbetDrill.Deal(new Random(42), TableFormat.SixMax);

        var texture = BoardClassifier.Classify(spot.Flop.ToArray().AsSpan());
        Assert.Equal(texture, spot.Texture);
    }

    [Fact]
    public void Same_seed_same_spot()
    {
        var a = CbetDrill.Deal(new Random(7), TableFormat.SixMax);
        var b = CbetDrill.Deal(new Random(7), TableFormat.SixMax);

        Assert.Equal(a.HeroPosition, b.HeroPosition);
        Assert.Equal(a.CallerPosition, b.CallerPosition);
        Assert.Equal(a.Hand, b.Hand);
        Assert.Equal(a.First, b.First);
        Assert.Equal(a.Flop, b.Flop);
        Assert.Equal(a.Expected, b.Expected);
    }

    [Fact]
    public void IsCorrect_matches_expected_decision()
    {
        var spot = CbetDrill.Deal(new Random(1), TableFormat.SixMax);

        Assert.True(CbetDrill.IsCorrect(spot, spot.Expected));
        var wrong = spot.Expected == CbetDecision.Bet ? CbetDecision.Check : CbetDecision.Bet;
        Assert.False(CbetDrill.IsCorrect(spot, wrong));
    }

    [Fact]
    public void Caller_is_behind_or_in_the_blinds()
    {
        // Run many deals and verify caller is always after hero in preflop order.
        var rng = new Random(42);
        var all6Max = new[]
        {
            PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff,
            PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind,
        };

        for (var i = 0; i < 100; i++)
        {
            var spot = CbetDrill.Deal(rng, TableFormat.SixMax);
            var heroIdx = Array.IndexOf(all6Max, spot.HeroPosition);
            var callerIdx = Array.IndexOf(all6Max, spot.CallerPosition);
            Assert.True(callerIdx > heroIdx,
                $"Caller {spot.CallerPosition} should act after hero {spot.HeroPosition}");
        }
    }

    [Fact]
    public void Both_decisions_appear_over_many_deals()
    {
        var rng = new Random(42);
        var decisions = new HashSet<CbetDecision>();

        for (var i = 0; i < 200; i++)
        {
            decisions.Add(CbetDrill.Deal(rng, TableFormat.SixMax).Expected);
        }

        Assert.Contains(CbetDecision.Bet, decisions);
        Assert.Contains(CbetDecision.Check, decisions);
    }

    [Fact]
    public void Reference_frequencies_are_in_valid_range()
    {
        foreach (var texture in Enum.GetValues<BoardTexture>())
        {
            foreach (var ip in new[] { true, false })
            {
                var (freq, size) = ReferenceCbetRanges.For(texture, ip);
                Assert.InRange(freq, 0m, 1m);
                Assert.True(Enum.IsDefined(size));
            }
        }
    }

    [Fact]
    public void Ip_frequency_is_at_least_oop_frequency()
    {
        foreach (var texture in Enum.GetValues<BoardTexture>())
        {
            var (oopFreq, _) = ReferenceCbetRanges.For(texture, isInPosition: false);
            var (ipFreq, _) = ReferenceCbetRanges.For(texture, isInPosition: true);
            Assert.True(ipFreq >= oopFreq,
                $"{texture}: IP freq ({ipFreq}) should be >= OOP freq ({oopFreq})");
        }
    }

    [Fact]
    public void Dry_boards_cbet_more_than_wet_boards()
    {
        var (dryFreq, _) = ReferenceCbetRanges.For(BoardTexture.Dry, isInPosition: false);
        var (wetFreq, _) = ReferenceCbetRanges.For(BoardTexture.Wet, isInPosition: false);

        Assert.True(dryFreq > wetFreq,
            $"Dry c-bet freq ({dryFreq}) should be > wet freq ({wetFreq})");
    }
}
