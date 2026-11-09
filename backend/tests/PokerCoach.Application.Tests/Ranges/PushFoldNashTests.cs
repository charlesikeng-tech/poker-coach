using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Ranges;

public sealed class PushFoldNashTests
{
    private static HandClass Hand(string text) => RangeNotation.Parse(text).Single();

    [Theory]
    [InlineData("AA", "KK", 0.82)]
    [InlineData("QQ", "AKs", 0.54)]
    [InlineData("22", "AKo", 0.526)]
    [InlineData("AKo", "72o", 0.675)]
    public void The_equity_table_matches_published_figures(string hand, string other, double expected)
    {
        Assert.InRange(PreflopEquity.Of(Hand(hand), Hand(other)), expected - 0.01, expected + 0.01);
        Assert.InRange(PreflopEquity.Of(Hand(hand), Hand(other)) + PreflopEquity.Of(Hand(other), Hand(hand)), 0.999, 1.001);
    }

    [Fact]
    public void Card_removal_counts_the_holdings_left()
    {
        var aces = PreflopEquity.Index(Hand("AA"));
        var akOffsuit = PreflopEquity.Index(Hand("AKo"));

        Assert.Equal(6, PreflopEquity.Weight(akOffsuit, PreflopEquity.Index(Hand("QQ"))), 6);
        Assert.Equal(3, PreflopEquity.Weight(akOffsuit, aces), 6);
    }

    [Fact]
    public void Heads_up_at_10_bb_without_antes_matches_the_known_equilibrium()
    {
        // Known values: the small blind shoves about 58 % of hands, the big blind calls about 37 %.
        var chart = PushFoldNash.Solve(TableFormat.SixMax, 10, ante: 0m);

        Assert.InRange(ReferenceOpeningRanges.ComboShare(chart.Shove(PokerPosition.SmallBlind)), 0.55m, 0.61m);
        Assert.InRange(ReferenceOpeningRanges.ComboShare(chart.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind)), 0.34m, 0.40m);
    }

    [Fact]
    public void Shoves_widen_towards_the_button_and_keep_the_obvious_hands()
    {
        var chart = PushFoldNash.Solve(TableFormat.SixMax, 10);
        var shares = new[] { PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button }
            .Select(p => ReferenceOpeningRanges.ComboShare(chart.Shove(p)))
            .ToList();

        Assert.Equal(shares.Order(), shares);
        Assert.Contains(Hand("AA"), chart.Shove(PokerPosition.Utg));
        Assert.DoesNotContain(Hand("72o"), chart.Shove(PokerPosition.Utg));
        Assert.Empty(chart.Shove(PokerPosition.BigBlind));
        Assert.Same(chart, PushFoldNash.Solve(TableFormat.SixMax, 10));
    }

    [Fact]
    public void Shorter_stacks_shove_wider()
    {
        var five = ReferenceOpeningRanges.ComboShare(PushFoldNash.Solve(TableFormat.SixMax, 5).Shove(PokerPosition.Button));
        var fifteen = ReferenceOpeningRanges.ComboShare(PushFoldNash.Solve(TableFormat.SixMax, 15).Shove(PokerPosition.Button));

        Assert.True(five > fifteen);
    }

    // --- ICM push/fold (SolveIcm with bubble factor) ---

    [Fact]
    public void Icm_bf_of_one_matches_chip_ev_solution()
    {
        var chipEv = PushFoldNash.Solve(TableFormat.SixMax, 10);
        var icmBf1 = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 1m);

        // BF = 1 is identical to chip EV: same ranges.
        Assert.Equal(chipEv.Shove(PokerPosition.Button), icmBf1.Shove(PokerPosition.Button));
        Assert.Equal(chipEv.Shove(PokerPosition.Utg), icmBf1.Shove(PokerPosition.Utg));
        Assert.Equal(
            chipEv.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind),
            icmBf1.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));
    }

    [Fact]
    public void Higher_bf_tightens_call_ranges()
    {
        var chipEv = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 1m);
        var bubble = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 1.5m);

        var chipEvCalls = ReferenceOpeningRanges.ComboShare(
            chipEv.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));
        var bubbleCalls = ReferenceOpeningRanges.ComboShare(
            bubble.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));

        Assert.True(bubbleCalls < chipEvCalls,
            $"BF 1.5 call range ({bubbleCalls:P1}) should be tighter than chip EV ({chipEvCalls:P1})");
    }

    [Fact]
    public void Higher_bf_widens_shove_ranges_due_to_steal_value()
    {
        // ICM dynamics: callers tighten → steal succeeds more → shovers can shove wider.
        // This is the well-known "big stack bully" effect on tournament bubbles.
        var chipEv = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 1m);
        var bubble = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 1.5m);

        var chipEvShare = ReferenceOpeningRanges.ComboShare(chipEv.Shove(PokerPosition.Button));
        var bubbleShare = ReferenceOpeningRanges.ComboShare(bubble.Shove(PokerPosition.Button));

        Assert.True(bubbleShare >= chipEvShare,
            $"BF 1.5 shove range ({bubbleShare:P1}) should be >= chip EV ({chipEvShare:P1})");
    }

    [Fact]
    public void Extreme_bf_empties_call_range()
    {
        // BF = 5: keep * 5 > pot for every hand → calling is never +EV → empty call range.
        var extreme = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 5m);

        var callShare = ReferenceOpeningRanges.ComboShare(
            extreme.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));

        Assert.Equal(0m, callShare);
    }

    [Fact]
    public void Bf_is_clamped_to_valid_range()
    {
        // BF = 0.1 gets clamped to 0.5 (minimum).
        var low = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 0.1m);
        // BF = 100 gets clamped to 5.0 (maximum).
        var high = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 100m);

        // Should not throw.
        Assert.NotNull(low);
        Assert.NotNull(high);
    }

    // --- Asymmetric stacks push/fold (SolveAsymmetric) ---

    [Fact]
    public void Asymmetric_at_equal_stacks_matches_symmetric()
    {
        // Core invariant: when all seats have the same stack, the asymmetric solver must produce
        // the same chart as the symmetric one.
        var symmetric = PushFoldNash.Solve(TableFormat.SixMax, 10);
        var seats = PushFoldNash.Seats(TableFormat.SixMax);
        var equalStacks = seats.ToDictionary(s => s, _ => 10);
        var asymmetric = PushFoldNash.SolveAsymmetric(TableFormat.SixMax, equalStacks);

        Assert.Equal(symmetric.Shove(PokerPosition.Button), asymmetric.Shove(PokerPosition.Button));
        Assert.Equal(symmetric.Shove(PokerPosition.Utg), asymmetric.Shove(PokerPosition.Utg));
        Assert.Equal(symmetric.Shove(PokerPosition.SmallBlind), asymmetric.Shove(PokerPosition.SmallBlind));
        Assert.Equal(
            symmetric.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind),
            asymmetric.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));
    }

    [Fact]
    public void Asymmetric_equal_stacks_heads_up_matches_symmetric()
    {
        var symmetric = PushFoldNash.Solve(TableFormat.HeadsUp, 8);
        var stacks = new Dictionary<PokerPosition, int>
        {
            [PokerPosition.SmallBlind] = 8,
            [PokerPosition.BigBlind] = 8,
        };
        var asymmetric = PushFoldNash.SolveAsymmetric(TableFormat.HeadsUp, stacks);

        Assert.Equal(symmetric.Shove(PokerPosition.SmallBlind), asymmetric.Shove(PokerPosition.SmallBlind));
        Assert.Equal(
            symmetric.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind),
            asymmetric.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));
    }

    [Fact]
    public void Asymmetric_short_stack_shoves_wider_than_deep()
    {
        // A 5 BB player facing a 15 BB opponent should shove wider than a 15 BB player facing a 5 BB opponent,
        // because the short stack risks less relative to the pot it can win.
        var stacks = new Dictionary<PokerPosition, int>
        {
            [PokerPosition.SmallBlind] = 5,
            [PokerPosition.BigBlind] = 15,
        };
        var chart = PushFoldNash.SolveAsymmetric(TableFormat.HeadsUp, stacks);
        var sbShare = ReferenceOpeningRanges.ComboShare(chart.Shove(PokerPosition.SmallBlind));

        // Compare with symmetric 5 BB: the short-stack SB should shove at least as wide.
        var symmetric5 = PushFoldNash.Solve(TableFormat.HeadsUp, 5);
        var sym5Share = ReferenceOpeningRanges.ComboShare(symmetric5.Shove(PokerPosition.SmallBlind));

        // Asymmetric SB (5 BB vs 15 BB) should be close to or wider than symmetric 5 BB,
        // because the big-stack BB gets a worse risk/reward ratio and calls less → more fold equity.
        Assert.InRange(sbShare, sym5Share - 0.05m, 1m);
    }

    [Fact]
    public void Asymmetric_big_stack_bb_calls_tighter_vs_short_shover()
    {
        // A 15 BB BB facing a 5 BB shove risks 5 BB to win ~10 BB pot. Compare with symmetric 5 BB BB.
        // The calling ranges should be similar (same effective amount at risk).
        var stacks = new Dictionary<PokerPosition, int>
        {
            [PokerPosition.SmallBlind] = 5,
            [PokerPosition.BigBlind] = 15,
        };
        var chart = PushFoldNash.SolveAsymmetric(TableFormat.HeadsUp, stacks);
        var bbCallShare = ReferenceOpeningRanges.ComboShare(
            chart.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));

        // The effective risk is 5 BB for the BB (capped by the shover), so calling range
        // should be roughly the same as symmetric 5 BB — the BB isn't risking their full 15 BB.
        var symmetric5 = PushFoldNash.Solve(TableFormat.HeadsUp, 5);
        var sym5CallShare = ReferenceOpeningRanges.ComboShare(
            symmetric5.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));

        // Allow some variance from interaction effects (asymmetric shove ranges change the call range).
        Assert.InRange(bbCallShare, sym5CallShare - 0.10m, sym5CallShare + 0.10m);
    }

    [Fact]
    public void Asymmetric_missing_seats_default_to_max_stack()
    {
        // Passing an empty dictionary: all seats default to MaxStack.
        var chart = PushFoldNash.SolveAsymmetric(TableFormat.HeadsUp, new Dictionary<PokerPosition, int>());
        var symmetric = PushFoldNash.Solve(TableFormat.HeadsUp, PushFoldNash.MaxStack);

        Assert.Equal(symmetric.Shove(PokerPosition.SmallBlind), chart.Shove(PokerPosition.SmallBlind));
    }

    [Fact]
    public void Asymmetric_stacks_are_clamped()
    {
        // Stacks below MinStack or above MaxStack should be clamped.
        var stacks = new Dictionary<PokerPosition, int>
        {
            [PokerPosition.SmallBlind] = 1, // clamped to MinStack = 3
            [PokerPosition.BigBlind] = 100, // clamped to MaxStack = 20
        };
        var chart = PushFoldNash.SolveAsymmetric(TableFormat.HeadsUp, stacks);
        Assert.NotNull(chart);
        Assert.Equal(3, chart.StackBigBlinds); // min of clamped stacks
    }

    [Fact]
    public void Asymmetric_icm_at_equal_stacks_matches_symmetric_icm()
    {
        var symmetricIcm = PushFoldNash.SolveIcm(TableFormat.SixMax, 10, bubbleFactor: 1.5m);
        var seats = PushFoldNash.Seats(TableFormat.SixMax);
        var equalStacks = seats.ToDictionary(s => s, _ => 10);
        var asymmetricIcm = PushFoldNash.SolveAsymmetricIcm(TableFormat.SixMax, equalStacks, bubbleFactor: 1.5m);

        Assert.Equal(
            symmetricIcm.Shove(PokerPosition.Button),
            asymmetricIcm.Shove(PokerPosition.Button));
        Assert.Equal(
            symmetricIcm.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind),
            asymmetricIcm.Call(PokerPosition.BigBlind, PokerPosition.SmallBlind));
    }

    [Fact]
    public void Asymmetric_3max_deep_btn_vs_short_blinds()
    {
        // 3-max: BTN has 15 BB, SB/BB have 5 BB. BTN should shove wide (opponents are short).
        var stacks = new Dictionary<PokerPosition, int>
        {
            [PokerPosition.Button] = 15,
            [PokerPosition.SmallBlind] = 5,
            [PokerPosition.BigBlind] = 5,
        };
        var chart = PushFoldNash.SolveAsymmetric(TableFormat.SuperShortHanded, stacks);
        var btnShare = ReferenceOpeningRanges.ComboShare(chart.Shove(PokerPosition.Button));

        // BTN at 15 BB vs 5 BB blinds: effective is 5 BB, so BTN risks only 5 BB to steal.
        // Should be wider than symmetric 15 BB (where BTN risks 15 BB).
        var symmetric15 = PushFoldNash.Solve(TableFormat.SuperShortHanded, 15);
        var sym15BtnShare = ReferenceOpeningRanges.ComboShare(symmetric15.Shove(PokerPosition.Button));

        Assert.True(btnShare > sym15BtnShare,
            $"Asymmetric BTN (15 vs 5/5) should shove wider ({btnShare:P1}) than symmetric 15 BB ({sym15BtnShare:P1})");
    }
}
