namespace PokerCoach.Domain.Poker;

/// <param name="Factor">BF ratio: &gt;1 means play tighter than chip EV, 1 = chip EV neutral.</param>
/// <param name="IcmEquity">Hero's current ICM equity.</param>
/// <param name="IcmIfDoubleUp">Hero's ICM equity after doubling up (smallest opponent eliminated).</param>
/// <param name="ChipEvMultiplier">Multiply chip EV thresholds by this to approximate ICM-correct play (= 1 / BF).</param>
public sealed record BubbleFactorResult(
    decimal Factor,
    decimal IcmEquity,
    decimal IcmIfDoubleUp,
    decimal ChipEvMultiplier);

/// <summary>
/// Bubble factor: how much more it costs (in ICM $) to lose your stack than it gains to double it.
/// BF = ICM_loss_if_busted / ICM_gain_if_doubled. A BF of 1.5 means losing your stack costs 50 % more
/// in tournament equity than doubling it gains — you should play tighter than chip EV suggests.
/// </summary>
public static class BubbleFactor
{
    /// <param name="stacks">Chip stacks, hero at <paramref name="heroIndex"/>.</param>
    /// <param name="payouts">Prize per finishing position (1st at index 0).</param>
    /// <param name="heroIndex">Hero's index in <paramref name="stacks"/>.</param>
    public static BubbleFactorResult Compute(ReadOnlySpan<decimal> stacks, ReadOnlySpan<decimal> payouts, int heroIndex)
    {
        var n = stacks.Length;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(heroIndex, n, nameof(heroIndex));
        ArgumentOutOfRangeException.ThrowIfNegative(heroIndex, nameof(heroIndex));
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 2, nameof(stacks));

        // Current ICM equities.
        var equitiesNow = IcmCalculator.Calculate(stacks, payouts);
        var icmNow = equitiesNow[heroIndex];

        // Simulate double-up: hero takes chips from the smallest remaining opponent.
        var victim = SmallestOpponent(stacks, heroIndex);
        var doubled = stacks.ToArray();
        var gained = doubled[victim];
        doubled[heroIndex] += gained;
        doubled[victim] = 0;

        // Remove the eliminated player and recalculate.
        var reducedStacks = new List<decimal>(n - 1);
        var newHeroIndex = -1;
        for (var i = 0; i < n; i++)
        {
            if (i == victim) continue;
            if (i == heroIndex) newHeroIndex = reducedStacks.Count;
            reducedStacks.Add(doubled[i]);
        }

        var equitiesAfter = IcmCalculator.Calculate(reducedStacks.ToArray(), payouts);
        var icmAfter = equitiesAfter[newHeroIndex];

        var icmGain = icmAfter - icmNow;
        var icmLoss = icmNow; // Hero goes to 0 → loses all ICM equity.

        // Guard: if gain is zero or negative (very deep stack, little to gain), cap BF at a high value.
        var bf = icmGain > 0 ? icmLoss / icmGain : 99m;
        bf = Math.Min(bf, 99m);
        bf = Math.Max(bf, 0.01m);

        var multiplier = bf > 0 ? Math.Round(1m / bf, 4) : 0m;

        return new BubbleFactorResult(
            Math.Round(bf, 2),
            Math.Round(icmNow, 4),
            Math.Round(icmAfter, 4),
            multiplier);
    }

    private static int SmallestOpponent(ReadOnlySpan<decimal> stacks, int heroIndex)
    {
        var min = decimal.MaxValue;
        var index = -1;
        for (var i = 0; i < stacks.Length; i++)
        {
            if (i != heroIndex && stacks[i] > 0 && stacks[i] < min)
            {
                min = stacks[i];
                index = i;
            }
        }

        return index;
    }
}
