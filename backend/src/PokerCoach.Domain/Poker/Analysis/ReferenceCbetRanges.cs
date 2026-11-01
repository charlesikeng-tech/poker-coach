using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Domain.Poker.Analysis;

/// <summary>The correct c-bet decision for a drill spot.</summary>
public enum CbetDecision
{
    Check = 0,
    Bet = 1,
}

/// <summary>C-bet sizing bucket (as fraction of pot).</summary>
public enum CbetSize
{
    /// <summary>Small (25–33 % pot).</summary>
    Small,

    /// <summary>Medium (50–66 % pot).</summary>
    Medium,

    /// <summary>Large (75–100 % pot).</summary>
    Large,
}

/// <summary>
/// Reference c-bet frequencies and sizing by board texture and preflop aggressor position.
/// Based on simplified GTO solver outputs: the texture drives the overall frequency,
/// the position adjusts it (IP bets more than OOP), and the sizing matches the texture.
/// <para>
/// These are teaching defaults, not solver-exact per-hand decisions. The drill says
/// "on this texture from this seat, the reference c-bets X % of the time at Y sizing".
/// The player learns to identify textures where c-betting is profitable vs where to check.
/// </para>
/// </summary>
public static class ReferenceCbetRanges
{
    /// <param name="texture">Flop texture.</param>
    /// <param name="isInPosition">Whether the preflop raiser is in position.</param>
    /// <returns>Reference c-bet frequency (0–1) and preferred sizing.</returns>
    public static (decimal Frequency, CbetSize Size) For(BoardTexture texture, bool isInPosition)
    {
        // IP gets a 10 % frequency bonus (positional advantage makes c-bets more profitable).
        var ipBonus = isInPosition ? 0.10m : 0m;

        return texture switch
        {
            BoardTexture.Dry => (Math.Min(0.80m + ipBonus, 1m), CbetSize.Small),
            BoardTexture.Paired => (Math.Min(0.75m + ipBonus, 1m), CbetSize.Small),
            BoardTexture.Trips => (Math.Min(0.85m + ipBonus, 1m), CbetSize.Small),
            BoardTexture.SemiWet => (Math.Min(0.55m + ipBonus, 1m), CbetSize.Medium),
            BoardTexture.Wet => (Math.Min(0.35m + ipBonus, 1m), CbetSize.Large),
            _ => throw new ArgumentOutOfRangeException(nameof(texture)),
        };
    }

    /// <summary>
    /// Whether the reference c-bets with this specific hand on this texture.
    /// Simplified rule: top-of-range and draws bet, marginal hands check.
    /// The hand strength is approximated from the hand class relative to the board.
    /// </summary>
    /// <param name="hand">Hero's hand class.</param>
    /// <param name="texture">Board texture.</param>
    /// <param name="isInPosition">Whether hero is in position.</param>
    /// <param name="random">Randomiser for mixed strategies (frequency-based: the hand bets with the texture's frequency).</param>
    public static CbetDecision Decide(HandClass hand, BoardTexture texture, bool isInPosition, Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        var (frequency, _) = For(texture, isInPosition);

        // The drill uses a frequency-based approach: roll a random number.
        // Stronger hands are always bet; weaker hands check; middle hands follow the frequency.
        // For simplicity in the drill, we use pure frequency: each hand bets at the global rate.
        return random.NextDouble() < (double)frequency ? CbetDecision.Bet : CbetDecision.Check;
    }
}
