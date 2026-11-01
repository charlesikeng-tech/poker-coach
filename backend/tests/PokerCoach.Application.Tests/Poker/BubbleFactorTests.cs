using PokerCoach.Domain.Poker;

namespace PokerCoach.Application.Tests.Poker;

public sealed class BubbleFactorTests
{
    [Fact]
    public void Equal_stacks_on_bubble_give_bf_above_one()
    {
        // 4 players, equal stacks, top 3 paid: classic bubble.
        decimal[] stacks = [1000, 1000, 1000, 1000];
        decimal[] payouts = [50, 30, 20];

        var result = BubbleFactor.Compute(stacks, payouts, heroIndex: 0);

        Assert.True(result.Factor > 1m, $"BF should be > 1 on bubble, got {result.Factor}");
        Assert.True(result.ChipEvMultiplier < 1m, $"CEV multiplier should be < 1");
        Assert.InRange(result.IcmEquity, 20m, 30m); // Each player has ~25 in ICM equity
    }

    [Fact]
    public void Chip_leader_has_higher_bf_than_short_stack()
    {
        // The chip leader has MORE ICM equity to lose and diminishing gains from doubling
        // → higher BF → should play tighter.
        decimal[] stacks = [3000, 1000, 500, 500];
        decimal[] payouts = [50, 30, 20];

        var leader = BubbleFactor.Compute(stacks, payouts, heroIndex: 0);
        var shortStack = BubbleFactor.Compute(stacks, payouts, heroIndex: 2);

        Assert.True(leader.Factor > shortStack.Factor,
            $"Chip leader BF ({leader.Factor}) should be > short stack BF ({shortStack.Factor})");
    }

    [Fact]
    public void Winner_take_all_gives_bf_close_to_one()
    {
        // WTA: ICM = chip EV, so BF ≈ 1 for equal stacks.
        decimal[] stacks = [2500, 2500];
        decimal[] payouts = [100, 0];

        var result = BubbleFactor.Compute(stacks, payouts, heroIndex: 0);

        Assert.InRange(result.Factor, 0.9m, 1.1m);
    }

    [Fact]
    public void Icm_equity_after_double_up_is_higher()
    {
        decimal[] stacks = [1000, 1000, 1000, 1000];
        decimal[] payouts = [50, 30, 20];

        var result = BubbleFactor.Compute(stacks, payouts, heroIndex: 0);

        Assert.True(result.IcmIfDoubleUp > result.IcmEquity,
            $"ICM after double-up ({result.IcmIfDoubleUp}) should be > current ({result.IcmEquity})");
    }

    [Fact]
    public void Factor_and_multiplier_are_reciprocals()
    {
        decimal[] stacks = [2000, 1500, 1000, 500];
        decimal[] payouts = [50, 30, 20];

        var result = BubbleFactor.Compute(stacks, payouts, heroIndex: 1);

        // ChipEvMultiplier ≈ 1 / Factor (small rounding difference because Factor is rounded to 2dp
        // before the test divides, while the code divides then rounds to 4dp).
        var approx = 1m / result.Factor;
        Assert.InRange(result.ChipEvMultiplier, approx - 0.001m, approx + 0.001m);
    }

    [Fact]
    public void Throws_on_invalid_hero_index()
    {
        decimal[] stacks = [1000, 1000];
        decimal[] payouts = [60, 40];

        Assert.Throws<ArgumentOutOfRangeException>(() => BubbleFactor.Compute(stacks, payouts, heroIndex: 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => BubbleFactor.Compute(stacks, payouts, heroIndex: -1));
    }

    [Fact]
    public void Throws_on_single_player()
    {
        decimal[] stacks = [5000];
        decimal[] payouts = [100];

        Assert.Throws<ArgumentOutOfRangeException>(() => BubbleFactor.Compute(stacks, payouts, heroIndex: 0));
    }

    [Fact]
    public void Flat_payout_gives_max_bf()
    {
        // All players get the same prize: doubling up gains 0 ICM (prizes are equal anyway),
        // but losing costs everything → BF = infinity, capped at 99.
        decimal[] stacks = [1000, 1000, 1000];
        decimal[] payouts = [33.33m, 33.33m, 33.33m];

        var result = BubbleFactor.Compute(stacks, payouts, heroIndex: 0);

        Assert.Equal(99m, result.Factor);
    }

    [Fact]
    public void Steep_payout_bubble_gives_high_bf()
    {
        // 5 players left, top 3 paid, big prize gap.
        decimal[] stacks = [2000, 2000, 2000, 2000, 2000];
        decimal[] payouts = [50, 30, 20];

        var result = BubbleFactor.Compute(stacks, payouts, heroIndex: 0);

        Assert.True(result.Factor > 1.3m, $"Expected BF > 1.3 near a steep bubble, got {result.Factor}");
    }
}
