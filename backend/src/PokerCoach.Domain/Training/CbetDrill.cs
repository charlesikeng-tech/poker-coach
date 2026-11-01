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

    /// <summary>Positions that can open preflop (all except BB, who doesn't "open" in this drill context).</summary>
    private static readonly PokerPosition[] Openers6Max =
        [PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind];

    /// <summary>
    /// Deal a c-bet drill spot: random hero position, one caller behind or from the blinds, random flop.
    /// </summary>
    public static CbetSpot Deal(Random random, TableFormat format)
    {
        ArgumentNullException.ThrowIfNull(random);

        // Pick hero opener position.
        var hero = Openers6Max[random.Next(Openers6Max.Length)];

        // Pick a caller position (someone behind hero or a blind).
        var caller = PickCaller(random, hero);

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

    /// <summary>Pick a realistic caller: someone behind hero or from the blinds.</summary>
    private static PokerPosition PickCaller(Random random, PokerPosition hero)
    {
        // Possible callers: positions after hero, plus blinds if hero is not a blind.
        var callers = new List<PokerPosition>();

        var all6Max = new[]
        {
            PokerPosition.Utg, PokerPosition.Hijack, PokerPosition.Cutoff,
            PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind,
        };

        var heroIndex = Array.IndexOf(all6Max, hero);
        for (var i = heroIndex + 1; i < all6Max.Length; i++)
        {
            callers.Add(all6Max[i]);
        }

        // BB is the most common cold-caller.
        if (callers.Contains(PokerPosition.BigBlind))
        {
            callers.Add(PokerPosition.BigBlind); // Weight BB more.
        }

        return callers[random.Next(callers.Count)];
    }

    /// <summary>Postflop action order: SB = 0, BB = 1, UTG = 2, ... BTN = 5.</summary>
    private static int PostflopOrder(PokerPosition position) => position switch
    {
        PokerPosition.SmallBlind => 0,
        PokerPosition.BigBlind => 1,
        PokerPosition.Utg => 2,
        PokerPosition.Hijack => 3,
        PokerPosition.Cutoff => 4,
        PokerPosition.Button => 5,
        _ => 3,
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
