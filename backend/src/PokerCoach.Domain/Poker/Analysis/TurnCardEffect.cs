namespace PokerCoach.Domain.Poker.Analysis;

/// <summary>How the turn card changes the board relative to the flop texture.</summary>
public enum TurnCardEffect
{
    /// <summary>Low, unconnected, does not complete draws or pair the board. Safe to barrel.</summary>
    Blank,

    /// <summary>Overcard to the flop or high card that shifts equity (e.g. A or K on a low flop). Proceed with caution OOP.</summary>
    Overcard,

    /// <summary>Completes an obvious straight or flush draw. Check or pot-control often correct.</summary>
    DrawCompletes,

    /// <summary>Pairs the board without completing obvious draws. Good for barrelling (fewer hands connect).</summary>
    PairsBoard,

    /// <summary>Does not complete draws but adds new draw possibilities. Moderate barrel frequency.</summary>
    BringsDraws,
}

/// <summary>
/// Classifies the effect of a turn card on the board. Used by the postflop barrel drill to
/// determine whether barrelling the turn is appropriate given the flop texture.
/// </summary>
public static class TurnCardClassifier
{
    /// <summary>Classify how the turn card changes the three-card flop.</summary>
    public static TurnCardEffect Classify(ReadOnlySpan<Card> flop, Card turn)
    {
        if (flop.Length != 3)
        {
            throw new ArgumentException("A flop must have exactly 3 cards.", nameof(flop));
        }

        Span<int> flopRanks = [RankValue(flop[0].Rank), RankValue(flop[1].Rank), RankValue(flop[2].Rank)];
        flopRanks.Sort();
        flopRanks.Reverse(); // Descending.

        var turnRank = RankValue(turn.Rank);

        // --- Pairs board ---
        if (flopRanks[0] == turnRank || flopRanks[1] == turnRank || flopRanks[2] == turnRank)
        {
            return TurnCardEffect.PairsBoard;
        }

        // --- Flush threats ---
        var flopSuitCounts = CountSuits(flop);
        if (flopSuitCounts.TryGetValue(turn.Suit, out var count))
        {
            if (count == 3)
            {
                // Monotone flop + same suit turn: 4 of a suit, flush almost certainly made.
                return TurnCardEffect.DrawCompletes;
            }

            if (count == 2)
            {
                // Two-tone flop + same suit turn: 3 of a suit on board.
                // Any player with one suited card has a flush draw; two suited cards = flush made.
                return TurnCardEffect.BringsDraws;
            }
        }

        // --- Straight completes ---
        Span<int> boardRanks = [flopRanks[0], flopRanks[1], flopRanks[2], turnRank];
        boardRanks.Sort();
        if (CompletesOpenEndedStraight(boardRanks))
        {
            return TurnCardEffect.DrawCompletes;
        }

        // --- Overcard ---
        if (turnRank > flopRanks[0])
        {
            return TurnCardEffect.Overcard;
        }

        // --- Brings new draws ---
        // The turn adds a second suit to a rainbow flop, or adds connectivity.
        var flopSuits = DistinctSuitCount(flop);
        if (flopSuits == 3 && flopSuitCounts.TryGetValue(turn.Suit, out var matchCount) && matchCount >= 1)
        {
            // Rainbow flop + turn matches one suit → two-tone board (flush draw now possible).
            return TurnCardEffect.BringsDraws;
        }

        // Turn card creates new connectivity (close to existing ranks).
        var minGap = int.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var gap = Math.Abs(flopRanks[i] - turnRank);
            if (gap < minGap) minGap = gap;
        }

        if (minGap <= 2 && minGap > 0)
        {
            return TurnCardEffect.BringsDraws;
        }

        return TurnCardEffect.Blank;
    }

    /// <summary>
    /// Check if 4 sorted ranks form a pattern where a common holding completes a straight.
    /// Four ranks within a span of 5 (e.g. 5-6-8-9 → any 7 completes; 6-7-8-9 → 5 or T completes).
    /// </summary>
    private static bool CompletesOpenEndedStraight(ReadOnlySpan<int> sorted)
    {
        // Four cards within a window of 5 means at least one rank fills a straight.
        var spread = sorted[3] - sorted[0];
        if (spread <= 4)
        {
            return true;
        }

        // Ace-low: A(14),2,3,4 or A(14),2,3,5 etc.
        if (sorted[3] == 14 && sorted[0] <= 5 && sorted[2] - sorted[0] <= 3)
        {
            return true;
        }

        return false;
    }

    private static Dictionary<Suit, int> CountSuits(ReadOnlySpan<Card> cards)
    {
        var counts = new Dictionary<Suit, int>();
        for (var i = 0; i < cards.Length; i++)
        {
            counts.TryGetValue(cards[i].Suit, out var c);
            counts[cards[i].Suit] = c + 1;
        }

        return counts;
    }

    private static int DistinctSuitCount(ReadOnlySpan<Card> cards)
    {
        Span<Suit> suits = stackalloc Suit[cards.Length];
        for (var i = 0; i < cards.Length; i++) suits[i] = cards[i].Suit;
        var distinct = 1;
        for (var i = 1; i < suits.Length; i++)
        {
            var found = false;
            for (var j = 0; j < i; j++)
            {
                if (suits[j] == suits[i]) { found = true; break; }
            }

            if (!found) distinct++;
        }

        return distinct;
    }

    private static int RankValue(Rank rank) => (int)rank;
}
