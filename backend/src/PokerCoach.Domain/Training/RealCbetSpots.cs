using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Domain.Training;

/// <summary>What the hero actually did on the flop when he had a c-bet opportunity.</summary>
public enum RealCbetAction
{
    Check,
    Bet,
}

/// <summary>One real c-bet spot of the hero, as extracted from his facts and hand details.</summary>
/// <param name="HeroCards">"AhKd".</param>
/// <param name="Board">At least 3 card strings ("Ah", "Ks", "7d", …).</param>
public sealed record RealCbetRow(
    Guid HandId,
    DateTimeOffset PlayedAt,
    TableFormat Format,
    PokerPosition HeroPosition,
    PokerPosition CallerPosition,
    decimal StackBigBlinds,
    string HeroCards,
    IReadOnlyList<string> Board,
    bool DidCbet);

/// <summary>A real c-bet spot turned into a drill: the hero's actual decision beside the reference.</summary>
public sealed record RealCbetSpot(Guid HandId, DateTimeOffset PlayedAt, CbetSpot Spot, RealCbetAction Actual, CbetDecision Expected)
{
    /// <summary>The hero's real decision differed from the answer key.</summary>
    public bool Missed => Actual switch
    {
        RealCbetAction.Bet => Expected != CbetDecision.Bet,
        RealCbetAction.Check => Expected != CbetDecision.Check,
        _ => true,
    };
}

/// <summary>
/// The quiz on the player's own c-bet spots: did he bet or check on the flop as the preflop raiser,
/// judged against <see cref="ReferenceCbetRanges"/> for the board texture and positional advantage.
/// </summary>
public static class RealCbetSpots
{
    /// <returns>Null when the spot cannot be judged: unreadable cards, insufficient board.</returns>
    public static RealCbetSpot? From(RealCbetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.HeroCards.Length != 4
            || !Card.TryParse(row.HeroCards[..2], out var first)
            || !Card.TryParse(row.HeroCards[2..], out var second)
            || first == second)
        {
            return null;
        }

        if (row.Board.Count < 3)
        {
            return null;
        }

        var flop = new Card[3];
        for (var i = 0; i < 3; i++)
        {
            if (!Card.TryParse(row.Board[i], out var card))
            {
                return null;
            }

            flop[i] = card;
        }

        var texture = BoardClassifier.Classify(flop.AsSpan());
        var isIp = IsInPosition(row.Format, row.HeroPosition, row.CallerPosition);

        var (frequency, size) = ReferenceCbetRanges.For(texture, isIp);
        var expected = frequency >= 0.5m ? CbetDecision.Bet : CbetDecision.Check;

        var hand = HandClass.Of(first, second);
        var spot = new CbetSpot(row.Format, row.HeroPosition, row.CallerPosition, hand, first, second, flop, texture, isIp, expected, size);
        var actual = row.DidCbet ? RealCbetAction.Bet : RealCbetAction.Check;

        return new RealCbetSpot(row.HandId, row.PlayedAt, spot, actual, expected);
    }

    /// <summary>
    /// Whether the hero acts after the caller postflop (is in position).
    /// In HU, the SB is also the BTN and acts last postflop.
    /// </summary>
    internal static bool IsInPosition(TableFormat format, PokerPosition hero, PokerPosition caller)
    {
        if (format == TableFormat.HeadsUp)
        {
            return hero == PokerPosition.SmallBlind;
        }

        return PostflopOrder(hero) > PostflopOrder(caller);
    }

    internal static int PostflopOrder(PokerPosition position) => position switch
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
}
