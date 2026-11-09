using PokerCoach.Domain.Poker.Analysis;

namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Computed HUD stats for one player, ready for display. Rates are null when the sample is too
/// small (zero opportunities). Values are percentages (0–100) except AF which is a ratio.
/// </summary>
public sealed record PlayerStats(
    string PlayerName,
    int Hands,
    double? Vpip,
    double? Pfr,
    double? Rfi,
    double? Steal,
    double? ThreeBet,
    double? FoldToThreeBet,
    double? CbetFlop,
    double? FoldToCbetFlop,
    double? Wtsd,
    double? Wsd,
    double? Af,
    double? Squeeze = null,
    double? CbetTurn = null,
    double? FoldToCbetTurn = null,
    double? CheckRaiseFlop = null,
    double? DonkBetFlop = null,
    double? ProbeBetTurn = null,
    PlayerType? Type = null,
    ClassificationConfidence? Confidence = null,
    int? SeatNumber = null,
    IReadOnlyList<PositionalStats>? ByPosition = null,
    PlayerStatCounts? Counts = null);

/// <summary>Computed stats for a single position (EP, MP, CO, BTN, SB, BB).</summary>
public sealed record PositionalStats(
    string Position,
    int Hands,
    double? Vpip,
    double? Pfr,
    double? Rfi,
    double? Steal);
