using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Domain.Poker.Leaks;

/// <summary>Statistics a leak can be found on. Values travel in the API: never rename.</summary>
public enum LeakStat
{
    Vpip,
    Pfr,
    VpipPfrGap,
    Rfi,
    Limp,
    Steal,
    ThreeBet,
    FoldToThreeBet,
    CbetFlop,
    WentToShowdown,
    WonAtShowdown,
    FoldToCbetFlop,
    CbetTurn,
    CheckRaiseFlop,
    WonWhenSawFlop,
    PostflopAggression,
    FoldToCbetTurn,
    DonkBetFlop,
    ProbeBetTurn,
    Squeeze,
    CbetRiver,
    FoldToCbetRiver,

    // Sizing leaks: the measured value is a continuous average (pot fraction), not a rate.
    CbetFlopSizing,
    CbetTurnSizing,
    CbetRiverSizing,
}

/// <summary>
/// The range a sound player's rate falls in, for one statistic and optionally one position. Rates are
/// ratios (0.22 = 22 %).
/// </summary>
public sealed record ReferenceRange(LeakStat Stat, PokerPosition? Position, decimal Min, decimal Max);

/// <summary>
/// Reference ranges, version 7 (ADR-0007; 2 adds the postflop statistics; 3 adds fold to turn c-bet,
/// donk bet, probe bet; 4 adds squeeze; 5 adds river c-bet and fold to river c-bet; 6 adds dedicated
/// full-ring sets — prior versions applied 6-max ranges to full-ring, under-reporting preflop leaks;
/// 7 adds stakes-differentiated sets for super short-handed (3-max) and heads-up — prior versions used
/// a single stakes-independent set per format):
/// usual figures for solid regulars in online MTTs and cash games, with 15+ big blinds. They are
/// conventions to compare against, not truths; they will become adjustable, then derived from the
/// platform's players.
/// </summary>
public static class ReferenceRanges
{
    public const int Version = 8;

    /// <summary>Hands with fewer big blinds are push/fold poker: other references would apply.</summary>
    public const decimal MinStackBigBlinds = 15m;

    /// <summary>Returns the reference ranges for the given stakes level, game type and table format.</summary>
    public static IReadOnlyList<ReferenceRange> For(StakesLevel stakes, GameType gameType, TableFormat? format = null) =>
        format switch
        {
            // HU and 3-max: stakes-differentiated since v7. Game type is ignored: cash 3-max/HU is rare
            // and the lowest (widest) set is a reasonable approximation for no-ICM play.
            TableFormat.HeadsUp => stakes switch
            {
                StakesLevel.Mid => MidStakesMttHeadsUp,
                StakesLevel.High => HighStakesMttHeadsUp,
                _ => LowStakesMttHeadsUp,
            },
            TableFormat.SuperShortHanded => stakes switch
            {
                StakesLevel.Mid => MidStakesMttSuperShortHanded,
                StakesLevel.High => HighStakesMttSuperShortHanded,
                _ => LowStakesMttSuperShortHanded,
            },
            TableFormat.FullRing => (stakes, gameType) switch
            {
                (StakesLevel.Mid, GameType.CashGame) => MidStakesCashFullRing,
                (StakesLevel.Mid, _) => MidStakesMttFullRing,
                (StakesLevel.High, GameType.CashGame) => HighStakesCashFullRing,
                (StakesLevel.High, _) => HighStakesMttFullRing,
                (_, GameType.CashGame) => LowStakesCashFullRing,
                _ => LowStakesMttFullRing,
            },
            // SixMax (explicit) and null (auto-detected or unspecified): the 6-max-calibrated defaults.
            _ => (stakes, gameType) switch
            {
                (StakesLevel.Mid, GameType.CashGame) => MidStakesCash,
                (StakesLevel.Mid, _) => MidStakesMtt,
                (StakesLevel.High, GameType.CashGame) => HighStakesCash,
                (StakesLevel.High, _) => HighStakesMtt,
                (_, GameType.CashGame) => LowStakesCash,
                _ => LowStakesMtt,
            },
        };

    public static readonly IReadOnlyList<ReferenceRange> LowStakesMtt =
    [
        new(LeakStat.Vpip, null, 0.18m, 0.28m),
        new(LeakStat.Pfr, null, 0.14m, 0.23m),
        // Calling a lot more than raising: the passive-player leak, independent of the overall level.
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.08m),
        new(LeakStat.Limp, null, 0.00m, 0.05m),
        new(LeakStat.Steal, null, 0.30m, 0.48m),
        new(LeakStat.ThreeBet, null, 0.05m, 0.11m),
        new(LeakStat.FoldToThreeBet, null, 0.40m, 0.62m),
        new(LeakStat.CbetFlop, null, 0.50m, 0.75m),
        new(LeakStat.WentToShowdown, null, 0.24m, 0.33m),
        new(LeakStat.WonAtShowdown, null, 0.48m, 0.60m),

        // Postflop (version 2). Folding too often to c-bets is the classic exploitable leak at these stakes;
        // giving up on the turn and never check-raising make a player easy to bluff and easy to play against.
        new(LeakStat.FoldToCbetFlop, null, 0.35m, 0.55m),
        new(LeakStat.CbetTurn, null, 0.40m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.05m, 0.15m),
        new(LeakStat.WonWhenSawFlop, null, 0.42m, 0.54m),
        // Bets and raises over bets, raises, calls and folds after the flop.
        new(LeakStat.PostflopAggression, null, 0.35m, 0.52m),
        // Folding the turn after calling the flop c-bet: the classic "call one and done" pattern.
        new(LeakStat.FoldToCbetTurn, null, 0.38m, 0.55m),
        // Betting into the preflop raiser: usually a fundamental mistake at these stakes.
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.08m),
        // Betting when the PFR checks back the flop: punishing the missed c-bet.
        new(LeakStat.ProbeBetTurn, null, 0.25m, 0.40m),
        // Re-raising when facing one raise with at least one caller already in the pot (version 4).
        new(LeakStat.Squeeze, null, 0.03m, 0.08m),
        // Triple barrel: continuing the aggression story on the river after c-betting flop and turn (version 5).
        new(LeakStat.CbetRiver, null, 0.35m, 0.55m),
        // Folding to the third barrel: the river is polarised, so folding too often or too rarely is exploitable.
        new(LeakStat.FoldToCbetRiver, null, 0.40m, 0.58m),

        // Sizing leaks (version 8): average c-bet size as a fraction of pot. Low stakes use larger flop sizes.
        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.45m),
        new(LeakStat.CbetTurnSizing, null, 0.50m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.55m, 0.80m),

        // Opening ranges widen towards the button.
        new(LeakStat.Rfi, PokerPosition.Utg, 0.11m, 0.20m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.12m, 0.21m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.13m, 0.22m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.15m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.18m, 0.28m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.24m, 0.36m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.35m, 0.52m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.28m, 0.50m),
    ];

    /// <summary>
    /// Usual figures for solid regulars in low-stakes online 6-max cash games (NL10–NL25, 100 BB deep).
    /// Deeper stacks and no ICM shift ranges compared to MTTs: wider opens, more 3-betting, lower c-bet
    /// frequencies, and more postflop play.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceRange> LowStakesCash =
    [
        new(LeakStat.Vpip, null, 0.21m, 0.28m),
        new(LeakStat.Pfr, null, 0.17m, 0.24m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.06m),
        new(LeakStat.Limp, null, 0.00m, 0.03m),
        new(LeakStat.Steal, null, 0.35m, 0.52m),
        new(LeakStat.ThreeBet, null, 0.07m, 0.12m),
        new(LeakStat.FoldToThreeBet, null, 0.45m, 0.60m),
        new(LeakStat.CbetFlop, null, 0.45m, 0.68m),
        new(LeakStat.WentToShowdown, null, 0.24m, 0.31m),
        new(LeakStat.WonAtShowdown, null, 0.50m, 0.58m),

        new(LeakStat.FoldToCbetFlop, null, 0.35m, 0.50m),
        new(LeakStat.CbetTurn, null, 0.40m, 0.58m),
        new(LeakStat.CheckRaiseFlop, null, 0.06m, 0.14m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.54m),
        new(LeakStat.PostflopAggression, null, 0.38m, 0.52m),
        new(LeakStat.FoldToCbetTurn, null, 0.35m, 0.50m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.05m),
        new(LeakStat.ProbeBetTurn, null, 0.28m, 0.42m),
        new(LeakStat.Squeeze, null, 0.04m, 0.09m),
        new(LeakStat.CbetRiver, null, 0.38m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.38m, 0.55m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.40m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.60m, 0.80m),

        // 6-max cash RFI: wider than MTT at every seat (no ICM, deeper stacks).
        new(LeakStat.Rfi, PokerPosition.Utg, 0.15m, 0.22m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.16m, 0.23m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.17m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.19m, 0.27m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.22m, 0.30m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.27m, 0.38m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.42m, 0.56m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.32m, 0.52m),
    ];

    /// <summary>
    /// Mid-stakes online MTTs (€50–100). Players are tighter preflop, more aggressive postflop,
    /// and 3-bet/fold-to-3-bet ranges are better calibrated than at low stakes.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceRange> MidStakesMtt =
    [
        new(LeakStat.Vpip, null, 0.20m, 0.27m),
        new(LeakStat.Pfr, null, 0.16m, 0.23m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.06m),
        new(LeakStat.Limp, null, 0.00m, 0.03m),
        new(LeakStat.Steal, null, 0.33m, 0.50m),
        new(LeakStat.ThreeBet, null, 0.07m, 0.12m),
        new(LeakStat.FoldToThreeBet, null, 0.42m, 0.58m),
        new(LeakStat.CbetFlop, null, 0.48m, 0.70m),
        new(LeakStat.WentToShowdown, null, 0.23m, 0.31m),
        new(LeakStat.WonAtShowdown, null, 0.50m, 0.60m),

        new(LeakStat.FoldToCbetFlop, null, 0.38m, 0.52m),
        new(LeakStat.CbetTurn, null, 0.42m, 0.60m),
        new(LeakStat.CheckRaiseFlop, null, 0.06m, 0.14m),
        new(LeakStat.WonWhenSawFlop, null, 0.43m, 0.54m),
        new(LeakStat.PostflopAggression, null, 0.38m, 0.52m),
        new(LeakStat.FoldToCbetTurn, null, 0.36m, 0.52m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.05m),
        new(LeakStat.ProbeBetTurn, null, 0.28m, 0.42m),
        new(LeakStat.Squeeze, null, 0.04m, 0.09m),
        new(LeakStat.CbetRiver, null, 0.38m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.38m, 0.55m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.38m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.6m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.12m, 0.19m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.13m, 0.20m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.14m, 0.21m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.17m, 0.25m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.20m, 0.30m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.27m, 0.38m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.38m, 0.54m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.30m, 0.50m),
    ];

    /// <summary>Mid-stakes online 6-max cash games (NL50–NL100).</summary>
    public static readonly IReadOnlyList<ReferenceRange> MidStakesCash =
    [
        new(LeakStat.Vpip, null, 0.22m, 0.27m),
        new(LeakStat.Pfr, null, 0.18m, 0.24m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.05m),
        new(LeakStat.Limp, null, 0.00m, 0.02m),
        new(LeakStat.Steal, null, 0.38m, 0.54m),
        new(LeakStat.ThreeBet, null, 0.08m, 0.13m),
        new(LeakStat.FoldToThreeBet, null, 0.42m, 0.57m),
        new(LeakStat.CbetFlop, null, 0.42m, 0.65m),
        new(LeakStat.WentToShowdown, null, 0.23m, 0.30m),
        new(LeakStat.WonAtShowdown, null, 0.51m, 0.59m),

        new(LeakStat.FoldToCbetFlop, null, 0.36m, 0.48m),
        new(LeakStat.CbetTurn, null, 0.42m, 0.58m),
        new(LeakStat.CheckRaiseFlop, null, 0.07m, 0.15m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.54m),
        new(LeakStat.PostflopAggression, null, 0.40m, 0.53m),
        new(LeakStat.FoldToCbetTurn, null, 0.34m, 0.48m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.04m),
        new(LeakStat.ProbeBetTurn, null, 0.30m, 0.44m),
        new(LeakStat.Squeeze, null, 0.05m, 0.10m),
        new(LeakStat.CbetRiver, null, 0.40m, 0.56m),
        new(LeakStat.FoldToCbetRiver, null, 0.36m, 0.52m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.35m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.6m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.16m, 0.22m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.17m, 0.23m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.18m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.20m, 0.28m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.24m, 0.32m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.30m, 0.40m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.44m, 0.58m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.34m, 0.52m),
    ];

    /// <summary>
    /// High-stakes online MTTs (€200+). Tighter ranges from early positions, wider steals,
    /// higher 3-bet frequency, and more postflop aggression. Players exploit imbalances aggressively.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceRange> HighStakesMtt =
    [
        new(LeakStat.Vpip, null, 0.21m, 0.27m),
        new(LeakStat.Pfr, null, 0.18m, 0.24m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.05m),
        new(LeakStat.Limp, null, 0.00m, 0.02m),
        new(LeakStat.Steal, null, 0.36m, 0.52m),
        new(LeakStat.ThreeBet, null, 0.08m, 0.13m),
        new(LeakStat.FoldToThreeBet, null, 0.40m, 0.55m),
        new(LeakStat.CbetFlop, null, 0.45m, 0.65m),
        new(LeakStat.WentToShowdown, null, 0.22m, 0.30m),
        new(LeakStat.WonAtShowdown, null, 0.51m, 0.61m),

        new(LeakStat.FoldToCbetFlop, null, 0.38m, 0.50m),
        new(LeakStat.CbetTurn, null, 0.44m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.07m, 0.16m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.55m),
        new(LeakStat.PostflopAggression, null, 0.40m, 0.54m),
        new(LeakStat.FoldToCbetTurn, null, 0.35m, 0.50m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.04m),
        new(LeakStat.ProbeBetTurn, null, 0.30m, 0.44m),
        new(LeakStat.Squeeze, null, 0.05m, 0.10m),
        new(LeakStat.CbetRiver, null, 0.40m, 0.58m),
        new(LeakStat.FoldToCbetRiver, null, 0.36m, 0.52m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.35m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.65m, 0.85m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.12m, 0.18m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.13m, 0.19m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.14m, 0.20m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.18m, 0.26m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.22m, 0.32m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.28m, 0.40m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.40m, 0.56m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.32m, 0.52m),
    ];

    // ──────────────────────────────────────────────────────────────────────────
    // Heads-up sets (version 7). Two players, SB = BTN. The dynamics are fundamentally different from
    // multi-way tables: VPIP and PFR are much higher, steal is meaningless, and donk-betting is a
    // legitimate strategy. At higher stakes, opponents' ranges tighten and postflop precision increases.
    // ──────────────────────────────────────────────────────────────────────────

    /// <summary>Low-stakes HU Spin/SNG (€1–10). Wide preflop ranges, exploitable postflop tendencies.</summary>
    public static readonly IReadOnlyList<ReferenceRange> LowStakesMttHeadsUp =
    [
        new(LeakStat.Vpip, null, 0.65m, 0.82m),
        new(LeakStat.Pfr, null, 0.55m, 0.72m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.12m),
        // BTN (=SB) open-limp is a standard, solver-approved strategy in HU.
        new(LeakStat.Limp, null, 0.00m, 0.20m),
        // Steal is not meaningful in HU (every open is a "steal").
        new(LeakStat.ThreeBet, null, 0.12m, 0.20m),
        new(LeakStat.FoldToThreeBet, null, 0.48m, 0.65m),
        new(LeakStat.CbetFlop, null, 0.50m, 0.75m),
        new(LeakStat.WentToShowdown, null, 0.28m, 0.42m),
        new(LeakStat.WonAtShowdown, null, 0.46m, 0.58m),

        new(LeakStat.FoldToCbetFlop, null, 0.32m, 0.50m),
        new(LeakStat.CbetTurn, null, 0.38m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.08m, 0.20m),
        new(LeakStat.WonWhenSawFlop, null, 0.42m, 0.56m),
        new(LeakStat.PostflopAggression, null, 0.38m, 0.56m),
        new(LeakStat.FoldToCbetTurn, null, 0.35m, 0.52m),
        // Donk-betting is a viable strategy in HU (wider range than multi-way).
        new(LeakStat.DonkBetFlop, null, 0.08m, 0.25m),
        new(LeakStat.ProbeBetTurn, null, 0.30m, 0.48m),
        // Squeeze does not exist in HU (only 2 players).
        new(LeakStat.CbetRiver, null, 0.35m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.38m, 0.56m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.45m),
        new(LeakStat.CbetTurnSizing, null, 0.5m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.55m, 0.8m),

        // Only one opening position: SB (= BTN).
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.65m, 0.85m),
    ];

    /// <summary>Mid-stakes HU Spin/SNG (€10–50). Tighter preflop, sharper 3-bet/fold frequencies.</summary>
    public static readonly IReadOnlyList<ReferenceRange> MidStakesMttHeadsUp =
    [
        new(LeakStat.Vpip, null, 0.62m, 0.78m),
        new(LeakStat.Pfr, null, 0.54m, 0.70m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.10m),
        new(LeakStat.Limp, null, 0.00m, 0.18m),
        new(LeakStat.ThreeBet, null, 0.13m, 0.21m),
        new(LeakStat.FoldToThreeBet, null, 0.46m, 0.62m),
        new(LeakStat.CbetFlop, null, 0.48m, 0.72m),
        new(LeakStat.WentToShowdown, null, 0.27m, 0.40m),
        new(LeakStat.WonAtShowdown, null, 0.48m, 0.59m),

        new(LeakStat.FoldToCbetFlop, null, 0.33m, 0.48m),
        new(LeakStat.CbetTurn, null, 0.40m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.09m, 0.20m),
        new(LeakStat.WonWhenSawFlop, null, 0.43m, 0.56m),
        new(LeakStat.PostflopAggression, null, 0.40m, 0.57m),
        new(LeakStat.FoldToCbetTurn, null, 0.34m, 0.50m),
        new(LeakStat.DonkBetFlop, null, 0.06m, 0.22m),
        new(LeakStat.ProbeBetTurn, null, 0.32m, 0.48m),
        new(LeakStat.CbetRiver, null, 0.37m, 0.56m),
        new(LeakStat.FoldToCbetRiver, null, 0.37m, 0.54m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.38m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.6m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.65m, 0.82m),
    ];

    /// <summary>High-stakes HU Spin/SNG (€50+). Near-GTO preflop, precise sizings, less exploitable postflop.</summary>
    public static readonly IReadOnlyList<ReferenceRange> HighStakesMttHeadsUp =
    [
        new(LeakStat.Vpip, null, 0.60m, 0.75m),
        new(LeakStat.Pfr, null, 0.52m, 0.68m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.08m),
        new(LeakStat.Limp, null, 0.00m, 0.15m),
        new(LeakStat.ThreeBet, null, 0.14m, 0.22m),
        new(LeakStat.FoldToThreeBet, null, 0.44m, 0.60m),
        new(LeakStat.CbetFlop, null, 0.46m, 0.68m),
        new(LeakStat.WentToShowdown, null, 0.26m, 0.38m),
        new(LeakStat.WonAtShowdown, null, 0.49m, 0.60m),

        new(LeakStat.FoldToCbetFlop, null, 0.34m, 0.47m),
        new(LeakStat.CbetTurn, null, 0.42m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.10m, 0.21m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.57m),
        new(LeakStat.PostflopAggression, null, 0.42m, 0.58m),
        new(LeakStat.FoldToCbetTurn, null, 0.33m, 0.48m),
        new(LeakStat.DonkBetFlop, null, 0.05m, 0.18m),
        new(LeakStat.ProbeBetTurn, null, 0.34m, 0.50m),
        new(LeakStat.CbetRiver, null, 0.38m, 0.56m),
        new(LeakStat.FoldToCbetRiver, null, 0.36m, 0.52m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.35m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.65m, 0.85m),

        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.64m, 0.80m),
    ];

    // ──────────────────────────────────────────────────────────────────────────
    // Super short-handed (3-max) sets (version 7). BTN, SB, BB. Wider than 6-max, tighter than HU.
    // ICM pressure is significant: one elimination changes the payout structure. At higher stakes,
    // opponents exploit ICM more precisely — preflop ranges tighten, 3-bet/fold calibration improves,
    // and postflop aggression increases.
    // ──────────────────────────────────────────────────────────────────────────

    /// <summary>Low-stakes 3-max Spin/SNG (€1–10). Wider preflop, exploitable postflop leaks.</summary>
    public static readonly IReadOnlyList<ReferenceRange> LowStakesMttSuperShortHanded =
    [
        new(LeakStat.Vpip, null, 0.38m, 0.54m),
        new(LeakStat.Pfr, null, 0.30m, 0.46m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.10m),
        new(LeakStat.Limp, null, 0.00m, 0.15m),
        new(LeakStat.Steal, null, 0.45m, 0.68m),
        new(LeakStat.ThreeBet, null, 0.08m, 0.15m),
        new(LeakStat.FoldToThreeBet, null, 0.42m, 0.60m),
        new(LeakStat.CbetFlop, null, 0.48m, 0.72m),
        new(LeakStat.WentToShowdown, null, 0.26m, 0.38m),
        new(LeakStat.WonAtShowdown, null, 0.46m, 0.58m),

        new(LeakStat.FoldToCbetFlop, null, 0.34m, 0.52m),
        new(LeakStat.CbetTurn, null, 0.40m, 0.60m),
        new(LeakStat.CheckRaiseFlop, null, 0.06m, 0.16m),
        new(LeakStat.WonWhenSawFlop, null, 0.42m, 0.55m),
        new(LeakStat.PostflopAggression, null, 0.36m, 0.54m),
        new(LeakStat.FoldToCbetTurn, null, 0.36m, 0.52m),
        new(LeakStat.DonkBetFlop, null, 0.02m, 0.12m),
        new(LeakStat.ProbeBetTurn, null, 0.28m, 0.44m),
        new(LeakStat.Squeeze, null, 0.04m, 0.12m),
        new(LeakStat.CbetRiver, null, 0.36m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.38m, 0.55m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.45m),
        new(LeakStat.CbetTurnSizing, null, 0.5m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.55m, 0.8m),

        // BTN opens very wide; SB opens wide when BTN folds.
        new(LeakStat.Rfi, PokerPosition.Button, 0.50m, 0.72m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.35m, 0.58m),
    ];

    /// <summary>
    /// Mid-stakes 3-max Spin/SNG (€10–50). Tighter preflop, better ICM awareness: fold-to-3-bet
    /// narrows, c-bet frequencies decrease (opponents defend more), and postflop aggression rises.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceRange> MidStakesMttSuperShortHanded =
    [
        new(LeakStat.Vpip, null, 0.36m, 0.50m),
        new(LeakStat.Pfr, null, 0.30m, 0.44m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.08m),
        new(LeakStat.Limp, null, 0.00m, 0.12m),
        new(LeakStat.Steal, null, 0.48m, 0.68m),
        new(LeakStat.ThreeBet, null, 0.09m, 0.16m),
        new(LeakStat.FoldToThreeBet, null, 0.42m, 0.57m),
        new(LeakStat.CbetFlop, null, 0.46m, 0.68m),
        new(LeakStat.WentToShowdown, null, 0.25m, 0.36m),
        new(LeakStat.WonAtShowdown, null, 0.48m, 0.59m),

        new(LeakStat.FoldToCbetFlop, null, 0.36m, 0.50m),
        new(LeakStat.CbetTurn, null, 0.42m, 0.60m),
        new(LeakStat.CheckRaiseFlop, null, 0.07m, 0.17m),
        new(LeakStat.WonWhenSawFlop, null, 0.43m, 0.56m),
        new(LeakStat.PostflopAggression, null, 0.38m, 0.55m),
        new(LeakStat.FoldToCbetTurn, null, 0.35m, 0.50m),
        new(LeakStat.DonkBetFlop, null, 0.02m, 0.10m),
        new(LeakStat.ProbeBetTurn, null, 0.30m, 0.45m),
        new(LeakStat.Squeeze, null, 0.05m, 0.13m),
        new(LeakStat.CbetRiver, null, 0.38m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.37m, 0.53m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.38m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.6m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.Button, 0.52m, 0.70m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.38m, 0.56m),
    ];

    /// <summary>
    /// High-stakes 3-max Spin/SNG (€50+). Near-GTO preflop construction, precise ICM adjustments,
    /// aggressive postflop play exploiting opponents' capped ranges. Smaller VPIP-PFR gap, higher
    /// check-raise and probe-bet frequencies.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceRange> HighStakesMttSuperShortHanded =
    [
        new(LeakStat.Vpip, null, 0.34m, 0.48m),
        new(LeakStat.Pfr, null, 0.28m, 0.42m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.07m),
        new(LeakStat.Limp, null, 0.00m, 0.10m),
        new(LeakStat.Steal, null, 0.50m, 0.68m),
        new(LeakStat.ThreeBet, null, 0.10m, 0.17m),
        new(LeakStat.FoldToThreeBet, null, 0.40m, 0.55m),
        new(LeakStat.CbetFlop, null, 0.44m, 0.65m),
        new(LeakStat.WentToShowdown, null, 0.24m, 0.35m),
        new(LeakStat.WonAtShowdown, null, 0.49m, 0.60m),

        new(LeakStat.FoldToCbetFlop, null, 0.36m, 0.48m),
        new(LeakStat.CbetTurn, null, 0.44m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.08m, 0.18m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.56m),
        new(LeakStat.PostflopAggression, null, 0.40m, 0.56m),
        new(LeakStat.FoldToCbetTurn, null, 0.34m, 0.48m),
        new(LeakStat.DonkBetFlop, null, 0.01m, 0.08m),
        new(LeakStat.ProbeBetTurn, null, 0.32m, 0.46m),
        new(LeakStat.Squeeze, null, 0.06m, 0.14m),
        new(LeakStat.CbetRiver, null, 0.40m, 0.56m),
        new(LeakStat.FoldToCbetRiver, null, 0.36m, 0.52m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.35m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.65m, 0.85m),

        new(LeakStat.Rfi, PokerPosition.Button, 0.54m, 0.68m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.40m, 0.55m),
    ];

    /// <summary>High-stakes online 6-max cash games (NL200+).</summary>
    public static readonly IReadOnlyList<ReferenceRange> HighStakesCash =
    [
        new(LeakStat.Vpip, null, 0.23m, 0.27m),
        new(LeakStat.Pfr, null, 0.20m, 0.25m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.04m),
        new(LeakStat.Limp, null, 0.00m, 0.01m),
        new(LeakStat.Steal, null, 0.40m, 0.55m),
        new(LeakStat.ThreeBet, null, 0.09m, 0.14m),
        new(LeakStat.FoldToThreeBet, null, 0.40m, 0.55m),
        new(LeakStat.CbetFlop, null, 0.40m, 0.60m),
        new(LeakStat.WentToShowdown, null, 0.22m, 0.29m),
        new(LeakStat.WonAtShowdown, null, 0.52m, 0.60m),

        new(LeakStat.FoldToCbetFlop, null, 0.36m, 0.47m),
        new(LeakStat.CbetTurn, null, 0.44m, 0.60m),
        new(LeakStat.CheckRaiseFlop, null, 0.08m, 0.16m),
        new(LeakStat.WonWhenSawFlop, null, 0.45m, 0.55m),
        new(LeakStat.PostflopAggression, null, 0.42m, 0.55m),
        new(LeakStat.FoldToCbetTurn, null, 0.33m, 0.47m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.03m),
        new(LeakStat.ProbeBetTurn, null, 0.32m, 0.46m),
        new(LeakStat.Squeeze, null, 0.06m, 0.11m),
        new(LeakStat.CbetRiver, null, 0.42m, 0.58m),
        new(LeakStat.FoldToCbetRiver, null, 0.34m, 0.50m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.33m),
        new(LeakStat.CbetTurnSizing, null, 0.6m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.65m, 0.85m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.17m, 0.23m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.18m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.19m, 0.25m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.22m, 0.29m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.26m, 0.34m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.32m, 0.42m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.46m, 0.60m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.36m, 0.54m),
    ];

    // ──────────────────────────────────────────────────────────────────────────
    // Full-ring sets (version 6). Global stats are tighter than 6-max because 3 extra early-position
    // seats shift the average: a full-ring player folds more from EP, producing lower overall VPIP, PFR,
    // 3-bet and steal rates. Postflop stats change little once players are in a pot. RFI per-position
    // ranges are shared with the 6-max sets: they are already written for full-ring seat names and the
    // 6-max mapping (FullRingEquivalent) only picks the relevant subset.
    // ──────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Full-ring low-stakes online MTTs (€5–20, 7–10 seats). Three extra early-position seats (UTG,
    /// UTG+1, UTG+2) make overall stats tighter than 6-max.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceRange> LowStakesMttFullRing =
    [
        new(LeakStat.Vpip, null, 0.13m, 0.22m),
        new(LeakStat.Pfr, null, 0.10m, 0.18m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.07m),
        new(LeakStat.Limp, null, 0.00m, 0.04m),
        new(LeakStat.Steal, null, 0.28m, 0.45m),
        new(LeakStat.ThreeBet, null, 0.04m, 0.09m),
        new(LeakStat.FoldToThreeBet, null, 0.42m, 0.63m),
        new(LeakStat.CbetFlop, null, 0.50m, 0.75m),
        new(LeakStat.WentToShowdown, null, 0.24m, 0.33m),
        new(LeakStat.WonAtShowdown, null, 0.48m, 0.60m),

        new(LeakStat.FoldToCbetFlop, null, 0.35m, 0.55m),
        new(LeakStat.CbetTurn, null, 0.40m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.05m, 0.14m),
        new(LeakStat.WonWhenSawFlop, null, 0.42m, 0.54m),
        new(LeakStat.PostflopAggression, null, 0.35m, 0.52m),
        new(LeakStat.FoldToCbetTurn, null, 0.38m, 0.55m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.06m),
        new(LeakStat.ProbeBetTurn, null, 0.25m, 0.40m),
        new(LeakStat.Squeeze, null, 0.02m, 0.07m),
        new(LeakStat.CbetRiver, null, 0.35m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.40m, 0.58m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.45m),
        new(LeakStat.CbetTurnSizing, null, 0.5m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.55m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.11m, 0.20m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.12m, 0.21m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.13m, 0.22m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.15m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.18m, 0.28m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.24m, 0.36m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.35m, 0.52m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.28m, 0.50m),
    ];

    /// <summary>Full-ring low-stakes online cash games (NL10–NL25, 100 BB deep, 7–10 seats).</summary>
    public static readonly IReadOnlyList<ReferenceRange> LowStakesCashFullRing =
    [
        new(LeakStat.Vpip, null, 0.16m, 0.23m),
        new(LeakStat.Pfr, null, 0.13m, 0.19m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.05m),
        new(LeakStat.Limp, null, 0.00m, 0.02m),
        new(LeakStat.Steal, null, 0.32m, 0.48m),
        new(LeakStat.ThreeBet, null, 0.05m, 0.10m),
        new(LeakStat.FoldToThreeBet, null, 0.45m, 0.60m),
        new(LeakStat.CbetFlop, null, 0.45m, 0.68m),
        new(LeakStat.WentToShowdown, null, 0.24m, 0.31m),
        new(LeakStat.WonAtShowdown, null, 0.50m, 0.58m),

        new(LeakStat.FoldToCbetFlop, null, 0.35m, 0.50m),
        new(LeakStat.CbetTurn, null, 0.40m, 0.58m),
        new(LeakStat.CheckRaiseFlop, null, 0.06m, 0.14m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.54m),
        new(LeakStat.PostflopAggression, null, 0.38m, 0.52m),
        new(LeakStat.FoldToCbetTurn, null, 0.35m, 0.50m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.04m),
        new(LeakStat.ProbeBetTurn, null, 0.28m, 0.42m),
        new(LeakStat.Squeeze, null, 0.03m, 0.08m),
        new(LeakStat.CbetRiver, null, 0.38m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.38m, 0.55m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.4m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.6m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.15m, 0.22m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.16m, 0.23m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.17m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.19m, 0.27m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.22m, 0.30m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.27m, 0.38m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.42m, 0.56m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.32m, 0.52m),
    ];

    /// <summary>Full-ring mid-stakes online MTTs (€50–100, 7–10 seats).</summary>
    public static readonly IReadOnlyList<ReferenceRange> MidStakesMttFullRing =
    [
        new(LeakStat.Vpip, null, 0.15m, 0.22m),
        new(LeakStat.Pfr, null, 0.12m, 0.18m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.05m),
        new(LeakStat.Limp, null, 0.00m, 0.02m),
        new(LeakStat.Steal, null, 0.30m, 0.46m),
        new(LeakStat.ThreeBet, null, 0.05m, 0.10m),
        new(LeakStat.FoldToThreeBet, null, 0.44m, 0.60m),
        new(LeakStat.CbetFlop, null, 0.48m, 0.70m),
        new(LeakStat.WentToShowdown, null, 0.23m, 0.31m),
        new(LeakStat.WonAtShowdown, null, 0.50m, 0.60m),

        new(LeakStat.FoldToCbetFlop, null, 0.38m, 0.52m),
        new(LeakStat.CbetTurn, null, 0.42m, 0.60m),
        new(LeakStat.CheckRaiseFlop, null, 0.06m, 0.14m),
        new(LeakStat.WonWhenSawFlop, null, 0.43m, 0.54m),
        new(LeakStat.PostflopAggression, null, 0.38m, 0.52m),
        new(LeakStat.FoldToCbetTurn, null, 0.36m, 0.52m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.04m),
        new(LeakStat.ProbeBetTurn, null, 0.28m, 0.42m),
        new(LeakStat.Squeeze, null, 0.03m, 0.08m),
        new(LeakStat.CbetRiver, null, 0.38m, 0.55m),
        new(LeakStat.FoldToCbetRiver, null, 0.38m, 0.55m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.38m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.6m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.12m, 0.19m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.13m, 0.20m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.14m, 0.21m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.17m, 0.25m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.20m, 0.30m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.27m, 0.38m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.38m, 0.54m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.30m, 0.50m),
    ];

    /// <summary>Full-ring mid-stakes online cash games (NL50–NL100, 7–10 seats).</summary>
    public static readonly IReadOnlyList<ReferenceRange> MidStakesCashFullRing =
    [
        new(LeakStat.Vpip, null, 0.17m, 0.23m),
        new(LeakStat.Pfr, null, 0.14m, 0.19m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.04m),
        new(LeakStat.Limp, null, 0.00m, 0.01m),
        new(LeakStat.Steal, null, 0.34m, 0.50m),
        new(LeakStat.ThreeBet, null, 0.06m, 0.11m),
        new(LeakStat.FoldToThreeBet, null, 0.43m, 0.58m),
        new(LeakStat.CbetFlop, null, 0.42m, 0.65m),
        new(LeakStat.WentToShowdown, null, 0.23m, 0.30m),
        new(LeakStat.WonAtShowdown, null, 0.51m, 0.59m),

        new(LeakStat.FoldToCbetFlop, null, 0.36m, 0.48m),
        new(LeakStat.CbetTurn, null, 0.42m, 0.58m),
        new(LeakStat.CheckRaiseFlop, null, 0.07m, 0.15m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.54m),
        new(LeakStat.PostflopAggression, null, 0.40m, 0.53m),
        new(LeakStat.FoldToCbetTurn, null, 0.34m, 0.48m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.03m),
        new(LeakStat.ProbeBetTurn, null, 0.30m, 0.44m),
        new(LeakStat.Squeeze, null, 0.04m, 0.09m),
        new(LeakStat.CbetRiver, null, 0.40m, 0.56m),
        new(LeakStat.FoldToCbetRiver, null, 0.36m, 0.52m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.35m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.6m, 0.8m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.16m, 0.22m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.17m, 0.23m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.18m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.20m, 0.28m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.24m, 0.32m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.30m, 0.40m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.44m, 0.58m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.34m, 0.52m),
    ];

    /// <summary>Full-ring high-stakes online MTTs (€200+, 7–10 seats).</summary>
    public static readonly IReadOnlyList<ReferenceRange> HighStakesMttFullRing =
    [
        new(LeakStat.Vpip, null, 0.16m, 0.22m),
        new(LeakStat.Pfr, null, 0.14m, 0.19m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.04m),
        new(LeakStat.Limp, null, 0.00m, 0.01m),
        new(LeakStat.Steal, null, 0.33m, 0.48m),
        new(LeakStat.ThreeBet, null, 0.06m, 0.11m),
        new(LeakStat.FoldToThreeBet, null, 0.42m, 0.57m),
        new(LeakStat.CbetFlop, null, 0.45m, 0.65m),
        new(LeakStat.WentToShowdown, null, 0.22m, 0.30m),
        new(LeakStat.WonAtShowdown, null, 0.51m, 0.61m),

        new(LeakStat.FoldToCbetFlop, null, 0.38m, 0.50m),
        new(LeakStat.CbetTurn, null, 0.44m, 0.62m),
        new(LeakStat.CheckRaiseFlop, null, 0.07m, 0.15m),
        new(LeakStat.WonWhenSawFlop, null, 0.44m, 0.55m),
        new(LeakStat.PostflopAggression, null, 0.40m, 0.54m),
        new(LeakStat.FoldToCbetTurn, null, 0.35m, 0.50m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.03m),
        new(LeakStat.ProbeBetTurn, null, 0.30m, 0.44m),
        new(LeakStat.Squeeze, null, 0.04m, 0.09m),
        new(LeakStat.CbetRiver, null, 0.40m, 0.58m),
        new(LeakStat.FoldToCbetRiver, null, 0.36m, 0.52m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.35m),
        new(LeakStat.CbetTurnSizing, null, 0.55m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.65m, 0.85m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.12m, 0.18m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.13m, 0.19m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.14m, 0.20m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.18m, 0.26m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.22m, 0.32m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.28m, 0.40m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.40m, 0.56m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.32m, 0.52m),
    ];

    /// <summary>Full-ring high-stakes online cash games (NL200+, 7–10 seats).</summary>
    public static readonly IReadOnlyList<ReferenceRange> HighStakesCashFullRing =
    [
        new(LeakStat.Vpip, null, 0.18m, 0.23m),
        new(LeakStat.Pfr, null, 0.16m, 0.21m),
        new(LeakStat.VpipPfrGap, null, 0.00m, 0.03m),
        new(LeakStat.Limp, null, 0.00m, 0.01m),
        new(LeakStat.Steal, null, 0.36m, 0.51m),
        new(LeakStat.ThreeBet, null, 0.07m, 0.12m),
        new(LeakStat.FoldToThreeBet, null, 0.41m, 0.55m),
        new(LeakStat.CbetFlop, null, 0.40m, 0.60m),
        new(LeakStat.WentToShowdown, null, 0.22m, 0.29m),
        new(LeakStat.WonAtShowdown, null, 0.52m, 0.60m),

        new(LeakStat.FoldToCbetFlop, null, 0.36m, 0.47m),
        new(LeakStat.CbetTurn, null, 0.44m, 0.60m),
        new(LeakStat.CheckRaiseFlop, null, 0.08m, 0.16m),
        new(LeakStat.WonWhenSawFlop, null, 0.45m, 0.55m),
        new(LeakStat.PostflopAggression, null, 0.42m, 0.55m),
        new(LeakStat.FoldToCbetTurn, null, 0.33m, 0.47m),
        new(LeakStat.DonkBetFlop, null, 0.00m, 0.02m),
        new(LeakStat.ProbeBetTurn, null, 0.32m, 0.46m),
        new(LeakStat.Squeeze, null, 0.05m, 0.10m),
        new(LeakStat.CbetRiver, null, 0.42m, 0.58m),
        new(LeakStat.FoldToCbetRiver, null, 0.34m, 0.50m),

        new(LeakStat.CbetFlopSizing, null, 0.25m, 0.33m),
        new(LeakStat.CbetTurnSizing, null, 0.6m, 0.75m),
        new(LeakStat.CbetRiverSizing, null, 0.65m, 0.85m),

        new(LeakStat.Rfi, PokerPosition.Utg, 0.17m, 0.23m),
        new(LeakStat.Rfi, PokerPosition.Utg1, 0.18m, 0.24m),
        new(LeakStat.Rfi, PokerPosition.Utg2, 0.19m, 0.25m),
        new(LeakStat.Rfi, PokerPosition.Lojack, 0.22m, 0.29m),
        new(LeakStat.Rfi, PokerPosition.Hijack, 0.26m, 0.34m),
        new(LeakStat.Rfi, PokerPosition.Cutoff, 0.32m, 0.42m),
        new(LeakStat.Rfi, PokerPosition.Button, 0.46m, 0.60m),
        new(LeakStat.Rfi, PokerPosition.SmallBlind, 0.36m, 0.54m),
    ];
}

public static class LeakStats
{
    /// <summary>Statistics of play after the flop (the advanced leaks of ADR-0016).</summary>
    public static bool IsPostflop(this LeakStat stat) => stat is LeakStat.CbetFlop
        or LeakStat.WentToShowdown
        or LeakStat.WonAtShowdown
        or LeakStat.FoldToCbetFlop
        or LeakStat.CbetTurn
        or LeakStat.CheckRaiseFlop
        or LeakStat.WonWhenSawFlop
        or LeakStat.PostflopAggression
        or LeakStat.FoldToCbetTurn
        or LeakStat.DonkBetFlop
        or LeakStat.ProbeBetTurn
        or LeakStat.CbetRiver
        or LeakStat.FoldToCbetRiver
        or LeakStat.CbetFlopSizing
        or LeakStat.CbetTurnSizing
        or LeakStat.CbetRiverSizing;

    /// <summary>Sizing leaks measure a continuous average (pot fraction) rather than a made/opportunities rate.</summary>
    public static bool IsSizing(this LeakStat stat) => stat is LeakStat.CbetFlopSizing
        or LeakStat.CbetTurnSizing
        or LeakStat.CbetRiverSizing;
}
