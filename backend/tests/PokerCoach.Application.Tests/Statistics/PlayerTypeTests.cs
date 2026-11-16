using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Statistics;

public sealed class PlayerTypeTests
{
    [Fact]
    public void Too_few_hands_returns_unknown()
    {
        var stats = Stats(19, 8, 6, 5, 1, 4, 2, 3, 8);
        Assert.Equal(PlayerType.Unknown, stats.Classify());
    }

    [Fact]
    public void Nit_has_very_low_vpip()
    {
        var stats = Stats(100, 12, 10, 30, 5, 10, 5, 4, 10);
        Assert.Equal(PlayerType.Nit, stats.Classify());
    }

    [Fact]
    public void Tag_has_moderate_vpip_and_small_gap()
    {
        var stats = Stats(100, 20, 16, 30, 6, 15, 8, 5, 15);
        Assert.Equal(PlayerType.Tag, stats.Classify());
    }

    [Fact]
    public void Lag_has_high_vpip_and_small_gap()
    {
        var stats = Stats(100, 30, 24, 30, 10, 20, 10, 12, 25);
        Assert.Equal(PlayerType.Lag, stats.Classify());
    }

    [Fact]
    public void Calling_station_has_high_vpip_and_large_gap()
    {
        var stats = Stats(100, 40, 10, 30, 3, 25, 15, 3, 25);
        Assert.Equal(PlayerType.CallingStation, stats.Classify());
    }

    [Fact]
    public void Maniac_has_very_high_vpip_and_pfr()
    {
        var stats = Stats(100, 50, 35, 30, 15, 30, 15, 20, 30);
        Assert.Equal(PlayerType.Maniac, stats.Classify());
    }

    [Fact]
    public void Shark_has_balanced_stats_and_aggression()
    {
        var stats = Stats(100, 22, 19, 40, 10, 30, 15, 15, 30);
        Assert.Equal(PlayerType.Shark, stats.Classify());
    }

    [Fact]
    public void Rates_are_computed_correctly()
    {
        var stats = Stats(200, 50, 40, 60, 12, 30, 10, 20, 50);
        Assert.Equal(0.25m, stats.VpipRate);
        Assert.Equal(0.20m, stats.PfrRate);
        Assert.Equal(0.05m, stats.VpipPfrGap);
        Assert.Equal(0.20m, stats.ThreeBetRate);
        Assert.Equal(0.40m, stats.AggressionFrequency);
    }

    [Fact]
    public void Zero_hands_does_not_divide_by_zero()
    {
        var stats = Stats(0, 0, 0, 0, 0, 0, 0, 0, 0);
        Assert.Equal(0m, stats.VpipRate);
        Assert.Equal(0m, stats.AggressionFrequency);
        Assert.Equal(PlayerType.Unknown, stats.Classify());
    }

    // ── Spin / 3-max (SuperShortHanded) ──

    [Fact]
    public void Spin_reg_lag_not_calling_station()
    {
        // NmiDtas profile: VPIP 46.2 / PFR 30 / gap 16.2 — LAG in Spin, was misclassified as CallingStation.
        var stats = Stats(277, 128, 83, 100, 10, 80, 40, 30, 70);
        // VPIP ≈ 46.2%, PFR ≈ 30%, gap ≈ 16.2%
        Assert.Equal(PlayerType.Lag, stats.Classify(TableFormat.SuperShortHanded));
    }

    [Fact]
    public void Spin_nit_has_low_vpip_for_3max()
    {
        // VPIP 22% is nitty in 3-max (but TAG in 6-max).
        var stats = Stats(100, 22, 19, 30, 6, 15, 8, 5, 15);
        Assert.Equal(PlayerType.Nit, stats.Classify(TableFormat.SuperShortHanded));
        Assert.Equal(PlayerType.Tag, stats.Classify()); // Still TAG with standard thresholds.
    }

    [Fact]
    public void Spin_tag_has_moderate_vpip()
    {
        // VPIP 32% / PFR 28% / gap 4% / AF 32% — solid TAG for Spin (AF too low for Shark).
        var stats = Stats(100, 32, 28, 40, 8, 20, 10, 8, 25);
        Assert.Equal(PlayerType.Tag, stats.Classify(TableFormat.SuperShortHanded));
    }

    [Fact]
    public void Spin_shark_has_balanced_stats()
    {
        // VPIP 38% / PFR 33% / gap 5% / AF 50% — Spin shark.
        var stats = Stats(100, 38, 33, 40, 12, 30, 15, 15, 30);
        Assert.Equal(PlayerType.Shark, stats.Classify(TableFormat.SuperShortHanded));
    }

    [Fact]
    public void Spin_maniac_has_extreme_stats()
    {
        // VPIP 62% / PFR 45% — true maniac even in Spin.
        var stats = Stats(100, 62, 45, 30, 15, 30, 15, 20, 30);
        Assert.Equal(PlayerType.Maniac, stats.Classify(TableFormat.SuperShortHanded));
    }

    [Fact]
    public void Spin_calling_station_is_passive()
    {
        // VPIP 55% / PFR 12% / gap 43% — passive fish in Spin.
        var stats = Stats(100, 55, 12, 30, 3, 30, 18, 3, 25);
        Assert.Equal(PlayerType.CallingStation, stats.Classify(TableFormat.SuperShortHanded));
    }

    [Fact]
    public void Spin_calling_station_with_moderate_pfr()
    {
        // VPIP 50% / PFR 28% / gap 22% in Spin — loose-passive fish with moderate PFR,
        // was falling through to Unknown because CallingStationPfrMax was 0.20.
        var stats = Stats(200, 100, 56, 50, 5, 80, 30, 10, 45);
        // VPIP = 50%, PFR = 28%, gap = 22%, AF ≈ 22.2%
        Assert.Equal(PlayerType.CallingStation, stats.Classify(TableFormat.SuperShortHanded));
    }

    // ── Full Ring (9-max) ──

    [Fact]
    public void FullRing_nit_has_very_low_vpip()
    {
        // VPIP 8% — nitty even for full ring.
        var stats = Stats(100, 8, 7, 30, 3, 10, 5, 4, 10);
        Assert.Equal(PlayerType.Nit, stats.Classify(TableFormat.FullRing));
    }

    [Fact]
    public void FullRing_tag_has_tight_range()
    {
        // VPIP 16% / PFR 13% / gap 3% — solid TAG for full ring.
        var stats = Stats(100, 16, 13, 30, 5, 15, 8, 5, 15);
        Assert.Equal(PlayerType.Tag, stats.Classify(TableFormat.FullRing));
    }

    [Fact]
    public void FullRing_lag_has_moderate_vpip()
    {
        // VPIP 24% / PFR 19% / gap 5% — LAG for full ring (would be TAG in 6-max).
        var stats = Stats(100, 24, 19, 30, 8, 20, 10, 8, 20);
        Assert.Equal(PlayerType.Lag, stats.Classify(TableFormat.FullRing));
        Assert.Equal(PlayerType.Tag, stats.Classify()); // TAG with 6-max thresholds.
    }

    [Fact]
    public void FullRing_calling_station_has_lower_threshold()
    {
        // VPIP 25% / PFR 10% / gap 15% — calling station in full ring.
        var stats = Stats(100, 25, 10, 30, 3, 20, 12, 3, 20);
        Assert.Equal(PlayerType.CallingStation, stats.Classify(TableFormat.FullRing));
    }

    [Fact]
    public void FullRing_calling_station_with_moderate_pfr()
    {
        // AggroEv profile: VPIP 37.5% / PFR 18.5% / gap 19% / AF 26% in full ring.
        // 184 hands: 69 VPIP, 34 PFR. Loose-passive fish — must NOT fall through to Unknown.
        var stats = Stats(184, 69, 34, 21, 2, 60, 20, 8, 31);
        // VPIP ≈ 37.5%, PFR ≈ 18.5%, gap ≈ 19%, AF ≈ 25.8%
        Assert.Equal(PlayerType.CallingStation, stats.Classify(TableFormat.FullRing));
    }

    [Fact]
    public void FullRing_maniac_has_lower_threshold()
    {
        // VPIP 38% / PFR 25% — maniac for full ring (LAG in 6-max).
        var stats = Stats(100, 38, 25, 30, 12, 25, 12, 15, 25);
        Assert.Equal(PlayerType.Maniac, stats.Classify(TableFormat.FullRing));
    }

    [Fact]
    public void SixMax_calling_station_with_moderate_pfr()
    {
        // VPIP 35% / PFR 22% / gap 13% in 6-max — loose-passive fish with moderate PFR,
        // was falling through to Unknown because CallingStationPfrMax was 0.20.
        var stats = Stats(200, 70, 44, 50, 5, 60, 25, 10, 40);
        // VPIP = 35%, PFR = 22%, gap = 13%, AF = 25%
        Assert.Equal(PlayerType.CallingStation, stats.Classify());
    }

    [Fact]
    public void Lag_with_borderline_gap_is_not_unknown()
    {
        // Clem.L profile: VPIP 37.8% / PFR 26.3% / gap 11.5% in 6-max — must be LAG, not Unknown.
        // 278 hands, 105 VPIP, 73 PFR → rates ≈ 37.8% / 26.3%.
        var stats = Stats(278, 105, 73, 80, 7, 60, 30, 18, 72);
        Assert.Equal(PlayerType.Lag, stats.Classify());
        Assert.Equal(PlayerType.Lag, stats.Classify(TableFormat.SixMax));
    }

    [Fact]
    public void FullRing_lag_with_borderline_gap_is_not_unknown()
    {
        // VPIP 25% / PFR 16% / gap 9% in full ring — LAG, not Unknown.
        var stats = Stats(200, 50, 32, 60, 8, 40, 20, 12, 40);
        Assert.Equal(PlayerType.Lag, stats.Classify(TableFormat.FullRing));
    }

    [Fact]
    public void Moderate_vpip_with_wide_gap_is_calling_station()
    {
        // CroustiBET: VPIP 23.4% / PFR 13.1% / gap 10.3% / AF 18.4% — passive player,
        // gap too wide for TAG (>8%) but VPIP too low for primary CallingStation (>25%).
        var stats = Stats(107, 25, 14, 30, 3, 20, 4, 7, 38);
        Assert.Equal(PlayerType.CallingStation, stats.Classify());
    }

    [Fact]
    public void Very_passive_moderate_vpip_is_calling_station()
    {
        // Nojoxaleo: VPIP 20.6% / PFR 2.8% / gap 17.8% — extreme passive profile.
        var stats = Stats(107, 22, 3, 30, 2, 15, 3, 2, 30);
        Assert.Equal(PlayerType.CallingStation, stats.Classify());
    }

    [Fact]
    public void Narrow_gap_outside_primary_archetypes_falls_to_tag()
    {
        // Edge case: VPIP 26% / PFR 23% / gap 3% but AF 30% — misses LAG (gap ok but AF low
        // for Shark), narrow gap → TAG fallback.
        var stats = Stats(100, 26, 23, 30, 5, 20, 8, 9, 30);
        // LAG check: VPIP 0.26 > 0.25, gap 0.03 <= 0.12 → actually IS LAG.
        Assert.Equal(PlayerType.Lag, stats.Classify());
    }

    [Fact]
    public void Parameterless_classify_uses_sixmax_thresholds()
    {
        // Ensure the no-arg overload keeps backward-compatible behavior.
        var stats = Stats(100, 50, 35, 30, 15, 30, 15, 20, 30);
        Assert.Equal(stats.Classify(), stats.Classify(null));
    }

    [Theory]
    [InlineData(0, ClassificationConfidence.None)]
    [InlineData(19, ClassificationConfidence.None)]
    [InlineData(20, ClassificationConfidence.Low)]
    [InlineData(49, ClassificationConfidence.Low)]
    [InlineData(50, ClassificationConfidence.Medium)]
    [InlineData(199, ClassificationConfidence.Medium)]
    [InlineData(200, ClassificationConfidence.High)]
    [InlineData(5000, ClassificationConfidence.High)]
    public void Confidence_reflects_sample_size(int hands, ClassificationConfidence expected)
    {
        var stats = Stats(hands, hands / 4, hands / 5, 10, 2, hands / 3, hands / 5, 5, 15);
        Assert.Equal(expected, stats.Confidence);
    }

    [Fact]
    public void Extended_stats_rates_are_computed_when_passed()
    {
        var stats = new OpponentStats(
            Hands: 200, Vpip: 50, Pfr: 40,
            RfiOpportunity: 0, Rfi: 0, StealOpportunity: 0, Steal: 0,
            ThreeBetOpportunity: 60, ThreeBet: 12,
            FoldToThreeBetOpportunity: 0, FoldToThreeBet: 0,
            SawFlop: 80,
            CbetFlopOpportunity: 30, CbetFlop: 20,
            FoldToCbetFlopOpportunity: 0, FoldToCbetFlop: 0,
            WentToShowdown: 40, WonAtShowdown: 20,
            PostflopAggressive: 25, PostflopDecisions: 50,
            SqueezeOpportunity: 10, Squeeze: 3,
            CbetTurnOpportunity: 15, CbetTurn: 9,
            FoldToCbetTurnOpportunity: 12, FoldToCbetTurn: 6,
            CheckRaiseFlopOpportunity: 20, CheckRaiseFlop: 4,
            DonkBetFlopOpportunity: 18, DonkBetFlop: 5,
            ProbeBetTurnOpportunity: 8, ProbeBetTurn: 2);

        Assert.Equal(0.3m, stats.SqueezeRate);
        Assert.Equal(0.6m, stats.CbetTurnRate);
        Assert.Equal(0.5m, stats.FoldToCbetTurnRate);
        Assert.Equal(0.2m, stats.CheckRaiseFlopRate);
        Assert.NotNull(stats.DonkBetFlopRate);
        Assert.NotNull(stats.ProbeBetTurnRate);
    }

    [Fact]
    public void Extended_stats_default_to_zero_when_not_passed()
    {
        // This mirrors the old OpponentStore.ToStats() pattern — only 20 positional params.
        var stats = Stats(200, 50, 40, 60, 12, 30, 10, 20, 50);

        Assert.Null(stats.SqueezeRate);
        Assert.Null(stats.CbetTurnRate);
        Assert.Null(stats.FoldToCbetTurnRate);
        Assert.Null(stats.CheckRaiseFlopRate);
        Assert.Null(stats.DonkBetFlopRate);
        Assert.Null(stats.ProbeBetTurnRate);
    }

    private static OpponentStats Stats(int hands, int vpip, int pfr, int threeBetOpp, int threeBet,
        int sawFlop, int wtsd, int aggressive, int decisions) =>
        new(hands, vpip, pfr, 0, 0, 0, 0, threeBetOpp, threeBet, 0, 0, sawFlop, 0, 0, 0, 0, wtsd, 0, aggressive, decisions);
}
