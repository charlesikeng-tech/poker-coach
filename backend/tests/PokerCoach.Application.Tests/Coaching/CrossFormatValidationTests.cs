using PokerCoach.Application.Coaching;
using PokerCoach.Application.Opponents;
using PokerCoach.Application.Statistics;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tests.Coaching;

/// <summary>
/// Phase 6 validation: exercises BuildFacts/Facts across all game formats to verify
/// that strategic data (ICM, Nash, opening ranges, sizing, bounty) is injected correctly.
/// </summary>
public sealed class CrossFormatValidationTests
{
    #region Tournament Debrief — ICM routing

    [Fact]
    public void Tournament_debrief_MTT_6max_has_no_ICM()
    {
        var detail = MakeTournamentDetail(TableFormat.SixMax, TournamentSubFormat.Mtt);
        var facts = TournamentDebriefService.Facts(detail, MomentAt(30m), []);

        Assert.DoesNotContain("ICM context:", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Tournament_debrief_SNG_3max_has_medium_ICM()
    {
        var detail = MakeTournamentDetail(TableFormat.SuperShortHanded, TournamentSubFormat.Sng);
        var facts = TournamentDebriefService.Facts(detail, MomentAt(30m), []);

        Assert.Contains("ICM context:", facts, StringComparison.Ordinal);
        Assert.Contains("Pressure: Medium", facts, StringComparison.Ordinal);
        Assert.Contains("1.40", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Tournament_debrief_Spin_3max_has_low_ICM()
    {
        var detail = MakeTournamentDetail(TableFormat.SuperShortHanded, TournamentSubFormat.Spin);
        var facts = TournamentDebriefService.Facts(detail, MomentAt(30m), []);

        Assert.Contains("ICM context:", facts, StringComparison.Ordinal);
        Assert.Contains("Pressure: Low", facts, StringComparison.Ordinal);
        Assert.Contains("1.15", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Tournament_debrief_bounty_includes_bounty_note()
    {
        var detail = MakeTournamentDetail(TableFormat.SixMax, TournamentSubFormat.Mtt, isBounty: true);
        var facts = TournamentDebriefService.Facts(detail, [], []);

        Assert.Contains("Bounties: this is a bounty tournament", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Tournament_debrief_non_bounty_omits_bounty_note()
    {
        var detail = MakeTournamentDetail(TableFormat.SixMax, TournamentSubFormat.Mtt, isBounty: false);
        var facts = TournamentDebriefService.Facts(detail, [], []);

        Assert.DoesNotContain("Bounties:", facts, StringComparison.Ordinal);
    }

    #endregion

    #region Tournament Debrief — Strategic references

    [Fact]
    public void Tournament_debrief_short_stack_moment_gets_Nash_reference()
    {
        var detail = MakeTournamentDetail(TableFormat.SixMax, TournamentSubFormat.Mtt);
        var moments = MomentAt(8m, PokerPosition.Button); // 8 BB — push/fold territory
        var facts = TournamentDebriefService.Facts(detail, moments, []);

        Assert.Contains("Nash push/fold reference", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Tournament_debrief_deep_stack_moment_gets_opening_range_and_sizing()
    {
        var detail = MakeTournamentDetail(TableFormat.SixMax, TournamentSubFormat.Mtt);
        var moments = MomentAt(50m, PokerPosition.Button); // 50 BB — deep stack
        var facts = TournamentDebriefService.Facts(detail, moments, []);

        Assert.Contains("Reference open from BTN", facts, StringComparison.Ordinal);
        Assert.Contains("Reference open sizing from BTN", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Tournament_debrief_BB_moment_gets_no_opening_reference()
    {
        var detail = MakeTournamentDetail(TableFormat.SixMax, TournamentSubFormat.Mtt);
        var moments = MomentAt(50m, PokerPosition.BigBlind);
        var facts = TournamentDebriefService.Facts(detail, moments, []);

        Assert.DoesNotContain("Reference open from BB", facts, StringComparison.Ordinal);
        Assert.DoesNotContain("Nash push/fold", facts, StringComparison.Ordinal);
    }

    #endregion

    #region Spin Session Debrief

    [Fact]
    public void Spin_debrief_includes_ICM_context()
    {
        var session = MakeSpinSession(tableSize: 3);
        var facts = SpinSessionDebriefService.Facts(session, []);

        Assert.Contains("ICM context:", facts, StringComparison.Ordinal);
        Assert.Contains("3-max Spin", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Spin_debrief_short_stack_moment_gets_Nash()
    {
        var session = MakeSpinSession(tableSize: 3);
        var moment = new SpinDebriefMoment("M1", Guid.NewGuid(), Guid.NewGuid(), PokerPosition.Button, "AhKs", 7m, -7m);
        var facts = SpinSessionDebriefService.Facts(session, [moment]);

        Assert.Contains("Nash push/fold reference at BTN 7BB", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Spin_debrief_HU_has_no_ICM()
    {
        var session = MakeSpinSession(tableSize: 2);
        var facts = SpinSessionDebriefService.Facts(session, []);

        Assert.DoesNotContain("ICM context:", facts, StringComparison.Ordinal);
    }

    #endregion

    #region Cash Session Debrief

    [Fact]
    public void Cash_debrief_6max_deep_moment_gets_range_and_sizing()
    {
        var hands = MakeCashHands(maxSeats: 6);
        var moment = new CashDebriefMoment("M1", Guid.NewGuid(), 200, PokerPosition.Cutoff, "QsJd", 100m, 25m);
        var facts = CashSessionDebriefService.Facts(new DateOnly(2026, 11, 1), hands, [moment]);

        Assert.Contains("Reference open from CO", facts, StringComparison.Ordinal);
        Assert.Contains("Reference open sizing from CO", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Cash_debrief_fullring_deep_moment_gets_range_and_sizing()
    {
        var hands = MakeCashHands(maxSeats: 9);
        var moment = new CashDebriefMoment("M1", Guid.NewGuid(), 200, PokerPosition.Button, "AhAs", 100m, 50m);
        var facts = CashSessionDebriefService.Facts(new DateOnly(2026, 11, 1), hands, [moment]);

        Assert.Contains("Reference open from BTN", facts, StringComparison.Ordinal);
        Assert.Contains("full ring", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Cash_debrief_BB_moment_gets_no_opening_reference()
    {
        var hands = MakeCashHands(maxSeats: 6);
        var moment = new CashDebriefMoment("M1", Guid.NewGuid(), 200, PokerPosition.BigBlind, "7h6h", 100m, -20m);
        var facts = CashSessionDebriefService.Facts(new DateOnly(2026, 11, 1), hands, [moment]);

        Assert.DoesNotContain("Reference open", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Cash_debrief_HU_deep_moment_gets_min_raise_sizing()
    {
        // HU standard: min-raise (2 BB), not the default 2.2 BB.
        var hands = MakeCashHands(maxSeats: 2);
        var moment = new CashDebriefMoment("M1", Guid.NewGuid(), 200, PokerPosition.SmallBlind, "AhKd", 100m, 30m);
        var facts = CashSessionDebriefService.Facts(new DateOnly(2026, 11, 1), hands, [moment]);

        Assert.Contains("raise to 2 BB", facts, StringComparison.Ordinal);
    }

    #endregion

    #region Opponent Coaching — GameType routing

    [Fact]
    public void Opponent_with_tournaments_reports_tournament_context()
    {
        var detail = MakeOpponentDetail(distinctTournaments: 5);
        var facts = OpponentCoachService.BuildFacts(detail);

        Assert.Contains("5 tournament(s)", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Opponent_with_zero_tournaments_is_cash_player()
    {
        var detail = MakeOpponentDetail(distinctTournaments: 0);
        var facts = OpponentCoachService.BuildFacts(detail);

        Assert.Contains("0 tournament(s)", facts, StringComparison.Ordinal);
    }

    #endregion

    #region Phase Strategy — format-aware ranges

    [Fact]
    public void Phase_strategy_6max_includes_reference_ranges()
    {
        var facts = PhaseStrategyService.BuildFacts(MakePhaseStrategyFacts(TableFormat.SixMax));

        Assert.Contains("Reference opening ranges (Deep stack):", facts, StringComparison.Ordinal);
        Assert.Contains("CO:", facts, StringComparison.Ordinal);
        Assert.Contains("BTN:", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Phase_strategy_3max_includes_reference_ranges()
    {
        var facts = PhaseStrategyService.BuildFacts(MakePhaseStrategyFacts(TableFormat.SuperShortHanded));

        Assert.Contains("Reference opening ranges", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Phase_strategy_small_sample_shows_warning()
    {
        var phasesFacts = new PhaseStrategyService.PhaseStrategyFacts(
            600,
            [
                new PhaseStrategyService.PhaseFacts(TournamentPhase.Early, 400, [], []),
                new PhaseStrategyService.PhaseFacts(TournamentPhase.Middle, 150, [], []),
                new PhaseStrategyService.PhaseFacts(TournamentPhase.Late, 50, [], []),
            ],
            TableFormat.SixMax);

        var facts = PhaseStrategyService.BuildFacts(phasesFacts);

        // Late phase has 50 hands < 200 → warning
        Assert.Contains("⚠ Small sample", facts, StringComparison.Ordinal);
    }

    #endregion

    #region Classification — format-aware thresholds

    [Fact]
    public void Classification_6max_and_3max_differ_for_same_stats()
    {
        // A player with 35% VPIP, 25% PFR is a LAG at 6-max but a TAG at 3-max.
        var stats = MakeStats(vpipRate: 0.35m, pfrRate: 0.25m);

        var type6Max = stats.Classify(TableFormat.SixMax);
        var type3Max = stats.Classify(TableFormat.SuperShortHanded);

        // At 6-max with VPIP 35% PFR 25%, gap=10% <= LagGap 10% and VPIP > LagVpip 25% → LAG
        // Unless shark catches first (VPIP 18-28%, gap ≤6%, AF>40%); 35% > 28% so not shark → LAG
        Assert.Equal(PlayerType.Lag, type6Max);
        // At 3-max VPIP 35% is within TAG range (25-38%) and gap 10% > TagGap 8% → may not be TAG
        // Actually gap 10% <= LagGap 18% and VPIP > LagVpip 35% → could be LAG at 3-max if VPIP > 35%
        // VPIP 35% is NOT > 35% (LagVpip) → not LAG. Check TAG: 25-38%, gap 10% > 8% → not TAG. Unknown.
        Assert.NotEqual(type6Max, type3Max);
    }

    [Fact]
    public void Classification_requires_minimum_hands()
    {
        var stats = new OpponentStats(Hands: 10, Vpip: 5, Pfr: 4, RfiOpportunity: 5, Rfi: 2,
            StealOpportunity: 3, Steal: 1, ThreeBetOpportunity: 4, ThreeBet: 1,
            FoldToThreeBetOpportunity: 2, FoldToThreeBet: 1, SawFlop: 5,
            CbetFlopOpportunity: 2, CbetFlop: 1, FoldToCbetFlopOpportunity: 2, FoldToCbetFlop: 1,
            WentToShowdown: 3, WonAtShowdown: 2, PostflopAggressive: 3, PostflopDecisions: 8);

        Assert.Equal(PlayerType.Unknown, stats.Classify(TableFormat.SixMax));
    }

    #endregion

    #region Helpers

    private static TournamentDetail MakeTournamentDetail(
        TableFormat format,
        TournamentSubFormat subFormat,
        bool isBounty = false)
    {
        var tid = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 11, 1, 20, 0, 0, TimeSpan.Zero);
        var result = new TournamentResult(TournamentResultStatus.Known, 1, 5m, 0m, 0m, -5m);
        var tournament = new TournamentListItem(tid, "Test MTT", start, "EUR", 5m, 120, 42, 30, result, PokerRoom.Winamax);
        var stack = Enumerable.Range(1, 30)
            .Select(i => new StackPoint(i, start.AddMinutes(i), (i / 10) + 1, 20_000, 100m - i * 2, null))
            .ToList();

        return new TournamentDetail(
            tournament, "NL Hold'em", "Regular", null, subFormat, isBounty,
            TimeSpan.FromMinutes(30), stack, [], EmptyStatLine(), 0, null,
            format);
    }

    private static IReadOnlyList<DebriefMoment> MomentAt(decimal stackBb, PokerPosition position = PokerPosition.Button) =>
    [
        new("M1", Guid.NewGuid(), 3, position, "AhKd", stackBb, -stackBb / 2, -0.5m, KeyMomentStage.Showdown, null),
    ];

    private static SpinSessionData MakeSpinSession(int tableSize)
    {
        var summary = new SpinSessionSummary(
            Guid.NewGuid(),
            new DateTimeOffset(2026, 11, 1, 20, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 1, 21, 0, 0, TimeSpan.Zero),
            60, 10, 150, 2m, "EUR", -3m, -15m, 40m, tableSize, PokerRoom.Winamax);

        return new SpinSessionData(summary, []);
    }

    private static IReadOnlyList<CashHandSummary> MakeCashHands(int maxSeats, int count = 50)
    {
        var start = new DateTimeOffset(2026, 11, 1, 20, 0, 0, TimeSpan.Zero);
        return Enumerable.Range(0, count)
            .Select(i => new CashHandSummary(
                Guid.NewGuid(), start.AddMinutes(i), 200, maxSeats, i % 2 == 0 ? 5m : -3m, 100m,
                PokerPosition.Button, "AhKd", null, PokerRoom.Winamax))
            .ToList();
    }

    private static OpponentDetail MakeOpponentDetail(int distinctTournaments)
    {
        var stats = new OpponentStats(
            Hands: 200, Vpip: 60, Pfr: 40,
            RfiOpportunity: 60, Rfi: 15,
            StealOpportunity: 30, Steal: 10,
            ThreeBetOpportunity: 40, ThreeBet: 8,
            FoldToThreeBetOpportunity: 20, FoldToThreeBet: 12,
            SawFlop: 80,
            CbetFlopOpportunity: 30, CbetFlop: 20,
            FoldToCbetFlopOpportunity: 25, FoldToCbetFlop: 10,
            WentToShowdown: 40, WonAtShowdown: 22,
            PostflopAggressive: 25, PostflopDecisions: 50);

        return new OpponentDetail(
            Guid.NewGuid(), "TestVillain", PokerRoom.Winamax, "hero", stats,
            stats.Classify(TableFormat.SixMax), null, [],
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, distinctTournaments, TableFormat.SixMax);
    }

    private static PhaseStrategyService.PhaseStrategyFacts MakePhaseStrategyFacts(TableFormat format) => new(
        1500,
        [
            new PhaseStrategyService.PhaseFacts(TournamentPhase.Early, 600, [], []),
            new PhaseStrategyService.PhaseFacts(TournamentPhase.Middle, 500, [], []),
            new PhaseStrategyService.PhaseFacts(TournamentPhase.Late, 400, [], []),
        ],
        format);

    private static OpponentStats MakeStats(decimal vpipRate, decimal pfrRate)
    {
        const int hands = 200;
        return new OpponentStats(
            Hands: hands, Vpip: (int)(vpipRate * hands), Pfr: (int)(pfrRate * hands),
            RfiOpportunity: 80, Rfi: 20,
            StealOpportunity: 40, Steal: 15,
            ThreeBetOpportunity: 30, ThreeBet: 6,
            FoldToThreeBetOpportunity: 15, FoldToThreeBet: 8,
            SawFlop: 60,
            CbetFlopOpportunity: 20, CbetFlop: 14,
            FoldToCbetFlopOpportunity: 15, FoldToCbetFlop: 6,
            WentToShowdown: 30, WonAtShowdown: 16,
            PostflopAggressive: 30, PostflopDecisions: 60);
    }

    private static StatLine EmptyStatLine()
    {
        var z = new StatRate(0, 0, null);
        return new StatLine(0, z, z, z, z, z, z, z, z, z, z, null, z, z, z, z, z, z, z, z, z, z, null, null, null, z, z, null);
    }

    #endregion
}
