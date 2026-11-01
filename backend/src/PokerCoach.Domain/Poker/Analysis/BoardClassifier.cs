namespace PokerCoach.Domain.Poker.Analysis;

/// <summary>Flop texture category for c-bet decision-making.</summary>
public enum BoardTexture
{
    /// <summary>Rainbow, low connectivity, unpaired (e.g. K72r). High c-bet frequency.</summary>
    Dry,

    /// <summary>Two-tone or moderate connectivity (e.g. QT5fd). Medium c-bet frequency.</summary>
    SemiWet,

    /// <summary>Monotone or highly connected or both (e.g. JTs9s). Low c-bet frequency.</summary>
    Wet,

    /// <summary>Paired board, non-trips (e.g. KK4). High c-bet frequency (few hands connect).</summary>
    Paired,

    /// <summary>Trips on the board (e.g. 888). Very high c-bet frequency (almost nobody has it).</summary>
    Trips,
}

/// <summary>
/// Classifies a three-card flop into a <see cref="BoardTexture"/> for c-bet drill decisions.
/// Uses straightforward counting: suits, connectivity gaps, and pairing.
/// </summary>
public static class BoardClassifier
{
    /// <summary>Classify a three-card flop. Cards must be exactly three, not checked for duplicates.</summary>
    public static BoardTexture Classify(ReadOnlySpan<Card> flop)
    {
        if (flop.Length != 3)
        {
            throw new ArgumentException("A flop must have exactly 3 cards.", nameof(flop));
        }

        // Sort ranks descending.
        Span<int> ranks = [RankValue(flop[0].Rank), RankValue(flop[1].Rank), RankValue(flop[2].Rank)];
        ranks.Sort();
        ranks.Reverse();

        // --- Pairing ---
        if (ranks[0] == ranks[1] && ranks[1] == ranks[2])
        {
            return BoardTexture.Trips;
        }

        if (ranks[0] == ranks[1] || ranks[1] == ranks[2])
        {
            return BoardTexture.Paired;
        }

        // --- Suits ---
        var suitCount = DistinctSuits(flop);
        var isMonotone = suitCount == 1;
        var isTwoTone = suitCount == 2;

        // --- Connectivity: count gaps between sorted ranks ---
        var gap1 = ranks[0] - ranks[1];
        var gap2 = ranks[1] - ranks[2];
        var totalGap = gap1 + gap2;

        // Ace-low straight draws (A-2-3, A-2-4, A-3-4, etc.): the ace wraps low
        // only when both other cards are 5 or below.
        var hasAce = ranks[0] == 14;
        var aceLowConnect = hasAce && ranks[1] <= 5 && ranks[2] <= 5;

        var connected = totalGap <= 4 || aceLowConnect;
        var veryConnected = totalGap <= 2;

        // --- Classification ---
        if (isMonotone)
        {
            return BoardTexture.Wet;
        }

        if (veryConnected && isTwoTone)
        {
            return BoardTexture.Wet;
        }

        if (isTwoTone || connected)
        {
            return BoardTexture.SemiWet;
        }

        return BoardTexture.Dry;
    }

    private static int RankValue(Rank rank) => (int)rank;

    private static int DistinctSuits(ReadOnlySpan<Card> cards)
    {
        Span<Suit> suits = [cards[0].Suit, cards[1].Suit, cards[2].Suit];
        var count = 1;
        if (suits[1] != suits[0]) count++;
        if (suits[2] != suits[0] && suits[2] != suits[1]) count++;
        return count;
    }
}
