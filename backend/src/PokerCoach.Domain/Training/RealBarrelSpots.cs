using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Domain.Training;

/// <summary>What the hero actually did when he had a barrel opportunity on the turn or river.</summary>
public enum RealBarrelAction
{
    Check,
    Bet,
}

/// <summary>One real barrel spot of the hero, as extracted from his facts and hand details.</summary>
/// <param name="HeroCards">"AhKd".</param>
/// <param name="Board">At least 4 (turn) or 5 (river) card strings.</param>
/// <param name="Street">Turn or River.</param>
public sealed record RealBarrelRow(
    Guid HandId,
    DateTimeOffset PlayedAt,
    TableFormat Format,
    PokerPosition HeroPosition,
    PokerPosition CallerPosition,
    decimal StackBigBlinds,
    string HeroCards,
    IReadOnlyList<string> Board,
    PostflopStreet Street,
    bool DidBarrel);

/// <summary>A real barrel spot turned into a drill: the hero's actual decision beside the reference.</summary>
public sealed record RealBarrelSpot(Guid HandId, DateTimeOffset PlayedAt, PostflopSpot Spot, RealBarrelAction Actual, BarrelDecision Expected)
{
    /// <summary>The hero's real decision differed from the answer key.</summary>
    public bool Missed => Actual switch
    {
        RealBarrelAction.Bet => Expected != BarrelDecision.Bet,
        RealBarrelAction.Check => Expected != BarrelDecision.Check,
        _ => true,
    };
}

/// <summary>
/// The quiz on the player's own barrel spots: did he bet or check the turn/river as the preflop raiser
/// who already c-bet, judged against <see cref="ReferenceBarrelRanges"/> for the board development.
/// </summary>
public static class RealBarrelSpots
{
    /// <returns>Null when the spot cannot be judged: unreadable cards, insufficient board.</returns>
    public static RealBarrelSpot? From(RealBarrelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.HeroCards.Length != 4
            || !Card.TryParse(row.HeroCards[..2], out var first)
            || !Card.TryParse(row.HeroCards[2..], out var second)
            || first == second)
        {
            return null;
        }

        var minBoard = row.Street == PostflopStreet.River ? 5 : 4;
        if (row.Board.Count < minBoard)
        {
            return null;
        }

        // Parse board cards.
        var flop = new Card[3];
        for (var i = 0; i < 3; i++)
        {
            if (!Card.TryParse(row.Board[i], out var card))
            {
                return null;
            }

            flop[i] = card;
        }

        if (!Card.TryParse(row.Board[3], out var turn))
        {
            return null;
        }

        Card? river = null;
        TurnCardEffect? riverEffect = null;
        if (row.Street == PostflopStreet.River)
        {
            if (!Card.TryParse(row.Board[4], out var riverCard))
            {
                return null;
            }

            river = riverCard;
            riverEffect = PostflopDrill.ClassifyRiverEffect(flop, turn, riverCard);
        }

        var flopTexture = BoardClassifier.Classify(flop.AsSpan());
        var turnEffect = TurnCardClassifier.Classify(flop.AsSpan(), turn);
        var isIp = RealCbetSpots.IsInPosition(row.Format, row.HeroPosition, row.CallerPosition);

        decimal frequency;
        CbetSize size;
        if (row.Street == PostflopStreet.River)
        {
            (frequency, size) = ReferenceBarrelRanges.ForRiver(flopTexture, turnEffect, riverEffect!.Value, isIp);
        }
        else
        {
            (frequency, size) = ReferenceBarrelRanges.ForTurn(flopTexture, turnEffect, isIp);
        }

        var expected = ReferenceBarrelRanges.Decide(frequency);
        var hand = HandClass.Of(first, second);

        var spot = new PostflopSpot(
            row.Format, row.HeroPosition, row.CallerPosition, hand, first, second,
            flop, turn, river, flopTexture, turnEffect, riverEffect, isIp,
            row.Street, expected, size, frequency);

        var actual = row.DidBarrel ? RealBarrelAction.Bet : RealBarrelAction.Check;

        return new RealBarrelSpot(row.HandId, row.PlayedAt, spot, actual, expected);
    }
}
