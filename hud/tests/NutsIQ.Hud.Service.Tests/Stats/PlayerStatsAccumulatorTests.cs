using NutsIQ.Hud.Service.Stats;
using PokerCoach.Domain.Poker.Analysis;
using Xunit;

namespace NutsIQ.Hud.Service.Tests.Stats;

public sealed class PlayerStatsAccumulatorTests
{
    private static OpponentHandFacts NoDecision() => new(
        HadDecision: false,
        Vpip: false, Pfr: false,
        RfiOpportunity: false, Rfi: false,
        StealOpportunity: false, Steal: false,
        ThreeBetOpportunity: false, ThreeBet: false,
        FoldToThreeBetOpportunity: false, FoldToThreeBet: false,
        SawFlop: false,
        CbetFlopOpportunity: false, CbetFlop: false,
        FoldToCbetFlopOpportunity: false, FoldToCbetFlop: false,
        WentToShowdown: false, WonAtShowdown: false,
        PostflopAggressive: 0, PostflopDecisions: 0);

    private static OpponentHandFacts Passive() => new(
        HadDecision: true,
        Vpip: true, Pfr: false,
        RfiOpportunity: true, Rfi: false,
        StealOpportunity: false, Steal: false,
        ThreeBetOpportunity: false, ThreeBet: false,
        FoldToThreeBetOpportunity: true, FoldToThreeBet: true,
        SawFlop: true,
        CbetFlopOpportunity: false, CbetFlop: false,
        FoldToCbetFlopOpportunity: true, FoldToCbetFlop: true,
        WentToShowdown: true, WonAtShowdown: false,
        PostflopAggressive: 0, PostflopDecisions: 3);

    private static OpponentHandFacts Aggressive() => new(
        HadDecision: true,
        Vpip: true, Pfr: true,
        RfiOpportunity: true, Rfi: true,
        StealOpportunity: true, Steal: true,
        ThreeBetOpportunity: false, ThreeBet: false,
        FoldToThreeBetOpportunity: false, FoldToThreeBet: false,
        SawFlop: true,
        CbetFlopOpportunity: true, CbetFlop: true,
        FoldToCbetFlopOpportunity: false, FoldToCbetFlop: false,
        WentToShowdown: true, WonAtShowdown: true,
        PostflopAggressive: 2, PostflopDecisions: 3);

    [Fact]
    public void Empty_accumulator_returns_zero_hands_and_null_rates()
    {
        var acc = new PlayerStatsAccumulator("Villain");
        var stats = acc.ToStats();

        Assert.Equal("Villain", stats.PlayerName);
        Assert.Equal(0, stats.Hands);
        Assert.Null(stats.Vpip);
        Assert.Null(stats.Pfr);
        Assert.Null(stats.Af);
    }

    [Fact]
    public void NoDecision_hands_are_ignored()
    {
        var acc = new PlayerStatsAccumulator("Ghost");
        acc.Add(NoDecision());

        Assert.Equal(0, acc.Hands);
        Assert.Equal(0, acc.ToStats().Hands);
    }

    [Fact]
    public void Single_passive_hand_computes_correct_rates()
    {
        var acc = new PlayerStatsAccumulator("Fish");
        acc.Add(Passive());
        var stats = acc.ToStats();

        Assert.Equal(1, stats.Hands);
        Assert.Equal(100.0, stats.Vpip);    // 1/1
        Assert.Equal(0.0, stats.Pfr);       // 0/1
        Assert.Null(stats.ThreeBet);         // 0 opportunities
        Assert.Equal(100.0, stats.FoldToThreeBet); // 1/1
        Assert.Equal(100.0, stats.FoldToCbetFlop); // 1/1
        Assert.Equal(100.0, stats.Wtsd);     // 1 sawFlop, 1 wentToShowdown
        Assert.Equal(0.0, stats.Wsd);        // 0 wonAtShowdown / 1 wentToShowdown
        Assert.Equal(0.0, stats.Af);         // 0 aggressive / 3 passive
    }

    [Fact]
    public void Single_aggressive_hand_computes_correct_rates()
    {
        var acc = new PlayerStatsAccumulator("LAG");
        acc.Add(Aggressive());
        var stats = acc.ToStats();

        Assert.Equal(1, stats.Hands);
        Assert.Equal(100.0, stats.Vpip);
        Assert.Equal(100.0, stats.Pfr);
        Assert.Equal(100.0, stats.Rfi);
        Assert.Equal(100.0, stats.Steal);
        Assert.Equal(100.0, stats.CbetFlop);
        Assert.Equal(100.0, stats.Wtsd);
        Assert.Equal(100.0, stats.Wsd);
        Assert.Equal(2.0, stats.Af); // 2 aggressive / 1 passive (3 decisions - 2 aggressive = 1)
    }

    [Fact]
    public void Multiple_hands_accumulate_correctly()
    {
        var acc = new PlayerStatsAccumulator("Regular");
        acc.Add(Passive());
        acc.Add(Aggressive());
        var stats = acc.ToStats();

        Assert.Equal(2, stats.Hands);
        Assert.Equal(100.0, stats.Vpip);     // 2/2
        Assert.Equal(50.0, stats.Pfr);       // 1/2
        Assert.Equal(50.0, stats.Rfi);       // 1 rfi / 2 rfiOpp
        Assert.Equal(100.0, stats.Steal);    // 1/1 (only one steal opp)
        Assert.Equal(100.0, stats.Wtsd);     // 2 wtsd / 2 sawFlop
        Assert.Equal(50.0, stats.Wsd);       // 1 won / 2 wtsd
    }

    [Fact]
    public void AF_is_null_when_all_decisions_are_aggressive()
    {
        // If passive count = 0, AF is undefined (division by zero).
        var facts = new OpponentHandFacts(
            HadDecision: true,
            Vpip: true, Pfr: true,
            RfiOpportunity: true, Rfi: true,
            StealOpportunity: false, Steal: false,
            ThreeBetOpportunity: false, ThreeBet: false,
            FoldToThreeBetOpportunity: false, FoldToThreeBet: false,
            SawFlop: true,
            CbetFlopOpportunity: false, CbetFlop: false,
            FoldToCbetFlopOpportunity: false, FoldToCbetFlop: false,
            WentToShowdown: false, WonAtShowdown: false,
            PostflopAggressive: 2, PostflopDecisions: 2);

        var acc = new PlayerStatsAccumulator("Maniac");
        acc.Add(facts);

        Assert.Null(acc.ToStats().Af);
    }

    [Fact]
    public void Snapshot_and_restore_produce_identical_stats()
    {
        var acc = new PlayerStatsAccumulator("Reg");
        acc.Add(Passive());
        acc.Add(Aggressive());

        var snapshot = acc.Snapshot();

        var restored = new PlayerStatsAccumulator("Reg");
        restored.Restore(snapshot);
        var expected = acc.ToStats();
        var actual = restored.ToStats();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Snapshot_is_a_deep_copy()
    {
        var acc = new PlayerStatsAccumulator("Player");
        acc.Add(Passive());
        var snapshot = acc.Snapshot();

        // Add more hands after snapshot.
        acc.Add(Aggressive());

        Assert.Equal(1, snapshot.Hands);
        Assert.Equal(2, acc.Hands);
    }

    [Fact]
    public void Rates_are_rounded_to_one_decimal()
    {
        var acc = new PlayerStatsAccumulator("X");
        // 1 VPIP out of 3 hands = 33.333...% → 33.3
        acc.Add(Passive());
        acc.Add(new OpponentHandFacts(
            HadDecision: true,
            Vpip: false, Pfr: false,
            RfiOpportunity: false, Rfi: false,
            StealOpportunity: false, Steal: false,
            ThreeBetOpportunity: false, ThreeBet: false,
            FoldToThreeBetOpportunity: false, FoldToThreeBet: false,
            SawFlop: false,
            CbetFlopOpportunity: false, CbetFlop: false,
            FoldToCbetFlopOpportunity: false, FoldToCbetFlop: false,
            WentToShowdown: false, WonAtShowdown: false,
            PostflopAggressive: 0, PostflopDecisions: 0));
        acc.Add(new OpponentHandFacts(
            HadDecision: true,
            Vpip: false, Pfr: false,
            RfiOpportunity: false, Rfi: false,
            StealOpportunity: false, Steal: false,
            ThreeBetOpportunity: false, ThreeBet: false,
            FoldToThreeBetOpportunity: false, FoldToThreeBet: false,
            SawFlop: false,
            CbetFlopOpportunity: false, CbetFlop: false,
            FoldToCbetFlopOpportunity: false, FoldToCbetFlop: false,
            WentToShowdown: false, WonAtShowdown: false,
            PostflopAggressive: 0, PostflopDecisions: 0));

        Assert.Equal(33.3, acc.ToStats().Vpip);
    }

    // --- Extended stats (C3) ---

    private static OpponentHandFacts WithExtendedStats() => new(
        HadDecision: true,
        Vpip: true, Pfr: true,
        RfiOpportunity: true, Rfi: true,
        StealOpportunity: false, Steal: false,
        ThreeBetOpportunity: false, ThreeBet: false,
        FoldToThreeBetOpportunity: false, FoldToThreeBet: false,
        SawFlop: true,
        CbetFlopOpportunity: true, CbetFlop: true,
        FoldToCbetFlopOpportunity: false, FoldToCbetFlop: false,
        WentToShowdown: true, WonAtShowdown: true,
        PostflopAggressive: 2, PostflopDecisions: 3,
        SqueezeOpportunity: true, Squeeze: true,
        CbetTurnOpportunity: true, CbetTurn: true,
        FoldToCbetTurnOpportunity: true, FoldToCbetTurn: false,
        CheckRaiseFlopOpportunity: true, CheckRaiseFlop: true,
        DonkBetFlopOpportunity: true, DonkBetFlop: false,
        ProbeBetTurnOpportunity: true, ProbeBetTurn: true);

    [Fact]
    public void Extended_stats_are_accumulated_and_computed()
    {
        var acc = new PlayerStatsAccumulator("PostflopVillain");
        acc.Add(WithExtendedStats());
        var stats = acc.ToStats();

        Assert.Equal(100.0, stats.Squeeze);        // 1/1
        Assert.Equal(100.0, stats.CbetTurn);        // 1/1
        Assert.Equal(0.0, stats.FoldToCbetTurn);    // 0/1
        Assert.Equal(100.0, stats.CheckRaiseFlop);  // 1/1
        Assert.Equal(0.0, stats.DonkBetFlop);       // 0/1
        Assert.Equal(100.0, stats.ProbeBetTurn);    // 1/1
    }

    [Fact]
    public void Extended_stats_are_null_when_no_opportunity()
    {
        // Passive() has no extended stats opportunities (defaults to false).
        var acc = new PlayerStatsAccumulator("NoPostflop");
        acc.Add(Passive());
        var stats = acc.ToStats();

        Assert.Null(stats.Squeeze);
        Assert.Null(stats.CbetTurn);
        Assert.Null(stats.FoldToCbetTurn);
        Assert.Null(stats.CheckRaiseFlop);
        Assert.Null(stats.DonkBetFlop);
        Assert.Null(stats.ProbeBetTurn);
    }

    // --- Classification and confidence (C3) ---

    [Fact]
    public void Classification_returns_CallingStation_for_high_vpip_low_pfr()
    {
        // CallingStation (6-max): VPIP > 25%, gap > 12%, PFR < 20%.
        // 50 hands → confidence Medium.
        var counts = new PlayerStatCounts
        {
            Hands = 50,
            Vpip = 18, // 36%
            Pfr = 4,   // 8% → gap = 28%
            SawFlop = 20,
            WentToShowdown = 12,
            WonAtShowdown = 3,
            PostflopAggressive = 4,
            PostflopDecisions = 20,
            PredominantMaxSeats = 6,
        };

        var acc = new PlayerStatsAccumulator("Fish");
        acc.Restore(counts);
        var stats = acc.ToStats();

        Assert.Equal(PlayerType.CallingStation, stats.Type);
        Assert.Equal(ClassificationConfidence.Medium, stats.Confidence);
    }

    [Fact]
    public void Classification_returns_Unknown_with_None_confidence_below_20_hands()
    {
        var counts = new PlayerStatCounts
        {
            Hands = 15,
            Vpip = 10,
            Pfr = 8,
            PredominantMaxSeats = 6,
        };

        var acc = new PlayerStatsAccumulator("NewPlayer");
        acc.Restore(counts);
        var stats = acc.ToStats();

        Assert.Equal(PlayerType.Unknown, stats.Type);
        Assert.Equal(ClassificationConfidence.None, stats.Confidence);
    }

    [Fact]
    public void Classification_returns_Nit_at_Low_confidence()
    {
        // Nit (6-max): VPIP < 15%. 30 hands → Low confidence.
        var counts = new PlayerStatCounts
        {
            Hands = 30,
            Vpip = 3,  // 10%
            Pfr = 2,   // 6.7%
            SawFlop = 3,
            PostflopDecisions = 5,
            PostflopAggressive = 1,
            PredominantMaxSeats = 6,
        };

        var acc = new PlayerStatsAccumulator("Rock");
        acc.Restore(counts);
        var stats = acc.ToStats();

        Assert.Equal(PlayerType.Nit, stats.Type);
        Assert.Equal(ClassificationConfidence.Low, stats.Confidence);
    }

    [Fact]
    public void ToStats_includes_Counts_matching_Snapshot()
    {
        var acc = new PlayerStatsAccumulator("WithCounts");
        acc.Add(Passive());
        acc.Add(Aggressive());
        acc.Add(WithExtendedStats());

        var stats = acc.ToStats();
        var snapshot = acc.Snapshot();

        Assert.NotNull(stats.Counts);
        Assert.Equal(snapshot.Hands, stats.Counts.Hands);
        Assert.Equal(snapshot.Vpip, stats.Counts.Vpip);
        Assert.Equal(snapshot.Pfr, stats.Counts.Pfr);
        Assert.Equal(snapshot.ThreeBetOpportunity, stats.Counts.ThreeBetOpportunity);
        Assert.Equal(snapshot.ThreeBet, stats.Counts.ThreeBet);
        Assert.Equal(snapshot.CbetFlopOpportunity, stats.Counts.CbetFlopOpportunity);
        Assert.Equal(snapshot.CbetFlop, stats.Counts.CbetFlop);
        Assert.Equal(snapshot.SqueezeOpportunity, stats.Counts.SqueezeOpportunity);
        Assert.Equal(snapshot.Squeeze, stats.Counts.Squeeze);
        Assert.Equal(snapshot.CheckRaiseFlopOpportunity, stats.Counts.CheckRaiseFlopOpportunity);
        Assert.Equal(snapshot.CheckRaiseFlop, stats.Counts.CheckRaiseFlop);
        Assert.Equal(snapshot.PredominantMaxSeats, stats.Counts.PredominantMaxSeats);
    }

    [Fact]
    public void Classification_is_format_aware_via_PredominantMaxSeats()
    {
        // 12% VPIP, 8% PFR, gap = 4%.
        // At 6-max: VPIP < 15% → Nit.
        // At FullRing (9-max): VPIP between 10-20%, gap ≤ 6% → Tag.
        var counts = new PlayerStatCounts
        {
            Hands = 200,
            Vpip = 24,  // 12%
            Pfr = 16,   // 8% → gap = 4%
            SawFlop = 20,
            PostflopDecisions = 40,
            PostflopAggressive = 10,
            PredominantMaxSeats = 6,
        };

        var accSixMax = new PlayerStatsAccumulator("Reg6max");
        accSixMax.Restore(counts);
        Assert.Equal(PlayerType.Nit, accSixMax.ToStats().Type);
        Assert.Equal(ClassificationConfidence.High, accSixMax.ToStats().Confidence);

        // Same profile but at FullRing (9-max).
        counts.PredominantMaxSeats = 9;
        var accFullRing = new PlayerStatsAccumulator("Reg9max");
        accFullRing.Restore(counts);
        Assert.Equal(PlayerType.Tag, accFullRing.ToStats().Type);
    }
}
