using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.Unibet;

public sealed class UnibetHandHistoryParser : IHandHistoryParser
{
    public PokerRoom Room => PokerRoom.Unibet;

    public HandHistoryParseResult Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var allLines = UnibetValues.SplitLines(content);

        // Split into hand blocks: each starts with "Unibet Hand #".
        var blocks = new List<(int StartLine, List<string> Lines)>();
        List<string>? current = null;
        var currentStart = 0;

        for (var i = 0; i < allLines.Length; i++)
        {
            var line = allLines[i].TrimEnd();
            if (line.StartsWith("Unibet Hand #", StringComparison.Ordinal))
            {
                current = [line];
                currentStart = i;
                blocks.Add((i, current));
            }
            else if (line.Length == 0 || line == UnibetValues.FileHeader)
            {
                // End of a block or file header — stop adding to current.
                if (current is not null && line.Length == 0)
                {
                    // Empty line terminates a block.
                    current = null;
                }

                continue;
            }
            else if (current is not null)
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
        foreach (var (startLine, blockLines) in blocks)
        {
            var (hand, error) = new UnibetHandReader(blockLines, startLine).Read();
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
    /// Builds tournament summaries from Unibet hand data. Unibet has a separate summary file,
    /// but inference from hands works as a fallback (same logic as Betclic).
    /// </summary>
    public IReadOnlyList<ParsedTournamentSummary> InferTournamentSummaries(IReadOnlyList<ParsedHand> hands)
    {
        var groups = new Dictionary<string, List<ParsedHand>>(StringComparer.Ordinal);
        foreach (var hand in hands)
        {
            if (hand.GameType != GameType.Tournament || hand.ExternalTournamentId is null)
                continue;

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
                summaries.Add(summary);
        }

        return summaries;
    }

    private static ParsedTournamentSummary? TryBuildSummary(string externalTournamentId, List<ParsedHand> hands)
    {
        var heroName = hands[0].HeroName;
        if (heroName is null) return null;

        var allEliminations = new List<ParsedElimination>();
        foreach (var hand in hands)
            allEliminations.AddRange(hand.Eliminations);

        var heroElimination = allEliminations.Find(e => e.PlayerName == heroName);
        if (heroElimination is null) return null;

        var prizePool = hands[0].TournamentPrizePool;
        if (prizePool is null)
        {
            var winner = allEliminations.Find(e => e.FinishPosition == 1);
            if (winner?.PrizeWinnings is { } winnerPrize)
                prizePool = winnerPrize;
        }

        var buyIn = hands[0].BuyIn;
        var registeredPlayers = hands.SelectMany(h => h.Seats).Select(s => s.PlayerName).Distinct(StringComparer.Ordinal).Count();
        var startedAt = hands.Min(h => h.StartedAt);

        return new ParsedTournamentSummary
        {
            Room = PokerRoom.Unibet,
            ExternalTournamentId = externalTournamentId,
            TournamentName = hands[0].TournamentName ?? $"Spin €{buyIn?.AmountExcludingFee + buyIn?.Fee}",
            PlayerName = heroName,
            PrizePoolBuyIn = buyIn?.AmountExcludingFee ?? 0m,
            BountyBuyIn = null,
            Fee = buyIn?.Fee ?? 0m,
            Currency = buyIn?.Currency ?? UnibetValues.Currency,
            RegisteredPlayers = registeredPlayers,
            Mode = "spin",
            Type = null,
            Speed = "hyper",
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
}
