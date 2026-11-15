using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;

namespace PokerCoach.Application.Tests.Leaks;

public sealed class LeakTrendTests
{
    [Fact]
    public void TooHigh_rate_decreasing_is_improving()
    {
        // Overall: 300/1000 = 30 %. Recent: 80/400 = 20 %. Prior: 220/600 = 36.7 %.
        // Delta = 20 - 36.7 = -16.7 pp. Direction TooHigh → improving.
        var overall = Counts(decisions: 1000, vpip: 300);
        var recent = Counts(decisions: 400, vpip: 80);

        var trend = LeakDetector.ComputeTrend(LeakStat.Vpip, LeakDirection.TooHigh, overall, recent);

        Assert.NotNull(trend);
        Assert.True(trend.Improving, "Rate decreased for a TooHigh leak → improving");
        Assert.True(trend.TrendPp < 0, "Delta should be negative");
    }

    [Fact]
    public void TooLow_rate_increasing_is_improving()
    {
        // Overall: 150/1000 = 15 %. Recent: 80/400 = 20 %. Prior: 70/600 = 11.7 %.
        // Delta = 20 - 11.7 = +8.3 pp. Direction TooLow → improving.
        var overall = Counts(decisions: 1000, vpip: 150);
        var recent = Counts(decisions: 400, vpip: 80);

        var trend = LeakDetector.ComputeTrend(LeakStat.Vpip, LeakDirection.TooLow, overall, recent);

        Assert.NotNull(trend);
        Assert.True(trend.Improving, "Rate increased for a TooLow leak → improving");
        Assert.True(trend.TrendPp > 0, "Delta should be positive");
    }

    [Fact]
    public void TooHigh_rate_increasing_is_worsening()
    {
        // Overall: 250/1000. Recent: 140/400 = 35 %. Prior: 110/600 = 18.3 %.
        // Delta = +16.7 pp. Direction TooHigh → worsening.
        var overall = Counts(decisions: 1000, vpip: 250);
        var recent = Counts(decisions: 400, vpip: 140);

        var trend = LeakDetector.ComputeTrend(LeakStat.Vpip, LeakDirection.TooHigh, overall, recent);

        Assert.NotNull(trend);
        Assert.False(trend.Improving, "Rate increased for a TooHigh leak → worsening");
    }

    [Fact]
    public void Small_delta_is_stable()
    {
        // Overall: 250/1000 = 25 %. Recent: 101/400 = 25.25 %. Prior: 149/600 = 24.83 %.
        // Delta = 0.42 pp → stable (< 0.5 pp threshold).
        var overall = Counts(decisions: 1000, vpip: 250);
        var recent = Counts(decisions: 400, vpip: 101);

        var trend = LeakDetector.ComputeTrend(LeakStat.Vpip, LeakDirection.TooHigh, overall, recent);

        Assert.NotNull(trend);
        Assert.Null(trend.Improving);
        Assert.True(Math.Abs(trend.TrendPp) < 0.5m);
    }

    [Fact]
    public void Insufficient_recent_samples_returns_null()
    {
        var overall = Counts(decisions: 1000, vpip: 250);
        var recent = Counts(decisions: 15, vpip: 5); // < MinTrendSamples (20)

        var trend = LeakDetector.ComputeTrend(LeakStat.Vpip, LeakDirection.TooHigh, overall, recent);

        Assert.Null(trend);
    }

    [Fact]
    public void Insufficient_prior_samples_returns_null()
    {
        // Overall has 25 hands, recent has 20 → prior has only 5 (< 20).
        var overall = Counts(decisions: 25, vpip: 8);
        var recent = Counts(decisions: 20, vpip: 6);

        var trend = LeakDetector.ComputeTrend(LeakStat.Vpip, LeakDirection.TooHigh, overall, recent);

        Assert.Null(trend);
    }

    [Fact]
    public void Sizing_leak_computes_trend_from_averages()
    {
        // Overall: sum 30 / count 60 = 0.50 pot avg. Recent: sum 12 / count 30 = 0.40 pot avg.
        // Prior: sum 18 / count 30 = 0.60 pot avg. Delta = (0.40 - 0.60) * 100 = -20 pp.
        var overall = HeroStatCounts.Zero with { CbetFlopSizingSum = 30m, CbetFlopSizingCount = 60 };
        var recent = HeroStatCounts.Zero with { CbetFlopSizingSum = 12m, CbetFlopSizingCount = 30 };

        var trend = LeakDetector.ComputeTrend(LeakStat.CbetFlopSizing, LeakDirection.TooHigh, overall, recent);

        Assert.NotNull(trend);
        Assert.Equal(-20m, trend.TrendPp);
        Assert.True(trend.Improving, "Sizing decreased for TooHigh → improving");
    }

    [Fact]
    public void Per_position_leak_uses_position_counts()
    {
        // Test via Steal stat which uses StealOpportunities/Steal.
        // Overall: 40/100 = 40 %. Recent: 20/40 = 50 %. Prior: 20/60 = 33.3 %.
        // Delta = +16.7 pp. Direction TooLow → improving.
        var overall = HeroStatCounts.Zero with { Hands = 100, StealOpportunities = 100, Steal = 40 };
        var recent = HeroStatCounts.Zero with { Hands = 40, StealOpportunities = 40, Steal = 20 };

        var trend = LeakDetector.ComputeTrend(LeakStat.Steal, LeakDirection.TooLow, overall, recent);

        Assert.NotNull(trend);
        Assert.True(trend.Improving, "Steal rate increased for TooLow → improving");
        Assert.True(trend.TrendPp > 0);
    }

    private static HeroStatCounts Counts(int decisions, int vpip) =>
        HeroStatCounts.Zero with { Hands = decisions, PreflopDecisions = decisions, Vpip = vpip };
}
