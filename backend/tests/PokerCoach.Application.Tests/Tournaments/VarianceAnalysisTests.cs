using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tests.Tournaments;

public sealed class VarianceAnalysisTests
{
    [Fact]
    public void Returns_null_when_sample_is_too_small()
    {
        var results = Enumerable.Range(0, VarianceAnalysis.MinSample - 1)
            .Select(_ => (Cost: 10m, Profit: -5m));

        Assert.Null(VarianceAnalysis.Compute(results));
    }

    [Fact]
    public void Returns_stats_with_exactly_min_sample()
    {
        var results = Enumerable.Range(0, VarianceAnalysis.MinSample)
            .Select(_ => (Cost: 10m, Profit: 1m));

        Assert.NotNull(VarianceAnalysis.Compute(results));
    }

    [Fact]
    public void Constant_positive_returns_give_zero_sd_and_certainty()
    {
        // 50 tournaments, all returning 2x cost (ROI = 100 %).
        var results = Enumerable.Range(0, 50)
            .Select(_ => (Cost: 10m, Profit: 10m));

        var stats = VarianceAnalysis.Compute(results)!;

        Assert.Equal(50, stats.Sample);
        Assert.Equal(100m, stats.MeanRoiPercent);
        Assert.Equal(0m, stats.StdDevPerTournament);
        // With zero variance, breakeven formula gives ceil(0) = 0: already profitable.
        Assert.Equal(0, stats.BreakevenTournaments);
        Assert.Equal(1m, stats.ProfitProbability500);
    }

    [Fact]
    public void Constant_negative_returns_give_zero_profit_probability()
    {
        var results = Enumerable.Range(0, 50)
            .Select(_ => (Cost: 10m, Profit: -10m));

        var stats = VarianceAnalysis.Compute(results)!;

        Assert.True(stats.MeanRoiPercent < 0);
        Assert.Equal(0m, stats.ProfitProbability500);
    }

    [Fact]
    public void Typical_tournament_grinder_returns_plausible_breakeven()
    {
        // Simulate a micro-stakes MTT grinder: ~70 % bust-outs, some min-cashes, rare big scores.
        var rng = new Random(42);
        var results = new List<(decimal Cost, decimal Profit)>();
        for (var i = 0; i < 500; i++)
        {
            var r = rng.NextDouble();
            decimal profit = r switch
            {
                < 0.70 => -10m,                        // bust (70 %)
                < 0.85 => rng.Next(2, 15) * 1m,        // min-cash
                < 0.95 => rng.Next(15, 50) * 1m,       // decent run
                < 0.99 => rng.Next(50, 200) * 1m,      // final table
                _ => rng.Next(200, 1000) * 1m,          // win
            };
            results.Add((10m, profit));
        }

        var stats = VarianceAnalysis.Compute(results)!;

        Assert.Equal(500, stats.Sample);
        Assert.True(stats.StdDevPerTournament > 0);
        Assert.True(stats.BreakevenTournaments > 0);
        Assert.InRange(stats.ProfitProbability500, 0m, 1m);
    }

    [Fact]
    public void Freerolls_are_excluded_from_computation()
    {
        // 40 freerolls (cost = 0) + 30 real tournaments: only real ones are counted.
        var freerolls = Enumerable.Range(0, 40).Select(_ => (Cost: 0m, Profit: 5m));
        var real = Enumerable.Range(0, 30).Select(_ => (Cost: 10m, Profit: 1m));

        var stats = VarianceAnalysis.Compute(freerolls.Concat(real))!;

        Assert.Equal(30, stats.Sample);
    }

    [Fact]
    public void Normal_cdf_matches_known_values()
    {
        Assert.InRange(VarianceAnalysis.NormalCdf(0), 0.4999, 0.5001);
        Assert.InRange(VarianceAnalysis.NormalCdf(1.96), 0.974, 0.976);
        Assert.InRange(VarianceAnalysis.NormalCdf(-1.96), 0.024, 0.026);
        Assert.Equal(1.0, VarianceAnalysis.NormalCdf(10));
        Assert.Equal(0.0, VarianceAnalysis.NormalCdf(-10));
    }

    [Fact]
    public void Throws_on_null_input()
    {
        Assert.Throws<ArgumentNullException>(() => VarianceAnalysis.Compute(null!));
    }
}
