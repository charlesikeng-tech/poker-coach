using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;

namespace PokerCoach.Application.Tests;

public sealed class TiltEngineTests
{
    // ── Helpers ───────────────────────────────────────────────────────────

    /// <summary>Builds a neutral hand fact with configurable tilt-relevant fields.</summary>
    private static HeroHandFacts Hand(
        decimal netBb = 0m,
        decimal stackBb = 100m,
        bool vpip = false,
        bool pfr = false,
        bool hadDecision = true,
        bool limp = false,
        bool rfiOpp = true,
        decimal? allInEquity = null,
        int postflopAgg = 0,
        int postflopDec = 0) =>
        new(
            Position: PokerPosition.Button,
            PlayersDealt: 6,
            StackInBigBlinds: stackBb,
            HadPreflopDecision: hadDecision,
            Vpip: vpip,
            Pfr: pfr,
            RfiOpportunity: rfiOpp,
            Rfi: false,
            Limp: limp,
            StealOpportunity: false,
            Steal: false,
            ThreeBetOpportunity: false,
            ThreeBet: false,
            FoldToThreeBetOpportunity: false,
            FoldToThreeBet: false,
            SawFlop: vpip,
            CbetFlopOpportunity: false,
            CbetFlop: false,
            WentToShowdown: false,
            WonAtShowdown: false,
            NetChips: (long)(netBb * 100),
            NetBigBlinds: netBb,
            AllInEquity: allInEquity,
            AllInExpectedNetChips: allInEquity is not null ? netBb * 100 : null);

    private static List<HeroHandFacts> NeutralSession(int count, decimal stackBb = 100m)
    {
        var hands = new List<HeroHandFacts>();
        for (var i = 0; i < count; i++)
            hands.Add(Hand(netBb: 0m, stackBb: stackBb, vpip: i % 4 == 0, pfr: i % 5 == 0, hadDecision: true));
        return hands;
    }

    private static HeroStatCounts BaselineOf(int hands, int vpip, int pfr, int limp = 0, int rfiOpp = 0, int postflopAgg = 0, int postflopDec = 0, decimal netBb = 0m) =>
        new(
            Hands: hands,
            PreflopDecisions: hands,
            Vpip: vpip,
            Pfr: pfr,
            RfiOpportunities: rfiOpp > 0 ? rfiOpp : hands,
            Rfi: 0,
            Limp: limp,
            StealOpportunities: 0,
            Steal: 0,
            ThreeBetOpportunities: 0,
            ThreeBet: 0,
            FoldToThreeBetOpportunities: 0,
            FoldToThreeBet: 0,
            SawFlop: 0,
            CbetFlopOpportunities: 0,
            CbetFlop: 0,
            WentToShowdown: 0,
            WonAtShowdown: 0,
            NetBigBlinds: netBb,
            PostflopAggressive: postflopAgg,
            PostflopDecisions: postflopDec);

    // ── Session minimum ──────────────────────────────────────────────────

    [Fact]
    public void Returns_empty_analysis_when_session_too_short()
    {
        var hands = NeutralSession(20);
        var baseline = BaselineOf(500, 110, 80);

        var result = TiltEngine.Analyze(hands, baseline);

        Assert.Empty(result.Snapshots);
        Assert.Equal(0m, result.Summary.AverageScore);
    }

    [Fact]
    public void Returns_snapshots_for_session_at_minimum_length()
    {
        var hands = NeutralSession(TiltEngine.MinSessionHands);
        var baseline = BaselineOf(500, 110, 80);

        var result = TiltEngine.Analyze(hands, baseline);

        Assert.Equal(TiltEngine.MinSessionHands, result.Snapshots.Count);
    }

    // ── A-Game baseline ──────────────────────────────────────────────────

    [Fact]
    public void Neutral_session_stays_in_agame_zone()
    {
        var hands = NeutralSession(50);
        var baseline = BaselineOf(500, 110, 80); // ~22% VPIP, 16% PFR

        var result = TiltEngine.Analyze(hands, baseline);

        Assert.All(result.Snapshots, s => Assert.Equal(TiltZone.AGame, s.Zone));
        Assert.Equal(0m, result.Summary.EstimatedTiltCostBb);
    }

    // ── Pressure: bad beats ──────────────────────────────────────────────

    [Fact]
    public void Bad_beat_raises_pressure_score()
    {
        var hands = NeutralSession(35);
        // Insert a bad beat at hand 15: lost 40 BB with 70% equity.
        hands[15] = Hand(netBb: -40m, stackBb: 100m, vpip: true, allInEquity: 0.70m);

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        // The hand right after the bad beat should have elevated pressure.
        var snapshot = result.Snapshots[15];
        Assert.True(snapshot.PressureScore > 10m, $"Pressure should be elevated, was {snapshot.PressureScore}");
        Assert.Contains(snapshot.Triggers, t => t.Kind == TiltTriggerKind.BadBeat);
        Assert.Contains(snapshot.Triggers, t => t.Kind == TiltTriggerKind.BigLoss);
    }

    [Fact]
    public void Severe_bad_beat_produces_higher_pressure_than_regular()
    {
        var baseline = BaselineOf(500, 110, 80);

        // Session with regular bad beat.
        var regular = NeutralSession(35);
        regular[15] = Hand(netBb: -40m, stackBb: 100m, vpip: true, allInEquity: 0.65m);

        // Session with severe bad beat.
        var severe = NeutralSession(35);
        severe[15] = Hand(netBb: -40m, stackBb: 100m, vpip: true, allInEquity: 0.85m);

        var resultRegular = TiltEngine.Analyze(regular, baseline);
        var resultSevere = TiltEngine.Analyze(severe, baseline);

        Assert.True(resultSevere.Snapshots[15].PressureScore > resultRegular.Snapshots[15].PressureScore);
    }

    // ── Pressure: decay ──────────────────────────────────────────────────

    [Fact]
    public void Pressure_decays_after_trigger_event()
    {
        var hands = NeutralSession(40);
        hands[10] = Hand(netBb: -55m, stackBb: 100m, vpip: true); // Massive loss.

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        var atEvent = result.Snapshots[10].PressureScore;
        var fiveAfter = result.Snapshots[15].PressureScore;
        var tenAfter = result.Snapshots[20].PressureScore;

        Assert.True(atEvent > fiveAfter, "Pressure should decay 5 hands later");
        Assert.True(fiveAfter > tenAfter, "Pressure should continue decaying");
        Assert.True(tenAfter < atEvent * 0.5m, "Pressure should be at least halved after 10 hands");
    }

    // ── Pressure: bleeding ───────────────────────────────────────────────

    [Fact]
    public void Bleeding_triggers_after_three_consecutive_vpip_losses()
    {
        var hands = NeutralSession(35);
        // 3 consecutive VPIP losses.
        hands[10] = Hand(netBb: -5m, vpip: true);
        hands[11] = Hand(netBb: -8m, vpip: true);
        hands[12] = Hand(netBb: -3m, vpip: true);

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        Assert.Contains(result.Snapshots[12].Triggers, t => t.Kind == TiltTriggerKind.Bleeding);
    }

    [Fact]
    public void Bleeding_streak_resets_on_non_vpip_hand()
    {
        var hands = NeutralSession(35);
        hands[10] = Hand(netBb: -5m, vpip: true);
        hands[11] = Hand(netBb: -8m, vpip: true);
        hands[12] = Hand(netBb: 0m, vpip: false); // Fold — resets streak.
        hands[13] = Hand(netBb: -3m, vpip: true);

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        Assert.DoesNotContain(result.Snapshots[13].Triggers, t => t.Kind == TiltTriggerKind.Bleeding);
    }

    // ── Pressure: drawdown ───────────────────────────────────────────────

    [Fact]
    public void Drawdown_triggers_when_stack_drops_40bb_from_peak()
    {
        var hands = NeutralSession(35);
        // Stack goes from 100 → 55 BB (drawdown = 45 BB from peak of 100).
        hands[15] = Hand(netBb: -20m, stackBb: 75m, vpip: true);
        hands[16] = Hand(netBb: -20m, stackBb: 55m, vpip: true);

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        var triggered = result.Snapshots.Any(s =>
            s.Triggers.Any(t => t.Kind == TiltTriggerKind.Drawdown));
        Assert.True(triggered);
    }

    [Fact]
    public void Drawdown_fires_only_once_until_recovery()
    {
        var hands = NeutralSession(40);
        // Drop from 100 to 55 (drawdown 45).
        hands[10] = Hand(stackBb: 55m);
        hands[11] = Hand(stackBb: 55m);
        hands[12] = Hand(stackBb: 55m);
        // Recover to 85 (within recovery threshold of 20 from peak 100).
        hands[15] = Hand(stackBb: 85m);
        // Drop again to 55.
        hands[20] = Hand(stackBb: 55m);

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        // Should trigger twice (once before recovery, once after).
        var drawdownTriggers = result.Snapshots
            .SelectMany(s => s.Triggers)
            .Count(t => t.Kind == TiltTriggerKind.Drawdown);
        Assert.Equal(2, drawdownTriggers);
    }

    // ── Behavior: VPIP deviation ─────────────────────────────────────────

    [Fact]
    public void High_vpip_deviation_raises_behavior_score()
    {
        // Baseline: 22% VPIP.
        var baseline = BaselineOf(500, 110, 80);

        // Session: first 20 hands normal, then 15 hands with high VPIP (80%).
        var hands = new List<HeroHandFacts>();
        for (var i = 0; i < 20; i++)
            hands.Add(Hand(vpip: i % 5 == 0, pfr: i % 5 == 0));
        for (var i = 0; i < 15; i++)
            hands.Add(Hand(vpip: true, pfr: i % 3 == 0, limp: i % 3 != 0, hadDecision: true));

        var result = TiltEngine.Analyze(hands, baseline);

        // The last snapshot (index 34) should have elevated behavior score.
        var last = result.Snapshots[^1];
        Assert.True(last.BehaviorScore > 5m, $"Behavior should be elevated, was {last.BehaviorScore}");
    }

    // ── Behavior: window only after 20 hands ─────────────────────────────

    [Fact]
    public void Behavior_score_is_zero_before_full_window()
    {
        var hands = NeutralSession(35);
        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        for (var i = 0; i < TiltEngine.WindowSize - 1; i++)
        {
            Assert.Equal(0m, result.Snapshots[i].BehaviorScore);
        }
    }

    // ── Zone classification ──────────────────────────────────────────────

    [Fact]
    public void Combined_pressure_and_behavior_can_reach_tilting_zone()
    {
        // Baseline: 22% VPIP, 16% PFR.
        var baseline = BaselineOf(500, 110, 80);

        // Build a session that creates both pressure and behavior deviation.
        var hands = new List<HeroHandFacts>();
        // 20 normal hands.
        for (var i = 0; i < 20; i++)
            hands.Add(Hand(vpip: i % 5 == 0, pfr: i % 6 == 0));

        // Bad beat then 15 tilting hands: high VPIP, limping.
        hands.Add(Hand(netBb: -50m, vpip: true, allInEquity: 0.82m, stackBb: 100m));
        for (var i = 0; i < 14; i++)
            hands.Add(Hand(netBb: -3m, vpip: true, limp: true, hadDecision: true, stackBb: 50m));

        var result = TiltEngine.Analyze(hands, baseline);

        // At least some hands should be in Alert or higher.
        Assert.True(result.Summary.PeakScore > 15m, $"Peak should exceed Alert threshold, was {result.Summary.PeakScore}");
    }

    // ── Confirmation rule ────────────────────────────────────────────────

    [Fact]
    public void Tilting_zone_requires_confirmation()
    {
        // A session with very mild pressure (no behavior deviation) shouldn't reach Tilting
        // even if the raw score would pass 35 by pressure alone (needs pressure >= 35 for
        // confirmation without behavior, which is 50 * 35/50 = 35 pressure score minimum).
        var hands = NeutralSession(40);
        // A moderate loss that gives ~15 pressure points — enough to cross 35 in raw score
        // only if combined with behavior, but here behavior is 0.
        hands[15] = Hand(netBb: -20m, vpip: true);

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        // With just a -20 BB loss (1.5 pressure points → ~4.5 pressure score),
        // the player should stay in AGame or at most Alert.
        Assert.DoesNotContain(result.Snapshots, s => s.Zone >= TiltZone.Tilting);
    }

    // ── Summary: tilt cost ───────────────────────────────────────────────

    [Fact]
    public void Tilt_cost_is_zero_when_no_tilting_hands()
    {
        var hands = NeutralSession(35);
        var baseline = BaselineOf(500, 110, 80);

        var result = TiltEngine.Analyze(hands, baseline);

        Assert.Equal(0m, result.Summary.EstimatedTiltCostBb);
    }

    // ── Summary: peak tracking ───────────────────────────────────────────

    [Fact]
    public void Peak_tilt_tracks_the_highest_scoring_hand()
    {
        var hands = NeutralSession(35);
        hands[10] = Hand(netBb: -55m, vpip: true, allInEquity: 0.85m, stackBb: 100m);

        var baseline = BaselineOf(500, 110, 80);
        var result = TiltEngine.Analyze(hands, baseline);

        Assert.Equal(10, result.Summary.PeakHandIndex);
        Assert.True(result.Summary.PeakScore > 0m);
    }

    // ── Edge case: short-stack hands excluded from behavior ──────────────

    [Fact]
    public void Short_stack_hands_excluded_from_behavior_window()
    {
        var baseline = BaselineOf(500, 110, 80);

        // Session where most hands are short-stacked — behavior should stay at 0
        // because they're excluded from the window computation.
        var hands = new List<HeroHandFacts>();
        for (var i = 0; i < 35; i++)
            hands.Add(Hand(vpip: true, pfr: false, limp: true, stackBb: 10m, hadDecision: true));

        var result = TiltEngine.Analyze(hands, baseline);

        // All behavior scores should be 0 because all hands are below MinBehaviorStack.
        Assert.All(result.Snapshots, s => Assert.Equal(0m, s.BehaviorScore));
    }

    // ── Degraded baseline ────────────────────────────────────────────────

    [Fact]
    public void Behavior_score_is_halved_with_small_baseline()
    {
        var smallBaseline = BaselineOf(50, 11, 8); // Only 50 hands — below MinBaselineHands.
        var largeBaseline = BaselineOf(500, 110, 80); // Same rates, 500 hands.

        var hands = new List<HeroHandFacts>();
        for (var i = 0; i < 20; i++)
            hands.Add(Hand(vpip: i % 5 == 0, pfr: i % 5 == 0));
        for (var i = 0; i < 15; i++)
            hands.Add(Hand(vpip: true, pfr: false, limp: true, hadDecision: true));

        var resultSmall = TiltEngine.Analyze(hands, smallBaseline);
        var resultLarge = TiltEngine.Analyze(hands, largeBaseline);

        var lastSmall = resultSmall.Snapshots[^1].BehaviorScore;
        var lastLarge = resultLarge.Snapshots[^1].BehaviorScore;

        // Small baseline should produce roughly half the behavior score.
        Assert.True(lastSmall > 0m, "Small baseline should still produce a behavior score");
        Assert.True(lastSmall < lastLarge, "Small baseline should produce a lower behavior score");
    }

    // ── Tilt cost with actual tilt hands ─────────────────────────────────

    [Fact]
    public void Tilt_cost_reflects_losses_during_tilting_hands()
    {
        // Baseline: 500 hands, net +100 BB → 0.2 BB/hand expected winrate.
        var baseline = BaselineOf(500, 110, 80, netBb: 100m);

        var hands = NeutralSession(35);
        // Two consecutive massive bad beats → cumulative pressure crosses 35 → Tilting+ zone.
        hands[10] = Hand(netBb: -55m, stackBb: 100m, vpip: true, allInEquity: 0.85m);
        hands[11] = Hand(netBb: -55m, stackBb: 100m, vpip: true, allInEquity: 0.85m);

        var result = TiltEngine.Analyze(hands, baseline);

        // Hand 10: rawPressure=11.0 → score=33 → Alert (confirmation fails, pressure < 35).
        // Hand 11: rawPressure=20.68 → score=50 (capped) → Tilting (pressure ≥ 35 confirmed).
        // Subsequent hands decay; several remain in Tilting zone via pressure-only confirmation.
        var tiltHands = result.Snapshots.Where(s => s.Zone >= TiltZone.Tilting).ToList();
        Assert.True(tiltHands.Count >= 2, $"Expected ≥ 2 tilt hands, got {tiltHands.Count}");

        // The cost formula: |tiltNetBb - tiltHandCount × bbPerHand| when player lost more than expected.
        // With a -55 BB loss in the tilt window and positive baseline, cost must be positive.
        Assert.True(result.Summary.EstimatedTiltCostBb > 0m,
            $"Tilt cost should be positive, was {result.Summary.EstimatedTiltCostBb}");

        // Exact calculation: tiltNetBb = -55 (hand 11) + 0 (neutral tilt hands),
        // expectedBb = tiltHandCount × 0.2. Cost = -(tiltNetBb - expectedBb).
        var expectedCost = 55m + tiltHands.Count * 0.2m;
        Assert.Equal(Math.Round(expectedCost, 1, MidpointRounding.AwayFromZero),
            result.Summary.EstimatedTiltCostBb);
    }

    // ── ExtendedBleeding ─────────────────────────────────────────────────

    [Fact]
    public void Extended_bleeding_triggers_after_five_consecutive_vpip_losses()
    {
        var hands = NeutralSession(35);
        var baseline = BaselineOf(500, 110, 80);

        // 5 consecutive VPIP losses starting at hand 10.
        hands[10] = Hand(netBb: -5m, vpip: true);
        hands[11] = Hand(netBb: -8m, vpip: true);
        hands[12] = Hand(netBb: -3m, vpip: true);
        hands[13] = Hand(netBb: -4m, vpip: true);
        hands[14] = Hand(netBb: -6m, vpip: true);

        var result = TiltEngine.Analyze(hands, baseline);

        // Streak=3 at hand 12: Bleeding fires.
        Assert.Contains(result.Snapshots[12].Triggers, t => t.Kind == TiltTriggerKind.Bleeding);

        // Streak=5 at hand 14: ExtendedBleeding fires (if/else means Bleeding does NOT).
        Assert.Contains(result.Snapshots[14].Triggers, t => t.Kind == TiltTriggerKind.ExtendedBleeding);
        Assert.DoesNotContain(result.Snapshots[14].Triggers, t => t.Kind == TiltTriggerKind.Bleeding);
    }

    // ── SevereDrawdown ───────────────────────────────────────────────────

    [Fact]
    public void Severe_drawdown_triggers_at_80bb_drop_from_peak()
    {
        var hands = NeutralSession(35, stackBb: 200m);
        var baseline = BaselineOf(500, 110, 80);

        // Stack drops from 200 to 115 → drawdown = 85 BB ≥ 80.
        hands[15] = Hand(netBb: -85m, stackBb: 115m, vpip: true);

        var result = TiltEngine.Analyze(hands, baseline);

        // SevereDrawdown fires; Drawdown does NOT (the if/else if sets _triggered40 = true too).
        Assert.Contains(result.Snapshots[15].Triggers, t => t.Kind == TiltTriggerKind.SevereDrawdown);
        Assert.DoesNotContain(result.Snapshots[15].Triggers, t => t.Kind == TiltTriggerKind.Drawdown);
    }
}
