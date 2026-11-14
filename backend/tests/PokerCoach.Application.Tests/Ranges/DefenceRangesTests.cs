using PokerCoach.Application.Ranges;
using PokerCoach.Application.Statistics;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Ranges;

public sealed class ReferenceDefenceRangesTests
{
    private static decimal Share(DefenceReference r) => ReferenceOpeningRanges.ComboShare(r.Call) + ReferenceOpeningRanges.ComboShare(r.ThreeBet);

    [Fact]
    public void No_hand_is_both_called_and_3bet_and_premiums_are_always_3bet()
    {
        Assert.All(ReferenceDefenceRanges.All, r =>
        {
            Assert.Empty(r.Call.Intersect(r.ThreeBet));
            Assert.Contains(r.ThreeBet, h => h.ToString() == "AA");
            Assert.Contains(r.ThreeBet, h => h.ToString() == "AKs");
        });
    }

    [Fact]
    public void The_big_blind_defends_wider_as_the_opener_gets_later()
    {
        var shares = new[] { PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind }
            .Select(o => Share(ReferenceDefenceRanges.For(StackBand.Deep, TableFormat.FullRing, PokerPosition.BigBlind, o)!))
            .ToList();

        Assert.Equal(shares.Order(), shares);
        Assert.InRange(shares[0], 0.15m, 0.35m);
        Assert.InRange(shares[3], 0.45m, 0.75m);
    }

    [Fact]
    public void References_cover_15_bb_and_more_and_go_by_distance_to_the_button()
    {
        // Short (15–25 BB) is now covered; only push/fold (<15 BB) returns null.
        Assert.NotNull(ReferenceDefenceRanges.For(StackBand.Short, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.Button));
        Assert.Null(ReferenceDefenceRanges.For(StackBand.Push, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.Button));

        // Mid and deep share the same reference (same instance).
        Assert.Same(
            ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.Button),
            ReferenceDefenceRanges.For(StackBand.Deep, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.Button));

        // Short has a different reference than mid/deep (tighter calls, wider reshoves).
        Assert.NotSame(
            ReferenceDefenceRanges.For(StackBand.Short, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.Button),
            ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.Button));

        // A 6-max UTG opens like a full-ring lojack: the big blind defends against a middle seat.
        Assert.Same(
            ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.Lojack),
            ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.SixMax, PokerPosition.BigBlind, PokerPosition.Utg));

        // An early seat facing an earlier open has no reference written.
        Assert.Null(ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.FullRing, PokerPosition.Utg2, PokerPosition.Utg));
    }

    [Fact]
    public void Hu_bb_vs_sb_defence_is_wider_than_6max_bb_vs_sb()
    {
        var hu = ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.HeadsUp, PokerPosition.BigBlind, PokerPosition.SmallBlind);
        var sixMax = ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.SixMax, PokerPosition.BigBlind, PokerPosition.SmallBlind);

        Assert.NotNull(hu);
        Assert.NotNull(sixMax);

        var huShare = Share(hu);
        var sixMaxShare = Share(sixMax);
        Assert.True(huShare > sixMaxShare,
            $"HU BB vs SB defence ({huShare:P0}) should be wider than 6-max ({sixMaxShare:P0})");
    }

    [Fact]
    public void Three_max_bb_vs_btn_defence_exists_and_no_overlap()
    {
        var reference = ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.SuperShortHanded, PokerPosition.BigBlind, PokerPosition.Button);
        Assert.NotNull(reference);
        Assert.Empty(reference.Call.Intersect(reference.ThreeBet));
        Assert.Contains(reference.ThreeBet, h => h.ToString() == "AA");
    }

    [Fact]
    public void Three_max_sb_vs_btn_defence_exists_and_no_overlap()
    {
        var reference = ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.SuperShortHanded, PokerPosition.SmallBlind, PokerPosition.Button);
        Assert.NotNull(reference);
        Assert.Empty(reference.Call.Intersect(reference.ThreeBet));
    }

    [Fact]
    public void Hu_defence_uses_format_specific_reference_not_6max()
    {
        // The HU BB vs SB entry should be different from the standard 6-max/FR BB vs SB.
        var hu = ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.HeadsUp, PokerPosition.BigBlind, PokerPosition.SmallBlind);
        var fr = ReferenceDefenceRanges.For(StackBand.Mid, TableFormat.FullRing, PokerPosition.BigBlind, PokerPosition.SmallBlind);

        Assert.NotNull(hu);
        Assert.NotNull(fr);
        // HU should have wider 3-bet range than FR (SB opens wider → defend wider).
        Assert.True(ReferenceOpeningRanges.ComboShare(hu.ThreeBet) >= ReferenceOpeningRanges.ComboShare(fr.ThreeBet),
            "HU 3-bet range should be at least as wide as FR");
    }

    [Fact]
    public void Short_reshove_is_wider_than_deep_3bet_for_every_spot()
    {
        // At 15–25 BB the reshove (all-in) carries extra fold equity: reshove must be at least as wide
        // as the deep 3-bet for every written spot. Regression guard for the +1 pair rank rule.
        var spots = new (PokerPosition Defender, PokerPosition Opener)[]
        {
            (PokerPosition.BigBlind, PokerPosition.Utg),
            (PokerPosition.BigBlind, PokerPosition.Hijack),
            (PokerPosition.BigBlind, PokerPosition.Cutoff),
            (PokerPosition.BigBlind, PokerPosition.Button),
            (PokerPosition.BigBlind, PokerPosition.SmallBlind),
            (PokerPosition.SmallBlind, PokerPosition.Utg),
            (PokerPosition.SmallBlind, PokerPosition.Hijack),
            (PokerPosition.SmallBlind, PokerPosition.Cutoff),
            (PokerPosition.SmallBlind, PokerPosition.Button),
            (PokerPosition.Button, PokerPosition.Utg),
            (PokerPosition.Button, PokerPosition.Hijack),
            (PokerPosition.Button, PokerPosition.Cutoff),
            (PokerPosition.Cutoff, PokerPosition.Utg),
            (PokerPosition.Cutoff, PokerPosition.Hijack),
            (PokerPosition.Hijack, PokerPosition.Utg),
            (PokerPosition.Hijack, PokerPosition.Hijack),
        };

        foreach (var (defender, opener) in spots)
        {
            var deep = ReferenceDefenceRanges.For(StackBand.Deep, TableFormat.FullRing, defender, opener);
            var shortRef = ReferenceDefenceRanges.For(StackBand.Short, TableFormat.FullRing, defender, opener);
            if (deep is null || shortRef is null) continue;

            var deepReshove = ReferenceOpeningRanges.ComboShare(deep.ThreeBet);
            var shortReshove = ReferenceOpeningRanges.ComboShare(shortRef.ThreeBet);
            Assert.True(shortReshove >= deepReshove,
                $"{defender} vs {opener}: short reshove ({shortReshove:P1}) must be >= deep 3-bet ({deepReshove:P1})");
        }
    }

    [Fact]
    public void Short_stack_total_defence_is_narrower_than_deep()
    {
        // Lower SPR reduces the value of speculative flats: total defence shrinks.
        var deepBbVsSb = ReferenceDefenceRanges.For(StackBand.Deep, TableFormat.SixMax, PokerPosition.BigBlind, PokerPosition.SmallBlind);
        var shortBbVsSb = ReferenceDefenceRanges.For(StackBand.Short, TableFormat.SixMax, PokerPosition.BigBlind, PokerPosition.SmallBlind);

        Assert.NotNull(deepBbVsSb);
        Assert.NotNull(shortBbVsSb);

        var deepTotal = Share(deepBbVsSb);
        var shortTotal = Share(shortBbVsSb);
        Assert.True(shortTotal < deepTotal,
            $"Short total defence ({shortTotal:P1}) should be narrower than deep ({deepTotal:P1})");
    }

    [Fact]
    public void Short_bb_defends_wider_as_the_opener_gets_later()
    {
        var shares = new[] { PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind }
            .Select(o => Share(ReferenceDefenceRanges.For(StackBand.Short, TableFormat.FullRing, PokerPosition.BigBlind, o)!))
            .ToList();

        Assert.Equal(shares.Order(), shares);
    }

    [Fact]
    public void Short_hu_reshove_is_wider_than_standard_short_bb_vs_sb()
    {
        // HU SB opens ~80%, so BB reshove is much wider than 6-max SB-open reshove.
        var hu = ReferenceDefenceRanges.For(StackBand.Short, TableFormat.HeadsUp, PokerPosition.BigBlind, PokerPosition.SmallBlind);
        var sixMax = ReferenceDefenceRanges.For(StackBand.Short, TableFormat.SixMax, PokerPosition.BigBlind, PokerPosition.SmallBlind);

        Assert.NotNull(hu);
        Assert.NotNull(sixMax);

        var huReshove = ReferenceOpeningRanges.ComboShare(hu.ThreeBet);
        var sixMaxReshove = ReferenceOpeningRanges.ComboShare(sixMax.ThreeBet);
        Assert.True(huReshove > sixMaxReshove,
            $"HU short reshove ({huReshove:P1}) should be wider than 6-max ({sixMaxReshove:P1})");
    }

    [Fact]
    public void Short_3max_bb_vs_btn_exists_and_no_overlap()
    {
        var reference = ReferenceDefenceRanges.For(StackBand.Short, TableFormat.SuperShortHanded, PokerPosition.BigBlind, PokerPosition.Button);
        Assert.NotNull(reference);
        Assert.Empty(reference.Call.Intersect(reference.ThreeBet));
        Assert.Contains(reference.ThreeBet, h => h.ToString() == "AA");
    }
}

public sealed class ReferenceVsThreeBetRangesTests
{
    [Fact]
    public void No_hand_is_both_called_and_4bet()
    {
        Assert.All(ReferenceVsThreeBetRanges.All, r =>
        {
            Assert.Empty(r.Call.Intersect(r.FourBet));
            Assert.Contains(r.FourBet, h => h.ToString() == "AA");
        });
    }

    [Fact]
    public void Hu_sb_vs_bb_3bet_exists_and_continues_wide()
    {
        var reference = ReferenceVsThreeBetRanges.For(StackBand.Mid, TableFormat.HeadsUp, PokerPosition.SmallBlind, PokerPosition.BigBlind);
        Assert.NotNull(reference);
        Assert.Empty(reference.Call.Intersect(reference.FourBet));
        Assert.Contains(reference.FourBet, h => h.ToString() == "AA");
        Assert.Contains(reference.FourBet, h => h.ToString() == "AKs");
        // HU SB should call wider than multiway (IP advantage + wide open).
        Assert.True(reference.Call.Count > 10, "HU SB should call at least 10 hand classes vs BB 3-bet");
    }

    [Fact]
    public void Three_max_btn_vs_sb_and_bb_3bet_exist()
    {
        var vsSb = ReferenceVsThreeBetRanges.For(StackBand.Mid, TableFormat.SuperShortHanded, PokerPosition.Button, PokerPosition.SmallBlind);
        var vsBb = ReferenceVsThreeBetRanges.For(StackBand.Mid, TableFormat.SuperShortHanded, PokerPosition.Button, PokerPosition.BigBlind);

        Assert.NotNull(vsSb);
        Assert.NotNull(vsBb);
        Assert.Empty(vsSb.Call.Intersect(vsSb.FourBet));
        Assert.Empty(vsBb.Call.Intersect(vsBb.FourBet));
    }
}

public sealed class DefenceRangeServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Counts_are_summed_per_defender_opener_and_hand_next_to_the_reference()
    {
        var store = new Store(
            new DefenceHoldingCount(PokerPosition.BigBlind, PokerPosition.Button, 6, 6, "AhKd", 3, 0, 3),
            new DefenceHoldingCount(PokerPosition.BigBlind, PokerPosition.Button, 6, 6, "KsAc", 1, 1, 0),
            new DefenceHoldingCount(PokerPosition.BigBlind, PokerPosition.Button, 6, 6, "7h2c", 4, 0, 0),
            new DefenceHoldingCount(PokerPosition.BigBlind, PokerPosition.Cutoff, 6, 6, "QsJs", 2, 2, 0),
            // Unreadable: left out, not guessed. Another format: not in this view.
            new DefenceHoldingCount(PokerPosition.BigBlind, PokerPosition.Button, 6, 6, "??", 5, 5, 0),
            new DefenceHoldingCount(PokerPosition.BigBlind, PokerPosition.Button, 9, 9, "AhKd", 7, 7, 0));

        var result = await new DefenceRangeService(store, new NoPending(), new NoCustomRanges()).GetAsync(Guid.NewGuid(), TableFormat.SixMax, StackBand.Mid, null, null, null, null, Ct);

        // 6-max: UTG faced by four seats, then the hijack by three… 15 pairs.
        Assert.Equal(15, result.Pairs.Count);
        var selected = result.Selected;
        Assert.Equal((PokerPosition.BigBlind, PokerPosition.Button), (selected.Pair.Defender, selected.Pair.Opener));
        // Pair counts include all spots (even unreadable hero cards): 3+1+4+5=13 dealt, 0+1+0+5=6 calls, 3 three-bets.
        Assert.Equal((13, 6, 3), (selected.Pair.Dealt, selected.Pair.Calls, selected.Pair.ThreeBets));
        Assert.Equal(0.6923m, selected.Pair.DefenceRate.Rate);

        var ako = selected.Cells.Single(c => c.Hand.ToString() == "AKo");
        Assert.Equal((4, 1, 3, DefenceAction.ThreeBet), (ako.Dealt, ako.Calls, ako.ThreeBets, ako.Reference));
        Assert.Equal(DefenceAction.Fold, selected.Cells.Single(c => c.Hand.ToString() == "72o").Reference);
        Assert.NotNull(selected.CallNotation);
        Assert.Equal((15, 7), (result.SpotsByFormat[TableFormat.SixMax], result.SpotsByFormat[TableFormat.FullRing]));
    }

    [Fact]
    public async Task Short_stack_spot_has_counts_and_a_reference()
    {
        var store = new Store(new DefenceHoldingCount(PokerPosition.SmallBlind, PokerPosition.Button, 6, 6, "AhKd", 1, 0, 1));

        var result = await new DefenceRangeService(store, new NoPending(), new NoCustomRanges()).GetAsync(
            Guid.NewGuid(), TableFormat.SixMax, StackBand.Short, PokerPosition.SmallBlind, PokerPosition.Button, null, null, Ct);

        Assert.Equal(PokerPosition.SmallBlind, result.Selected.Pair.Defender);
        Assert.True(result.Selected.Pair.HasReference);
    }

    [Fact]
    public async Task Push_fold_spot_has_no_reference()
    {
        var store = new Store(new DefenceHoldingCount(PokerPosition.SmallBlind, PokerPosition.Button, 6, 6, "AhKd", 1, 0, 1));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            new DefenceRangeService(store, new NoPending(), new NoCustomRanges()).GetAsync(
                Guid.NewGuid(), TableFormat.SixMax, StackBand.Push, PokerPosition.SmallBlind, PokerPosition.Button, null, null, Ct));
    }

    private sealed class Store(params DefenceHoldingCount[] counts) : IRangeReadStore
    {
        public Task<IReadOnlyList<DefenceHoldingCount>> CountDefencesAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DefenceHoldingCount>>(counts);

        public Task<IReadOnlyList<DefencePairCount>> CountDefencePairsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DefencePairCount>>(
                counts.Select(c => new DefencePairCount(c.Position, c.Opener, c.MaxSeats, c.PlayersDealt, c.Dealt, c.Calls, c.ThreeBets)).ToList());

        public Task<IReadOnlyList<OpeningHoldingCount>> CountOpeningsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<VsThreeBetPairCount>> CountVsThreeBetPairsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VsThreeBetPairCount>>([]);

        public Task<IReadOnlyList<VsThreeBetHoldingCount>> CountVsThreeBetsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class NoCustomRanges : ICustomRangeStore
    {
        public Task<CustomOpeningRange?> FindOpeningAsync(Guid userId, TableFormat format, StackBand band, PokerPosition position, GameType gameType, CancellationToken ct) => Task.FromResult<CustomOpeningRange?>(null);
        public Task<IReadOnlyList<CustomOpeningRange>> ListOpeningsAsync(Guid userId, TableFormat format, StackBand band, GameType gameType, CancellationToken ct) => Task.FromResult<IReadOnlyList<CustomOpeningRange>>([]);
        public Task SaveOpeningAsync(CustomOpeningRange range, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> DeleteOpeningAsync(Guid userId, TableFormat format, StackBand band, PokerPosition position, GameType gameType, CancellationToken ct) => Task.FromResult(false);
        public Task<CustomDefenceRange?> FindDefenceAsync(Guid userId, TableFormat format, StackBand band, PokerPosition defender, PokerPosition opener, GameType gameType, CancellationToken ct) => Task.FromResult<CustomDefenceRange?>(null);
        public Task<IReadOnlyList<CustomDefenceRange>> ListDefencesAsync(Guid userId, TableFormat format, StackBand band, GameType gameType, CancellationToken ct) => Task.FromResult<IReadOnlyList<CustomDefenceRange>>([]);
        public Task SaveDefenceAsync(CustomDefenceRange range, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> DeleteDefenceAsync(Guid userId, TableFormat format, StackBand band, PokerPosition defender, PokerPosition opener, GameType gameType, CancellationToken ct) => Task.FromResult(false);
    }

    private sealed class NoPending : IStatisticsReadStore
    {
        public Task<int> CountPendingAsync(Guid userId, int factsVersion, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<IReadOnlyList<(PokerPosition? Position, HeroStatCounts Counts)>> CountByPositionAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<StatisticsSample> CountTournamentsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<FormatCounts> CountByFormatAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<(DateOnly Month, HeroStatCounts Counts)>> CountByMonthAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
