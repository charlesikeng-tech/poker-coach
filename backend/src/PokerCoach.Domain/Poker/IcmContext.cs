using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Domain.Poker;

/// <summary>How much ICM affects optimal strategy in the analysed dataset.</summary>
public enum IcmPressure
{
    /// <summary>No ICM: cash games or winner-takes-all with two players.</summary>
    None,

    /// <summary>Mild ICM: winner-takes-all 3-max (Spins 2x). Ranges ≈ chip EV.</summary>
    Low,

    /// <summary>Moderate ICM: 3-max with non-trivial 2nd/3rd prizes (Spins 3-5x).</summary>
    Medium,

    /// <summary>Significant ICM: 3-max or HU with large 2nd/3rd prizes (Spins 10x+).</summary>
    High,
}

/// <summary>
/// ICM context for a leak analysis or coaching session. Indicates how much the payout structure
/// should influence optimal play, and provides typical bubble factor guidance.
/// </summary>
/// <param name="Pressure">Overall ICM pressure level.</param>
/// <param name="TypicalBubbleFactor">
/// Representative bubble factor for this context (1.0 = chip EV, higher = tighter).
/// For 3-max Spins: 1.0 at 2x WTA, ~1.3 at 5x, ~1.7 at 10x.
/// </param>
/// <param name="ChipEvMultiplier">Multiply chip EV ranges by this to approximate ICM-correct play (= 1 / BF).</param>
/// <param name="Description">Human-readable summary for coaching prompts.</param>
public sealed record IcmContext(
    IcmPressure Pressure,
    decimal TypicalBubbleFactor,
    decimal ChipEvMultiplier,
    string Description)
{
    /// <summary>No ICM pressure (cash game, or format without payout structure).</summary>
    public static readonly IcmContext NoPressure = new(
        IcmPressure.None, 1.0m, 1.0m,
        "No ICM: chip EV decisions are optimal.");

    /// <summary>
    /// Resolves the ICM context for a given format, game type and sub-format.
    /// This provides a representative context for the average multiplier distribution seen at each format.
    /// </summary>
    public static IcmContext Resolve(TableFormat format, GameType gameType, TournamentSubFormat? subFormat = null)
    {
        if (gameType == GameType.CashGame)
            return NoPressure;

        return (format, subFormat) switch
        {
            // 3-max Spins: the average multiplier distribution is ~65% at 2x (WTA, BF≈1.0),
            // ~20% at 3x (BF≈1.2), ~10% at 5x (BF≈1.35), ~5% at 10x+ (BF≈1.7).
            // Weighted average BF ≈ 1.15 across a typical session.
            (TableFormat.SuperShortHanded, TournamentSubFormat.Spin) => new IcmContext(
                IcmPressure.Low, 1.15m, 0.87m,
                "3-max Spin: mild ICM pressure on average (BF≈1.15). Most spins are 2x winner-takes-all (chip EV), "
                + "but 3x–10x+ multipliers have non-trivial 2nd/3rd prizes that reward survival. "
                + "Tighten push/call ranges ~13% vs chip EV in non-WTA spins."),

            // 3-max SNG (non-Spin): standard payout structure (50/30/20 or similar).
            // BF ≈ 1.3–1.5 depending on stack distribution.
            (TableFormat.SuperShortHanded, _) => new IcmContext(
                IcmPressure.Medium, 1.40m, 0.71m,
                "3-max SNG: moderate ICM pressure (BF≈1.40). Standard 50/30/20 payout structure "
                + "means every all-in risks significant equity. Tighten ranges ~29% vs chip EV."),

            // HU Spins: 2 players, WTA → no ICM. But HU SNGs have payouts.
            (TableFormat.HeadsUp, TournamentSubFormat.Spin) => new IcmContext(
                IcmPressure.None, 1.0m, 1.0m,
                "HU Spin (winner-takes-all): no ICM. Chip EV decisions are optimal."),

            (TableFormat.HeadsUp, _) => NoPressure,

            // 6-max and full-ring MTTs: ICM varies hugely by stage.
            // A global average is not meaningful — the leak detection reference ranges
            // are already calibrated for a blend of stages.
            _ => NoPressure,
        };
    }
}
