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
}
