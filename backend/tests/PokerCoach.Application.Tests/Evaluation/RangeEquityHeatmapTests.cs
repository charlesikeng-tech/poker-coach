using PokerCoach.Domain.Poker;

namespace PokerCoach.Application.Tests.Evaluation;

public sealed class RangeEquityHeatmapTests
{
    private static readonly Random Rng = new(42);

    [Fact]
    public void ComputePerClass_returns_NaN_for_classes_not_in_range()
    {
        // AA = index 0, KK = index 14
        var ranges = new List<IReadOnlyList<int>>
        {
            new List<int> { 0 },
            new List<int> { 14 },
        };

        var result = RangeEquity.ComputePerClass(ranges, [], heroPlayer: 0, totalIterations: 5_000, Rng);

        Assert.False(double.IsNaN(result[0])); // AA is in range
        Assert.True(double.IsNaN(result[14])); // KK is not in hero's range
        Assert.True(double.IsNaN(result[100])); // random class not in range
    }

    [Fact]
    public void ComputePerClass_AA_vs_KK_around_80_percent()
    {
        // AA (index 0) vs KK (index 14): AA should win ~80–82%.
        var ranges = new List<IReadOnlyList<int>>
        {
            new List<int> { 0 },
            new List<int> { 14 },
        };

        var result = RangeEquity.ComputePerClass(ranges, [], heroPlayer: 0, totalIterations: 20_000, Rng);

        Assert.InRange(result[0], 0.75, 0.88);
    }

    [Fact]
    public void ComputePerClass_returns_values_for_each_class_in_multi_hand_range()
    {
        // Hero has AA (0) and KK (14), villain has QQ (28).
        var ranges = new List<IReadOnlyList<int>>
        {
            new List<int> { 0, 14 },
            new List<int> { 28 },
        };

        var result = RangeEquity.ComputePerClass(ranges, [], heroPlayer: 0, totalIterations: 20_000, Rng);

        // AA vs QQ ≈ 81%, KK vs QQ ≈ 81%
        Assert.False(double.IsNaN(result[0]));
        Assert.False(double.IsNaN(result[14]));
        Assert.InRange(result[0], 0.75, 0.88);
        Assert.InRange(result[14], 0.75, 0.88);
    }

    [Fact]
    public void ComputePerClass_hero_player_1_works()
    {
        // Player 0 has AA, player 1 (hero) has KK.
        var ranges = new List<IReadOnlyList<int>>
        {
            new List<int> { 0 },
            new List<int> { 14 },
        };

        var result = RangeEquity.ComputePerClass(ranges, [], heroPlayer: 1, totalIterations: 20_000, Rng);

        // KK vs AA ≈ 18–20%
        Assert.False(double.IsNaN(result[14]));
        Assert.InRange(result[14], 0.12, 0.25);
    }

    [Fact]
    public void ClassComboCount_returns_correct_counts()
    {
        // AA (index 0) = pair = 6 combos
        Assert.Equal(6, RangeEquity.ClassComboCount(0));
        // AKs (index 1) = suited = 4 combos
        Assert.Equal(4, RangeEquity.ClassComboCount(1));
        // AKo (index 13) = offsuit = 12 combos
        Assert.Equal(12, RangeEquity.ClassComboCount(13));
    }

    [Fact]
    public void ComputePerClass_empty_range_returns_all_NaN()
    {
        var ranges = new List<IReadOnlyList<int>>
        {
            new List<int>(),
            new List<int> { 0 },
        };

        var result = RangeEquity.ComputePerClass(ranges, [], heroPlayer: 0, totalIterations: 5_000, Rng);

        Assert.All(result, v => Assert.True(double.IsNaN(v)));
    }
}
