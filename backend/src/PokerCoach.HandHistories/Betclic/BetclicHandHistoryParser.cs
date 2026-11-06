using System.Globalization;
using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.Betclic;

public sealed class BetclicHandHistoryParser : IHandHistoryParser
{
    public PokerRoom Room => PokerRoom.Betclic;

    public HandHistoryParseResult Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var blocks = new List<List<SourceLine>>();
        List<SourceLine>? current = null;
        var lines = BetclicValues.SplitLines(content);
        for (var index = 0; index < lines.Length; index++)
        {
            var line = new SourceLine(index + 1, lines[index]);
            if (line.Text == BetclicValues.HeaderMarker)
            {
                current = [line];
                blocks.Add(current);
            }
            else if (line.Text.Length == 0 || IsBlockSeparator(line.Text))
            {
                continue;
            }
            else if (current is null)
            {
                return new HandHistoryParseResult([], [new ParseError(ParseErrorCodes.UnrecognizedFormat, line.Number, null)]);
            }
            else
            {
                current.Add(line);
            }
        }

        if (blocks.Count == 0)
        {
            return new HandHistoryParseResult([], [new ParseError(ParseErrorCodes.EmptyFile, 1, null)]);
        }

        var hands = new List<ParsedHand>(blocks.Count);
        var errors = new List<ParseError>();
        foreach (var block in blocks)
        {
            var (hand, error) = new BetclicHandReader(block).Read();
            if (hand is not null)
            {
                hands.Add(hand);
            }
            else if (error is not null)
            {
                errors.Add(error);
            }
        }

        return new HandHistoryParseResult(hands, errors);
    }

    /// <summary>
    /// Builds <see cref="ParsedTournamentSummary"/> for Betclic tournaments that have no separate summary
    /// file. A summary is inferred only when the last hand of a tournament contains finish-position
    /// eliminations (the hero's finish is known).
    /// </summary>
    public IReadOnlyList<ParsedTournamentSummary> InferTournamentSummaries(IReadOnlyList<ParsedHand> hands)
    {
        // Group tournament hands by external tournament id.
        var groups = new Dictionary<string, List<ParsedHand>>(StringComparer.Ordinal);
        foreach (var hand in hands)
        {
            if (hand.GameType != GameType.Tournament || hand.ExternalTournamentId is null)
            {
                continue;
            }

            if (!groups.TryGetValue(hand.ExternalTournamentId, out var list))
            {
                list = [];
                groups[hand.ExternalTournamentId] = list;
            }

            list.Add(hand);
        }

        var summaries = new List<ParsedTournamentSummary>();
        foreach (var (externalId, tournamentHands) in groups)
        {
            var summary = TryBuildSummary(externalId, tournamentHands);
            if (summary is not null)
            {
                summaries.Add(summary);
            }
        }

        return summaries;
    }

    private static ParsedTournamentSummary? TryBuildSummary(string externalTournamentId, List<ParsedHand> hands)
    {
        // The hero must be known and consistent across hands.
        var heroName = hands[0].HeroName;
        if (heroName is null)
        {
            return null;
        }

        // Collect all eliminations across hands of this tournament.
        var allEliminations = new List<ParsedElimination>();
        foreach (var hand in hands)
        {
            allEliminations.AddRange(hand.Eliminations);
        }

        var registeredPlayers = hands.SelectMany(h => h.Seats).Select(s => s.PlayerName).Distinct(StringComparer.Ordinal).Count();

        // The hero must have a finish position to infer a summary.
        var heroElimination = allEliminations.Find(e => e.PlayerName == heroName);

        // Fallback: if no "finished" line but a bounty award shows the hero was eliminated
        // (e.g. Betclic MTT 3-max where the "finished Nth" line is sometimes absent), infer
        // the elimination with the table-level player count as position.
        if (heroElimination is null)
        {
            var wasEliminated = hands.SelectMany(h => h.BountyAwards).Any(b => b.EliminatedPlayer == heroName);
            if (!wasEliminated)
            {
                return null;
            }

            heroElimination = new ParsedElimination(heroName, registeredPlayers);
        }

        // In multi-table tournaments the distinct players from our table undercount the total field.
        // The finish position is a better lower bound when available (e.g. "finished 295th" with only 3 table players).
        registeredPlayers = Math.Max(registeredPlayers, heroElimination.FinishPosition);

        // Prize pool: from the hand header (every hand of the tournament carries it).
        var prizePool = hands[0].TournamentPrizePool;

        // Fallback: derive prize pool from the 1st-place prize (winner-takes-all in standard Spins).
        if (prizePool is null)
        {
            var winner = allEliminations.Find(e => e.FinishPosition == 1);
            if (winner?.PrizeWinnings is { } winnerPrize)
            {
                prizePool = winnerPrize;
            }
        }

        var buyIn = hands[0].BuyIn;
        var startedAt = hands.Min(h => h.StartedAt);

        // Determine mode/speed from tournament name heuristics.
        var tournamentName = hands[0].TournamentName ?? string.Empty;
        var isSpin = tournamentName.Contains("Spin", StringComparison.OrdinalIgnoreCase);
        var mode = isSpin ? "spin" : null;
        var speed = isSpin ? "hyper" : null;

        return new ParsedTournamentSummary
        {
            Room = PokerRoom.Betclic,
            ExternalTournamentId = externalTournamentId,
            TournamentName = tournamentName,
            PlayerName = heroName,
            PrizePoolBuyIn = buyIn?.AmountExcludingFee ?? 0m,
            BountyBuyIn = null,
            Fee = buyIn?.Fee ?? 0m,
            Currency = buyIn?.Currency ?? BetclicValues.Currency,
            RegisteredPlayers = registeredPlayers,
            Mode = mode,
            Type = null,
            Speed = speed,
            FlightId = null,
            PrizePool = prizePool ?? 0m,
            StartedAt = startedAt,
            Entries =
            [
                new ParsedTournamentEntry(
                    EntryNumber: 1,
                    LateRegistration: false,
                    PlayedDuration: null,
                    FinishPosition: heroElimination.FinishPosition,
                    PrizeWinnings: heroElimination.PrizeWinnings,
                    BountyWinnings: null),
            ],
        };
    }

    /// <summary>Block separator between hands in tournament exports (e.g. "------------").</summary>
    private static bool IsBlockSeparator(string text)
    {
        if (text.Length < 3)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (c != '-')
            {
                return false;
            }
        }

        return true;
    }
}

internal readonly record struct SourceLine(int Number, string Text);
