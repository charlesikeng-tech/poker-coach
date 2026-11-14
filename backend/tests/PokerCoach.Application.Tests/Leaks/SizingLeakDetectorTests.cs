using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Leaks;

public sealed class SizingLeakDetectorTests
{
    private static HeroStatCounts WithSizing(
        int flopCount = 0, decimal flopSum = 0m,
        int turnCount = 0, decimal turnSum = 0m,
        int riverCount = 0, decimal riverSum = 0m) =>
        HeroStatCounts.Zero with
        {
            CbetFlopSizingCount = flopCount,
            CbetFlopSizingSum = flopSum,
            CbetTurnSizingCount = turnCount,
            CbetTurnSizingSum = turnSum,
            CbetRiverSizingCount = riverCount,
            CbetRiverSizingSum = riverSum,
        };

    private static readonly IReadOnlyList<ReferenceRange> FlopRange =
        [new(LeakStat.CbetFlopSizing, null, 0.25m, 0.40m)];

    private static readonly IReadOnlyList<ReferenceRange> AllRanges =
    [
        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.40m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.60m, 0.80m),
    ];

    // ── In-range: no leak ────────────────────────────────────────────────

    [Fact]
    public void Average_inside_range_is_not_a_leak()
    {
        // 100 c-bets averaging 0.33 pot → in range [0.25, 0.40].
        var counts = WithSizing(flopCount: 100, flopSum: 33m);

        var report = LeakDetector.DetectSizing(counts, FlopRange);

        Assert.Empty(report.Leaks);
        Assert.Empty(report.UnderSampled);
    }

    // ── Too small ────────────────────────────────────────────────────────

    [Fact]
    public void Average_below_range_is_detected_as_too_low()
    {
        // 100 c-bets averaging 0.15 pot → below [0.25, 0.40].
        var counts = WithSizing(flopCount: 100, flopSum: 15m);

        var report = LeakDetector.DetectSizing(counts, FlopRange);

        var leak = Assert.Single(report.Leaks);
        Assert.Equal(LeakStat.CbetFlopSizing, leak.Stat);
        Assert.Equal(LeakDirection.TooLow, leak.Direction);
        Assert.Equal(LeakConfidence.Confirmed, leak.Confidence);
        Assert.Equal(0.15m, leak.Rate);
    }

    // ── Too large ────────────────────────────────────────────────────────

    [Fact]
    public void Average_above_range_is_detected_as_too_high()
    {
        // 100 c-bets averaging 0.55 pot → above [0.25, 0.40].
        var counts = WithSizing(flopCount: 100, flopSum: 55m);

        var report = LeakDetector.DetectSizing(counts, FlopRange);

        var leak = Assert.Single(report.Leaks);
        Assert.Equal(LeakStat.CbetFlopSizing, leak.Stat);
        Assert.Equal(LeakDirection.TooHigh, leak.Direction);
        Assert.Equal(LeakConfidence.Confirmed, leak.Confidence);
    }

    // ── Under-sampled ────────────────────────────────────────────────────

    [Fact]
    public void Fewer_than_minimum_samples_is_under_sampled()
    {
        var counts = WithSizing(flopCount: 10, flopSum: 1.5m);

        var report = LeakDetector.DetectSizing(counts, FlopRange);

        Assert.Empty(report.Leaks);
        var us = Assert.Single(report.UnderSampled);
        Assert.Equal(LeakStat.CbetFlopSizing, us.Stat);
        Assert.Equal(10, us.Opportunities);
        Assert.Equal(LeakDetector.MinSizingSamples, us.Needed);
    }

    // ── Confidence thresholds ────────────────────────────────────────────

    [Fact]
    public void Between_min_and_confirmed_samples_is_possible()
    {
        // 30 c-bets (>= MinSizingSamples=20, < ConfirmedSizingSamples=50) averaging 0.15 pot.
        var counts = WithSizing(flopCount: 30, flopSum: 4.5m);

        var report = LeakDetector.DetectSizing(counts, FlopRange);

        var leak = Assert.Single(report.Leaks);
        Assert.Equal(LeakConfidence.Possible, leak.Confidence);
    }

    [Fact]
    public void At_confirmed_threshold_is_confirmed()
    {
        // Exactly 50 c-bets averaging 0.15 pot.
        var counts = WithSizing(flopCount: 50, flopSum: 7.5m);

        var report = LeakDetector.DetectSizing(counts, FlopRange);

        var leak = Assert.Single(report.Leaks);
        Assert.Equal(LeakConfidence.Confirmed, leak.Confidence);
    }

    // ── Multiple streets ─────────────────────────────────────────────────

    [Fact]
    public void Detects_multiple_streets_independently()
    {
        // Flop: 0.50 pot → too high. Turn: 0.65 pot → in range. River: 0.50 pot → too low.
        var counts = WithSizing(
            flopCount: 100, flopSum: 50m,
            turnCount: 100, turnSum: 65m,
            riverCount: 100, riverSum: 50m);

        var report = LeakDetector.DetectSizing(counts, AllRanges);

        Assert.Equal(2, report.Leaks.Count);
        Assert.Contains(report.Leaks, l => l.Stat == LeakStat.CbetFlopSizing && l.Direction == LeakDirection.TooHigh);
        Assert.Contains(report.Leaks, l => l.Stat == LeakStat.CbetRiverSizing && l.Direction == LeakDirection.TooLow);
    }

    // ── Leak fields for sizing ───────────────────────────────────────────

    [Fact]
    public void Sizing_leak_fields_are_consistent()
    {
        var counts = WithSizing(flopCount: 80, flopSum: 12m); // average 0.15

        var report = LeakDetector.DetectSizing(counts, FlopRange);
        var leak = Assert.Single(report.Leaks);

        // Made and Opportunities both equal the sample count.
        Assert.Equal(80, leak.Made);
        Assert.Equal(80, leak.Opportunities);
        // IntervalLow and IntervalHigh both equal the average (no variance data).
        Assert.Equal(leak.Rate, leak.IntervalLow);
        Assert.Equal(leak.Rate, leak.IntervalHigh);
        // Position is always null for sizing leaks.
        Assert.Null(leak.Position);
    }

    // ── IsSizing extension ───────────────────────────────────────────────

    [Theory]
    [InlineData(LeakStat.CbetFlopSizing, true)]
    [InlineData(LeakStat.CbetTurnSizing, true)]
    [InlineData(LeakStat.CbetRiverSizing, true)]
    [InlineData(LeakStat.CbetFlop, false)]
    [InlineData(LeakStat.Vpip, false)]
    public void IsSizing_returns_expected_value(LeakStat stat, bool expected)
    {
        Assert.Equal(expected, stat.IsSizing());
    }

    // ── Sizing references in all reference sets ──────────────────────────

    [Theory]
    [InlineData(TableFormat.SixMax)]
    [InlineData(TableFormat.FullRing)]
    [InlineData(TableFormat.HeadsUp)]
    [InlineData(TableFormat.SuperShortHanded)]
    public void All_reference_sets_include_sizing_ranges(TableFormat format)
    {
        var ranges = ReferenceRanges.For(StakesLevel.Low, GameType.Tournament, format);

        Assert.Contains(ranges, r => r.Stat == LeakStat.CbetFlopSizing);
        Assert.Contains(ranges, r => r.Stat == LeakStat.CbetTurnSizing);
        Assert.Contains(ranges, r => r.Stat == LeakStat.CbetRiverSizing);
    }
}
