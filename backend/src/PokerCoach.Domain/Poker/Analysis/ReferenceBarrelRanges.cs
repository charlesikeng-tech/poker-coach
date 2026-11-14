namespace PokerCoach.Domain.Poker.Analysis;

/// <summary>The barrel decision for a turn or river spot.</summary>
public enum BarrelDecision
{
    Check = 0,
    Bet = 1,
}

/// <summary>
/// Reference barrel frequencies and sizing for turn and river, based on simplified GTO heuristics.
/// The flop texture, turn card effect, and positional advantage drive the decision.
/// <para>
/// Teaching defaults: "given this board development, what does the reference do?" The player
/// learns to identify spots where continuing aggression is profitable vs where to pot-control.
/// </para>
/// </summary>
public static class ReferenceBarrelRanges
{
    /// <summary>Reference barrel frequency and sizing for the turn.</summary>
    /// <param name="flopTexture">Flop texture that the c-bet was made on.</param>
    /// <param name="turnEffect">How the turn card changes the board.</param>
    /// <param name="isInPosition">Whether the preflop raiser is in position.</param>
    /// <returns>Barrel frequency (0–1) and preferred sizing.</returns>
    public static (decimal Frequency, CbetSize Size) ForTurn(BoardTexture flopTexture, TurnCardEffect turnEffect, bool isInPosition)
    {
        var ipBonus = isInPosition ? 0.08m : 0m;

        // Turn barrels: the baseline comes from the flop texture (we c-bet there),
        // then the turn card effect adjusts up or down.
        var (baseFreq, baseSize) = flopTexture switch
        {
            BoardTexture.Dry => (0.65m, CbetSize.Medium),     // Dry flop → often barrel turn.
            BoardTexture.Paired => (0.60m, CbetSize.Medium),   // Paired flop → still barrel often.
            BoardTexture.Trips => (0.70m, CbetSize.Small),     // Trips → keep betting small.
            BoardTexture.SemiWet => (0.45m, CbetSize.Medium),  // Semi-wet → more selective.
            BoardTexture.Wet => (0.30m, CbetSize.Large),       // Wet flop → barrel only with strong range.
            _ => throw new ArgumentOutOfRangeException(nameof(flopTexture)),
        };

        var (adjustment, sizeOverride) = turnEffect switch
        {
            TurnCardEffect.Blank => (0.05m, (CbetSize?)null),             // Safe card → barrel more.
            TurnCardEffect.Overcard => (-0.05m, (CbetSize?)null),         // Shifts equity → slight caution.
            TurnCardEffect.DrawCompletes => (-0.25m, CbetSize.Large),     // Draw hits → mostly check.
            TurnCardEffect.PairsBoard => (0.05m, CbetSize.Small),         // Board pairs → barrel small.
            TurnCardEffect.BringsDraws => (-0.10m, (CbetSize?)null),      // New draws → some caution.
            _ => throw new ArgumentOutOfRangeException(nameof(turnEffect)),
        };

        var frequency = Math.Clamp(baseFreq + adjustment + ipBonus, 0m, 1m);
        var size = sizeOverride ?? baseSize;

        return (frequency, size);
    }

    /// <summary>Reference barrel frequency and sizing for the river.</summary>
    /// <param name="flopTexture">Original flop texture.</param>
    /// <param name="turnEffect">How the turn card changed the board.</param>
    /// <param name="riverEffect">How the river card changed the board.</param>
    /// <param name="isInPosition">Whether the preflop raiser is in position.</param>
    /// <returns>Barrel frequency (0–1) and preferred sizing.</returns>
    public static (decimal Frequency, CbetSize Size) ForRiver(BoardTexture flopTexture, TurnCardEffect turnEffect, TurnCardEffect riverEffect, bool isInPosition)
    {
        var ipBonus = isInPosition ? 0.05m : 0m;

        // River barrels are polarised: you either have a strong hand or are bluffing.
        // The frequency is lower than turn (only commit with conviction), sizing is larger.
        var (turnFreq, _) = ForTurn(flopTexture, turnEffect, isInPosition);

        // River frequency is roughly 60% of the turn frequency (range narrows each street).
        var baseFrequency = turnFreq * 0.60m + ipBonus;

        // The river card itself adjusts the frequency — more aggressively than the turn
        // because the river is the last card and ranges are narrower.
        var riverAdjustment = riverEffect switch
        {
            TurnCardEffect.Blank => 0.05m,          // Safe river → triple barrel often.
            TurnCardEffect.Overcard => -0.08m,       // Shifts equity → caution.
            TurnCardEffect.DrawCompletes => -0.30m,  // Draw hits → mostly give up.
            TurnCardEffect.PairsBoard => 0.05m,      // Board pairs → fewer hands connect.
            TurnCardEffect.BringsDraws => -0.12m,    // New threats → some caution.
            _ => 0m,
        };

        var frequency = Math.Clamp(baseFrequency + riverAdjustment, 0m, 1m);

        // River sizing: large (polarised) unless draw completes (give up or overbet).
        var size = riverEffect == TurnCardEffect.DrawCompletes && frequency > 0m
            ? CbetSize.Large  // When we do barrel into a completed draw, go big (polarised).
            : frequency >= 0.30m ? CbetSize.Large : CbetSize.Medium;

        return (frequency, size);
    }

    /// <summary>The expected barrel decision based on the reference frequency.</summary>
    public static BarrelDecision Decide(decimal frequency) =>
        frequency >= 0.45m ? BarrelDecision.Bet : BarrelDecision.Check;
}
