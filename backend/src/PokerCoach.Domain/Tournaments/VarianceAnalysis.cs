namespace PokerCoach.Domain.Tournaments;

/// <summary>
/// Variance statistics from the player's actual results: standard deviation, breakeven sample size,
/// and profit probability. Feeds the client-side variance calculator with personalised defaults.
/// </summary>
public sealed record VarianceStats(
    int Sample,
    decimal MeanRoiPercent,
    decimal StdDevPerTournament,
    int BreakevenTournaments,
    decimal ProfitProbability500);

public static class VarianceAnalysis
{
    /// <summary>Need enough data points for a meaningful standard deviation.</summary>
    public const int MinSample = 30;

    /// <param name="results">Tournaments with known cost and profit.</param>
    /// <returns>Null when the sample is too small.</returns>
    public static VarianceStats? Compute(IEnumerable<(decimal Cost, decimal Profit)> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        var returns = new List<double>();
        foreach (var (cost, profit) in results)
        {
            if (cost > 0)
            {
                returns.Add((double)(profit / cost));
            }
        }

        if (returns.Count < MinSample)
        {
            return null;
        }

        var n = returns.Count;
        var mean = returns.Sum() / n;

        double sumSq = 0;
        foreach (var r in returns)
        {
            var diff = r - mean;
            sumSq += diff * diff;
        }

        var variance = sumSq / (n - 1);
        var sd = Math.Sqrt(variance);

        // Breakeven: n such that P(profit > 0 | n) ≥ 95 %, i.e. mean*sqrt(n)/sd ≥ 1.96.
        var breakeven = mean > 0 ? (int)Math.Ceiling(1.96 * 1.96 * variance / (mean * mean)) : int.MaxValue;

        // P(profit > 0 after 500 tournaments) = Φ(mean * sqrt(500) / sd).
        var z500 = sd > 0 ? mean * Math.Sqrt(500) / sd : mean > 0 ? 10 : -10;
        var profitProb = NormalCdf(z500);

        return new VarianceStats(
            n,
            Math.Round((decimal)(mean * 100), 2),
            Math.Round((decimal)sd, 4),
            breakeven == int.MaxValue ? breakeven : Math.Min(breakeven, 1_000_000),
            Math.Round((decimal)profitProb, 4));
    }

    /// <summary>Approximation of the standard normal CDF (Abramowitz & Stegun 26.2.17, |ε| &lt; 7.5 × 10⁻⁸).</summary>
    internal static double NormalCdf(double x)
    {
        if (x > 8) return 1;
        if (x < -8) return 0;

        const double a1 = 0.254829592, a2 = -0.284496736, a3 = 1.421413741, a4 = -1.453152027, a5 = 1.061405429, p = 0.3275911;
        var sign = x < 0 ? -1 : 1;
        x = Math.Abs(x) / Math.Sqrt(2);
        var t = 1.0 / (1.0 + p * x);
        var erf = 1 - ((((a5 * t + a4) * t + a3) * t + a2) * t + a1) * t * Math.Exp(-x * x);
        return 0.5 * (1 + sign * erf);
    }
}
