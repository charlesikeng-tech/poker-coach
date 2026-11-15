using PokerCoach.Domain.Poker.Analysis;

namespace PokerCoach.Domain.Poker.Leaks;

public enum LeakDirection
{
    TooLow,
    TooHigh,
}

public enum LeakConfidence
{
    /// <summary>Even the most favourable reading of the sample is outside the range (95 % interval).</summary>
    Confirmed,

    /// <summary>The rate is outside the range but the sample still allows a normal rate: to watch.</summary>
    Possible,
}

/// <param name="IntervalLow">Lower bound of the 95 % Wilson interval of the rate.</param>
/// <param name="IntervalHigh">Upper bound of that interval.</param>
public sealed record Leak(
    LeakStat Stat,
    PokerPosition? Position,
    LeakDirection Direction,
    LeakConfidence Confidence,
    decimal Rate,
    int Made,
    int Opportunities,
    decimal IntervalLow,
    decimal IntervalHigh,
    ReferenceRange Range);

/// <summary>A statistic that could not be judged yet: too few opportunities.</summary>
public sealed record UnderSampled(LeakStat Stat, PokerPosition? Position, int Opportunities, int Needed);

public sealed record LeakReport(IReadOnlyList<Leak> Leaks, IReadOnlyList<UnderSampled> UnderSampled);

/// <summary>Month-over-month trend for a detected leak.</summary>
/// <param name="TrendPp">Rate change in percentage points (recent minus prior). Positive = rate increased.</param>
/// <param name="Improving">True = moving toward the reference; false = moving away; null = stable (|delta| &lt; 0.5 pp).</param>
public sealed record LeakTrend(decimal TrendPp, bool? Improving);

/// <summary>
/// Compares the hero's rates to reference ranges. A rate is judged only with enough opportunities, and a
/// leak is "confirmed" only when the 95 % confidence interval of the rate lies entirely outside the range:
/// variance alone is not called a leak.
/// </summary>
public static class LeakDetector
{
    /// <summary>Below this many opportunities the interval is too wide to say anything useful.</summary>
    public const int MinOpportunities = 30;

    private const double Z = 1.96;

    public static LeakReport Detect(
        HeroStatCounts overall,
        IReadOnlyDictionary<PokerPosition, HeroStatCounts> byPosition,
        IReadOnlyList<ReferenceRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(overall);
        ArgumentNullException.ThrowIfNull(byPosition);
        ArgumentNullException.ThrowIfNull(ranges);

        var leaks = new List<Leak>();
        var underSampled = new List<UnderSampled>();
        foreach (var range in ranges)
        {
            var counts = range.Position is { } position
                ? byPosition.GetValueOrDefault(position, HeroStatCounts.Zero)
                : overall;
            var (made, opportunities) = Sample(range.Stat, counts);
            if (opportunities < MinOpportunities)
            {
                underSampled.Add(new UnderSampled(range.Stat, range.Position, opportunities, MinOpportunities));
                continue;
            }

            var rate = (decimal)made / opportunities;

            if (rate >= range.Min && rate <= range.Max)
            {
                continue;
            }

            var (low, high) = Wilson(made, opportunities);
            var direction = rate < range.Min ? LeakDirection.TooLow : LeakDirection.TooHigh;
            var confirmed = direction == LeakDirection.TooLow ? high < range.Min : low > range.Max;
            leaks.Add(new Leak(
                range.Stat,
                range.Position,
                direction,
                confirmed ? LeakConfidence.Confirmed : LeakConfidence.Possible,
                Math.Round(rate, 4),
                made,
                opportunities,
                low,
                high,
                range));
        }

        // Most certain and furthest from the range first.
        var ordered = leaks
            .OrderBy(l => l.Confidence)
            .ThenByDescending(l => Distance(l))
            .ToList();
        return new LeakReport(ordered, underSampled);
    }

    /// <summary>What a statistic counts: times done over times it could have been.</summary>
    public static (int Made, int Opportunities) Measure(LeakStat stat, HeroStatCounts counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        return Sample(stat, counts);
    }

    private static (int Made, int Opportunities) Sample(LeakStat stat, HeroStatCounts c) => stat switch
    {
        LeakStat.Vpip => (c.Vpip, c.PreflopDecisions),
        LeakStat.Pfr => (c.Pfr, c.PreflopDecisions),
        // VPIP − PFR over the same hands = the share of hands played by calling only.
        LeakStat.VpipPfrGap => (c.Vpip - c.Pfr, c.PreflopDecisions),
        LeakStat.Rfi => (c.Rfi, c.RfiOpportunities),
        LeakStat.Limp => (c.Limp, c.RfiOpportunities),
        LeakStat.Steal => (c.Steal, c.StealOpportunities),
        LeakStat.ThreeBet => (c.ThreeBet, c.ThreeBetOpportunities),
        LeakStat.FoldToThreeBet => (c.FoldToThreeBet, c.FoldToThreeBetOpportunities),
        LeakStat.CbetFlop => (c.CbetFlop, c.CbetFlopOpportunities),
        LeakStat.WentToShowdown => (c.WentToShowdown, c.SawFlop),
        LeakStat.WonAtShowdown => (c.WonAtShowdown, c.WentToShowdown),
        LeakStat.FoldToCbetFlop => (c.FoldToCbetFlop, c.FoldToCbetFlopOpportunities),
        LeakStat.CbetTurn => (c.CbetTurn, c.CbetTurnOpportunities),
        LeakStat.CheckRaiseFlop => (c.CheckRaiseFlop, c.CheckRaiseFlopOpportunities),
        LeakStat.WonWhenSawFlop => (c.WonWhenSawFlop, c.SawFlop),
        LeakStat.PostflopAggression => (c.PostflopAggressive, c.PostflopDecisions),
        LeakStat.FoldToCbetTurn => (c.FoldToCbetTurn, c.FoldToCbetTurnOpportunities),
        LeakStat.DonkBetFlop => (c.DonkBetFlop, c.DonkBetFlopOpportunities),
        LeakStat.ProbeBetTurn => (c.ProbeBetTurn, c.ProbeBetTurnOpportunities),
        LeakStat.Squeeze => (c.Squeeze, c.SqueezeOpportunities),
        LeakStat.CbetRiver => (c.CbetRiver, c.CbetRiverOpportunities),
        LeakStat.FoldToCbetRiver => (c.FoldToCbetRiver, c.FoldToCbetRiverOpportunities),
        _ => throw new ArgumentOutOfRangeException(nameof(stat), stat, null),
    };

    // ── Sizing detection ──────────────────────────────────────────────────

    /// <summary>Minimum c-bets to judge a sizing average.</summary>
    public const int MinSizingSamples = 20;

    /// <summary>At this many samples, a deviation from the range is called confirmed (no variance data available).</summary>
    internal const int ConfirmedSizingSamples = 50;

    /// <summary>
    /// Detects sizing leaks: compares the hero's average c-bet size (pot fraction) against reference ranges.
    /// Sizing leaks are always overall (no per-position breakdown). Confidence relies on sample count thresholds
    /// because <see cref="HeroStatCounts"/> stores only sum and count, not sum-of-squares.
    /// </summary>
    public static LeakReport DetectSizing(HeroStatCounts overall, IReadOnlyList<ReferenceRange> sizingRanges)
    {
        ArgumentNullException.ThrowIfNull(overall);
        ArgumentNullException.ThrowIfNull(sizingRanges);

        var leaks = new List<Leak>();
        var underSampled = new List<UnderSampled>();

        foreach (var range in sizingRanges)
        {
            var (sum, count) = SizingSample(range.Stat, overall);
            if (count < MinSizingSamples)
            {
                underSampled.Add(new UnderSampled(range.Stat, null, count, MinSizingSamples));
                continue;
            }

            var average = sum / count;
            if (average >= range.Min && average <= range.Max)
                continue;

            var direction = average < range.Min ? LeakDirection.TooLow : LeakDirection.TooHigh;
            var confidence = count >= ConfirmedSizingSamples ? LeakConfidence.Confirmed : LeakConfidence.Possible;
            var rounded = Math.Round(average, 4);

            leaks.Add(new Leak(
                range.Stat,
                null,
                direction,
                confidence,
                rounded,
                count,           // Made = sample count (for display "over N c-bets")
                count,           // Opportunities = same (sizing has no distinct "opportunity" concept)
                rounded,         // IntervalLow = average (no variance data to compute CI)
                rounded,         // IntervalHigh = average
                range));
        }

        var ordered = leaks
            .OrderBy(l => l.Confidence)
            .ThenByDescending(l => Distance(l))
            .ToList();
        return new LeakReport(ordered, underSampled);
    }

    /// <summary>Extracts the sizing sum and count for a sizing <see cref="LeakStat"/>.</summary>
    internal static (decimal Sum, int Count) SizingSample(LeakStat stat, HeroStatCounts c) => stat switch
    {
        LeakStat.CbetFlopSizing => (c.CbetFlopSizingSum, c.CbetFlopSizingCount),
        LeakStat.CbetTurnSizing => (c.CbetTurnSizingSum, c.CbetTurnSizingCount),
        LeakStat.CbetRiverSizing => (c.CbetRiverSizingSum, c.CbetRiverSizingCount),
        _ => throw new ArgumentOutOfRangeException(nameof(stat), stat, null),
    };

    // ── Rate-based helpers ───────────────────────────────────────────────

    /// <summary>95 % Wilson score interval: honest at small samples and near 0 % or 100 %.</summary>
    internal static (decimal Low, decimal High) Wilson(int made, int n)
    {
        var p = (double)made / n;
        var z2 = Z * Z;
        var denominator = 1 + (z2 / n);
        var center = (p + (z2 / (2 * n))) / denominator;
        var half = Z * Math.Sqrt((p * (1 - p) / n) + (z2 / (4.0 * n * n))) / denominator;
        return ((decimal)Math.Round(Math.Max(0, center - half), 4), (decimal)Math.Round(Math.Min(1, center + half), 4));
    }

    private static decimal Distance(Leak leak) =>
        leak.Direction == LeakDirection.TooLow ? leak.Range.Min - leak.Rate : leak.Rate - leak.Range.Max;

    // ── Trend computation ────────────────────────────────────────────────

    /// <summary>Minimum opportunities in each window to compute a meaningful trend.</summary>
    public const int MinTrendSamples = 20;

    private const decimal StableThresholdPp = 0.5m;

    /// <summary>
    /// Compares the rate in the recent window against the prior window (overall minus recent).
    /// Returns null when either window has too few opportunities.
    /// </summary>
    public static LeakTrend? ComputeTrend(
        LeakStat stat,
        LeakDirection direction,
        HeroStatCounts overallCounts,
        HeroStatCounts recentCounts,
        int minSamples = MinTrendSamples)
    {
        return stat.IsSizing()
            ? ComputeSizingTrend(stat, direction, overallCounts, recentCounts, minSamples)
            : ComputeRateTrend(stat, direction, overallCounts, recentCounts, minSamples);
    }

    private static LeakTrend? ComputeRateTrend(
        LeakStat stat, LeakDirection direction,
        HeroStatCounts overallCounts, HeroStatCounts recentCounts,
        int minSamples)
    {
        var (overallMade, overallOpp) = Sample(stat, overallCounts);
        var (recentMade, recentOpp) = Sample(stat, recentCounts);
        var priorOpp = overallOpp - recentOpp;
        if (recentOpp < minSamples || priorOpp < minSamples) return null;

        var recentRate = (decimal)recentMade / recentOpp;
        var priorRate = (decimal)(overallMade - recentMade) / priorOpp;
        return TrendFromRates(recentRate, priorRate, direction);
    }

    private static LeakTrend? ComputeSizingTrend(
        LeakStat stat, LeakDirection direction,
        HeroStatCounts overallCounts, HeroStatCounts recentCounts,
        int minSamples)
    {
        var (overallSum, overallCount) = SizingSample(stat, overallCounts);
        var (recentSum, recentCount) = SizingSample(stat, recentCounts);
        var priorCount = overallCount - recentCount;
        if (recentCount < minSamples || priorCount < minSamples) return null;

        var recentAvg = recentSum / recentCount;
        var priorAvg = (overallSum - recentSum) / priorCount;
        return TrendFromRates(recentAvg, priorAvg, direction);
    }

    private static LeakTrend TrendFromRates(decimal recentRate, decimal priorRate, LeakDirection direction)
    {
        var deltaPp = Math.Round((recentRate - priorRate) * 100, 1);
        if (Math.Abs(deltaPp) < StableThresholdPp)
            return new LeakTrend(deltaPp, null);

        // Improving = rate moves toward the reference range.
        var improving = direction == LeakDirection.TooHigh ? deltaPp < 0 : deltaPp > 0;
        return new LeakTrend(deltaPp, improving);
    }
}
