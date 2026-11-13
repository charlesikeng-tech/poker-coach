using System.Globalization;
using System.Text;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Coaching;

/// <summary>
/// Writes a hand as a short, anonymous story for the model: players are named by position only, amounts
/// are in big blinds, nothing identifies a person, a tournament or a room (ADR-0008, principle 3).
/// </summary>
public static class HandNarrator
{
    private static readonly Dictionary<PokerPosition, string> Labels = new()
    {
        [PokerPosition.Utg] = "UTG",
        [PokerPosition.Utg1] = "UTG+1",
        [PokerPosition.Utg2] = "UTG+2",
        [PokerPosition.Lojack] = "LJ",
        [PokerPosition.Hijack] = "HJ",
        [PokerPosition.Cutoff] = "CO",
        [PokerPosition.Button] = "BTN",
        [PokerPosition.SmallBlind] = "SB",
        [PokerPosition.BigBlind] = "BB",
    };

    public static string Label(PokerPosition position) => Labels[position];

    /// <summary>Collects the distinct opponent names from a set of hands.</summary>
    public static HashSet<string> OpponentNames(IEnumerable<ExampleHand> hands) =>
        hands
            .SelectMany(h => h.Hand.Seats.Where(s => s.Player != h.Hand.Hero).Select(s => s.Player))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>Builds the opponent-name → PlayerType map from stats, for use with <see cref="Tell"/>.</summary>
    public static Dictionary<string, PlayerType> ClassifyOpponents(IReadOnlyDictionary<string, OpponentStats> stats, TableFormat? format = null) =>
        stats
            .Select(kvp => (kvp.Key, Type: kvp.Value.Classify(format)))
            .Where(x => x.Type != PlayerType.Unknown)
            .ToDictionary(x => x.Key, x => x.Type, StringComparer.Ordinal);

    public static string Tell(ExampleHand example, IReadOnlyDictionary<string, PlayerType>? opponentTypes = null)
    {
        ArgumentNullException.ThrowIfNull(example);

        var hand = example.Hand;
        var positions = PositionResolver.Resolve(hand);
        var dealt = hand.Actions.Select(a => a.Player).ToHashSet(StringComparer.Ordinal);
        string Name(string player)
        {
            if (player == hand.Hero)
                return $"Hero ({(positions.TryGetValue(player, out var hp) ? Labels[hp] : "?")})";
            var label = positions.TryGetValue(player, out var p) ? Labels[p] : "Villain";
            if (opponentTypes is not null && opponentTypes.TryGetValue(player, out var type) && type != PlayerType.Unknown)
                return $"{label} [{type}]";
            return label;
        }
        string Bb(long chips) => Math.Round((decimal)chips / hand.BigBlind, 1).ToString(CultureInfo.InvariantCulture) + " BB";

        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Level {example.Level}, {dealt.Count} players");
        if (example.Ante is > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $", ante {Bb(example.Ante.Value)}");
        }

        text.AppendLine(".");
        text.Append("Stacks: ");
        text.AppendJoin(", ", hand.Seats
            .Where(s => dealt.Contains(s.Player))
            .Select(s => $"{Name(s.Player)} {Bb(s.Stack)}"));
        text.AppendLine(".");
        if (example.HeroCards is { Length: > 0 } cards)
        {
            var label = HandClass.TryParseHoldings(cards, out var hc) ? $"{cards} ({hc})" : cards;
            text.AppendLine(CultureInfo.InvariantCulture, $"Hero holds {label}.");
        }

        foreach (var street in new[] { Street.Preflop, Street.Flop, Street.Turn, Street.River })
        {
            var actions = hand.Actions
                .Where(a => a.Street == street && a.Kind is not (ActionKind.PostAnte or ActionKind.PostSmallBlind or ActionKind.PostBigBlind))
                .ToList();
            var boardCount = street switch { Street.Flop => 3, Street.Turn => 4, Street.River => 5, _ => 0 };
            if (example.Board.Count < boardCount)
            {
                // The hand ended before this street.
                continue;
            }

            text.Append(street switch { Street.Preflop => "Preflop", Street.Flop => "Flop", Street.Turn => "Turn", _ => "River" });
            if (boardCount > 0)
            {
                text.Append(" [").AppendJoin(' ', example.Board.Take(boardCount)).Append(']');
            }

            text.Append(": ");
            var streetHigh = street == Street.Preflop ? hand.BigBlind : 0L;
            var parts = new List<string>(actions.Count);
            foreach (var a in actions)
            {
                if (a.Kind == ActionKind.Bet) streetHigh = a.Amount;
                else if (a.Kind is not ActionKind.Fold and not ActionKind.Check and not ActionKind.Call) streetHigh += a.Amount;
                var part = a.Kind switch
                {
                    ActionKind.Fold => $"{Name(a.Player)} folds",
                    ActionKind.Check => $"{Name(a.Player)} checks",
                    ActionKind.Call => $"{Name(a.Player)} calls {Bb(a.Amount)}",
                    ActionKind.Bet => $"{Name(a.Player)} bets {Bb(a.Amount)}",
                    _ => $"{Name(a.Player)} raises to {Bb(streetHigh)}",
                };
                parts.Add(part + (a.IsAllIn ? " (all-in)" : string.Empty));
            }

            text.AppendJoin("; ", parts);
            text.AppendLine(".");
        }

        // Cards opponents showed are facts of the hand; anything not shown stays unknown.
        var shown = (hand.KnownCards ?? new Dictionary<string, (Card First, Card Second)>())
            .Where(k => k.Key != hand.Hero)
            .Select(k => $"{Name(k.Key)} {k.Value.First}{k.Value.Second}")
            .ToList();
        if (shown.Count > 0)
        {
            text.Append("Shown: ").AppendJoin(", ", shown).AppendLine(".");
        }

        var won = hand.Collected.GetValueOrDefault(hand.Hero);
        var invested = hand.Actions.Where(a => a.Player == hand.Hero).Sum(a => a.Amount);
        text.Append(CultureInfo.InvariantCulture, $"Result for Hero: {(won - invested >= 0 ? "+" : string.Empty)}{Bb(won - invested)}.");
        return text.ToString();
    }
}
