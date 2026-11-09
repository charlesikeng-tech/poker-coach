using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Domain.Training;

/// <summary>A c-bet drill spot: hero opened preflop, got called, and now faces the flop as the preflop raiser.</summary>
public sealed record CbetSpot(
    TableFormat Format,
    PokerPosition HeroPosition,
    PokerPosition CallerPosition,
    HandClass Hand,
    Card First,
    Card Second,
    IReadOnlyList<Card> Flop,
    BoardTexture Texture,
    bool IsInPosition,
    CbetDecision Expected,
    CbetSize RecommendedSize);

/// <summary>
/// C-bet drills (ADR-0009, block 5): hero raised preflop and was called by one opponent.
/// On the flop, decide whether to continuation-bet or check. The reference frequency and sizing
/// depend on the board texture and hero's positional advantage.
/// <para>
/// The drill teaches the heuristic: "on dry/paired boards, c-bet small and often; on wet/connected boards,
/// c-bet selectively at larger sizes". This is a frequency-based simplification; the expected answer uses
/// the reference rate, not per-hand solver output.
/// </para>
/// </summary>
public static class CbetDrill
{
    /// <summary>All 52 cards in the deck.</summary>
    private static readonly Card[] Deck = Enum.GetValues<Rank>()
        .SelectMany(r => Enum.GetValues<Suit>(), (r, s) => new Card(r, s))
        .ToArray();

    /// <summary>Opener positions per format (all except BB, who doesn't "open" in this drill context).</summary>
    private static readonly Dictionary<TableFormat, PokerPosition[]> OpenersByFormat = new()
    {
        [TableFormat.HeadsUp] = [PokerPosition.SmallBlind],
        [TableFormat.SuperShortHanded] = [PokerPosition.Button, PokerPosition.SmallBlind],
        [TableFormat.SixMax] = [PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind],
        [TableFormat.FullRing] = [PokerPosition.Utg, PokerPosition.Utg1, PokerPosition.Utg2, PokerPosition.Lojack, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind],
    };

    /// <summary>
    /// Deal a c-bet drill spot: random hero position, one caller behind or from the blinds, random flop.
    /// </summary>
    public static CbetSpot Deal(Random random, TableFormat format)
    {
        ArgumentNullException.ThrowIfNull(random);

        var openers = OpenersByFormat.GetValueOrDefault(format)
            ?? OpenersByFormat[TableFormat.SixMax];

        // Pick hero opener position.
        var hero = openers[random.Next(openers.Length)];

        // Pick a caller position (someone behind hero or a blind).
        var caller = PickCaller(random, hero, format);

        // Is hero in position? IP if hero acts after caller on postflop streets.
        var isIp = PostflopOrder(hero) > PostflopOrder(caller);

        // Deal hero hand (any random hand class, then concrete cards).
        var hand = OpeningDrill.ByCombinations(random);
        var (first, second) = OpeningDrill.Cards(random, hand);

        // Deal a flop that doesn't duplicate hero's cards.
        var flop = DealFlop(random, first, second);

        // Classify the flop.
        var texture = BoardClassifier.Classify(flop.AsSpan());

        // Get reference c-bet decision: the majority play for this texture/position.
        var (frequency, size) = ReferenceCbetRanges.For(texture, isIp);
        var expected = frequency >= 0.5m ? CbetDecision.Bet : CbetDecision.Check;

        return new CbetSpot(format, hero, caller, hand, first, second, flop, texture, isIp, expected, size);
    }

    /// <summary>Whether the player's answer matches the expected decision for the spot.</summary>
    public static bool IsCorrect(CbetSpot spot, CbetDecision answer)
    {
        ArgumentNullException.ThrowIfNull(spot);
        return answer == spot.Expected;
    }

    /// <summary>All seats in preflop order per format (opener positions + big blind as caller).</summary>
    private static readonly Dictionary<TableFormat, PokerPosition[]> SeatsByFormat = new()
    {
        [TableFormat.HeadsUp] = [PokerPosition.SmallBlind, PokerPosition.BigBlind],
        [TableFormat.SuperShortHanded] = [PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind],
        [TableFormat.SixMax] = [PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind],
        [TableFormat.FullRing] = [PokerPosition.Utg, PokerPosition.Utg1, PokerPosition.Utg2, PokerPosition.Lojack, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind],
    };

    /// <summary>Pick a realistic caller: someone behind hero or from the blinds.</summary>
    private static PokerPosition PickCaller(Random random, PokerPosition hero, TableFormat format)
    {
        var seats = SeatsByFormat.GetValueOrDefault(format) ?? SeatsByFormat[TableFormat.SixMax];
        var callers = new List<PokerPosition>();

        var heroIndex = Array.IndexOf(seats, hero);
        for (var i = heroIndex + 1; i < seats.Length; i++)
        {
            callers.Add(seats[i]);
        }

        // BB is the most common cold-caller.
        if (callers.Contains(PokerPosition.BigBlind))
        {
            callers.Add(PokerPosition.BigBlind); // Weight BB more.
        }

        return callers[random.Next(callers.Count)];
    }

    /// <summary>Postflop action order: SB first (0), then BB, then position seats earliest to latest, BTN last.</summary>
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

    private static Card[] DealFlop(Random random, Card hero1, Card hero2)
    {
        var available = Deck.Where(c => c != hero1 && c != hero2).ToArray();
        var flop = new Card[3];
        var used = new HashSet<int>();
        for (var i = 0; i < 3; i++)
        {
            int idx;
            do { idx = random.Next(available.Length); } while (!used.Add(idx));
            flop[i] = available[idx];
        }

        return flop;
    }
}
