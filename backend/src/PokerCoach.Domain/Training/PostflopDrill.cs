using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Domain.Training;

/// <summary>Which postflop street the drill is asking about.</summary>
public enum PostflopStreet
{
    Turn = 0,
    River = 1,
}

/// <summary>A postflop barrel drill spot: hero c-bet the flop and now faces the turn (or river).</summary>
public sealed record PostflopSpot(
    TableFormat Format,
    PokerPosition HeroPosition,
    PokerPosition CallerPosition,
    HandClass Hand,
    Card HeroFirst,
    Card HeroSecond,
    IReadOnlyList<Card> Flop,
    Card Turn,
    Card? River,
    BoardTexture FlopTexture,
    TurnCardEffect TurnEffect,
    TurnCardEffect? RiverEffect,
    bool IsInPosition,
    PostflopStreet Street,
    BarrelDecision Expected,
    CbetSize RecommendedSize,
    decimal ReferenceFrequency);

/// <summary>
/// Postflop barrel drills: hero raised preflop, c-bet the flop, and now decides whether
/// to barrel the turn (or river). The reference uses the flop texture, turn card effect,
/// and positional advantage to determine the expected play.
/// </summary>
public static class PostflopDrill
{
    private static readonly Card[] Deck = Enum.GetValues<Rank>()
        .SelectMany(r => Enum.GetValues<Suit>(), (r, s) => new Card(r, s))
        .ToArray();

    private static readonly Dictionary<TableFormat, PokerPosition[]> OpenersByFormat = new()
    {
        [TableFormat.HeadsUp] = [PokerPosition.SmallBlind],
        [TableFormat.SuperShortHanded] = [PokerPosition.Button, PokerPosition.SmallBlind],
        [TableFormat.SixMax] = [PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind],
        [TableFormat.FullRing] = [PokerPosition.Utg, PokerPosition.Utg1, PokerPosition.Utg2, PokerPosition.Lojack, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind],
    };

    /// <summary>Deal a turn barrel spot.</summary>
    public static PostflopSpot DealTurn(Random random, TableFormat format)
    {
        ArgumentNullException.ThrowIfNull(random);
        return Deal(random, format, PostflopStreet.Turn);
    }

    /// <summary>Deal a river barrel spot (includes turn card context).</summary>
    public static PostflopSpot DealRiver(Random random, TableFormat format)
    {
        ArgumentNullException.ThrowIfNull(random);
        return Deal(random, format, PostflopStreet.River);
    }

    /// <summary>Deal a random street (turn or river with equal probability).</summary>
    public static PostflopSpot DealAny(Random random, TableFormat format)
    {
        ArgumentNullException.ThrowIfNull(random);
        var street = random.Next(2) == 0 ? PostflopStreet.Turn : PostflopStreet.River;
        return Deal(random, format, street);
    }

    /// <summary>Check whether the player's answer matches the reference decision.</summary>
    public static bool IsCorrect(PostflopSpot spot, BarrelDecision answer)
    {
        ArgumentNullException.ThrowIfNull(spot);
        return answer == spot.Expected;
    }

    private static PostflopSpot Deal(Random random, TableFormat format, PostflopStreet street)
    {
        var openers = OpenersByFormat.GetValueOrDefault(format)
            ?? OpenersByFormat[TableFormat.SixMax];

        var hero = openers[random.Next(openers.Length)];
        var caller = PickCaller(random, hero, format);

        // In HU, the SB is also the BTN and acts last postflop (IP).
        var isIp = format == TableFormat.HeadsUp
            ? hero == PokerPosition.SmallBlind
            : PostflopOrder(hero) > PostflopOrder(caller);

        // Deal hero hand and community cards.
        var hand = OpeningDrill.ByCombinations(random);
        var (first, second) = OpeningDrill.Cards(random, hand);
        var used = new HashSet<Card> { first, second };

        var flop = DealCards(random, used, 3);
        var flopTexture = BoardClassifier.Classify(flop.AsSpan());

        var turn = DealCards(random, used, 1)[0];
        var turnEffect = TurnCardClassifier.Classify(flop.AsSpan(), turn);

        Card? river = null;
        TurnCardEffect? riverEffect = null;
        decimal frequency;
        CbetSize size;

        if (street == PostflopStreet.River)
        {
            river = DealCards(random, used, 1)[0];
            // For the river, classify using the 4-card board (flop + turn) as context.
            // We reuse TurnCardClassifier treating flop+turn as a 3-card base is not ideal,
            // so we classify the river card's effect on the full board.
            riverEffect = ClassifyRiverEffect(flop, turn, river.Value);
            (frequency, size) = ReferenceBarrelRanges.ForRiver(flopTexture, turnEffect, riverEffect.Value, isIp);
        }
        else
        {
            (frequency, size) = ReferenceBarrelRanges.ForTurn(flopTexture, turnEffect, isIp);
        }

        var expected = ReferenceBarrelRanges.Decide(frequency);

        return new PostflopSpot(
            format, hero, caller, hand, first, second, flop, turn, river,
            flopTexture, turnEffect, riverEffect, isIp, street,
            expected, size, frequency);
    }

    /// <summary>
    /// Classify the river card's effect. We check if it pairs the turn board, completes draws,
    /// or brings new threats.
    /// </summary>
    internal static TurnCardEffect ClassifyRiverEffect(IReadOnlyList<Card> flop, Card turn, Card river)
    {
        // Build the 4-card board (flop + turn) to check pairing.
        Span<int> boardRanks = [RankValue(flop[0].Rank), RankValue(flop[1].Rank), RankValue(flop[2].Rank), RankValue(turn.Rank)];
        var riverRank = RankValue(river.Rank);

        // Pairs the board?
        for (var i = 0; i < boardRanks.Length; i++)
        {
            if (boardRanks[i] == riverRank)
            {
                return TurnCardEffect.PairsBoard;
            }
        }

        // Flush completes? Count suits on flop + turn.
        Span<Suit> boardSuits = [flop[0].Suit, flop[1].Suit, flop[2].Suit, turn.Suit];
        var riverSuitCount = 0;
        for (var i = 0; i < boardSuits.Length; i++)
        {
            if (boardSuits[i] == river.Suit) riverSuitCount++;
        }

        if (riverSuitCount >= 2)
        {
            // 3+ of river's suit on the board = flush possible.
            return TurnCardEffect.DrawCompletes;
        }

        // Straight completes? Five cards, check if they form a straight possibility.
        Span<int> allRanks = [boardRanks[0], boardRanks[1], boardRanks[2], boardRanks[3], riverRank];
        allRanks.Sort();
        if (HasStraightOnBoard(allRanks))
        {
            return TurnCardEffect.DrawCompletes;
        }

        // Overcard?
        boardRanks.Sort();
        if (riverRank > boardRanks[3])
        {
            return TurnCardEffect.Overcard;
        }

        // Brings new draws?
        var minGap = int.MaxValue;
        for (var i = 0; i < boardRanks.Length; i++)
        {
            var gap = Math.Abs(boardRanks[i] - riverRank);
            if (gap > 0 && gap < minGap) minGap = gap;
        }

        if (minGap <= 2 || riverSuitCount >= 1)
        {
            return TurnCardEffect.BringsDraws;
        }

        return TurnCardEffect.Blank;
    }

    /// <summary>Check if 5 sorted ranks contain 3+ cards within a window of 5 (making straights likely).</summary>
    private static bool HasStraightOnBoard(ReadOnlySpan<int> sorted)
    {
        // Check if any 4-card window within the 5 has a spread ≤ 4 (straight possible).
        for (var i = 0; i <= sorted.Length - 4; i++)
        {
            if (sorted[i + 3] - sorted[i] <= 4)
            {
                return true;
            }
        }

        // Ace-low: if ace present and low cards.
        if (sorted[^1] == 14)
        {
            // Check if 3 of the lower 4 are within 2-5.
            var lowCount = 0;
            for (var i = 0; i < sorted.Length - 1; i++)
            {
                if (sorted[i] >= 2 && sorted[i] <= 5) lowCount++;
            }

            if (lowCount >= 3) return true;
        }

        return false;
    }

    private static readonly Dictionary<TableFormat, PokerPosition[]> SeatsByFormat = new()
    {
        [TableFormat.HeadsUp] = [PokerPosition.SmallBlind, PokerPosition.BigBlind],
        [TableFormat.SuperShortHanded] = [PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind],
        [TableFormat.SixMax] = [PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind],
        [TableFormat.FullRing] = [PokerPosition.Utg, PokerPosition.Utg1, PokerPosition.Utg2, PokerPosition.Lojack, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind],
    };

    private static PokerPosition PickCaller(Random random, PokerPosition hero, TableFormat format)
    {
        var seats = SeatsByFormat.GetValueOrDefault(format) ?? SeatsByFormat[TableFormat.SixMax];
        var callers = new List<PokerPosition>();
        var heroIndex = Array.IndexOf(seats, hero);
        for (var i = heroIndex + 1; i < seats.Length; i++)
        {
            callers.Add(seats[i]);
        }

        // Weight BB more: the BB defends the widest range and is the most common caller.
        if (callers.Contains(PokerPosition.BigBlind))
        {
            callers.Add(PokerPosition.BigBlind);
        }

        return callers[random.Next(callers.Count)];
    }

    private static int PostflopOrder(PokerPosition position) => position switch
    {
        PokerPosition.SmallBlind => 0,
        PokerPosition.BigBlind => 1,
        PokerPosition.Utg => 2,
        PokerPosition.Utg1 => 3,
        PokerPosition.Utg2 => 4,
        PokerPosition.Lojack => 5,
        PokerPosition.Hijack => 6,
        PokerPosition.Cutoff => 7,
        PokerPosition.Button => 8,
        _ => 4,
    };

    private static Card[] DealCards(Random random, HashSet<Card> used, int count)
    {
        var available = Deck.Where(c => !used.Contains(c)).ToArray();
        var result = new Card[count];
        var picked = new HashSet<int>();
        for (var i = 0; i < count; i++)
        {
            int idx;
            do { idx = random.Next(available.Length); } while (!picked.Add(idx));
            result[i] = available[idx];
            used.Add(available[idx]);
        }

        return result;
    }

    private static int RankValue(Rank rank) => (int)rank;
}
