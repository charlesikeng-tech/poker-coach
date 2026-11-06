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
    public void Parameterless_classify_uses_standard_thresholds()
    {
        // Ensure the no-arg overload keeps backward-compatible behavior.
        var stats = Stats(100, 50, 35, 30, 15, 30, 15, 20, 30);
        Assert.Equal(stats.Classify(), stats.Classify(null));
    }

    private static OpponentStats Stats(int hands, int vpip, int pfr, int threeBetOpp, int threeBet,
        int sawFlop, int wtsd, int aggressive, int decisions) =>
        new(hands, vpip, pfr, 0, 0, 0, 0, threeBetOpp, threeBet, 0, 0, sawFlop, 0, 0, 0, 0, wtsd, 0, aggressive, decisions);
}
