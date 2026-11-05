using System.Globalization;
using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.Unibet;

public sealed class UnibetTournamentSummaryParser : ITournamentSummaryParser
{
    public PokerRoom Room => PokerRoom.Unibet;

    public TournamentSummaryParseResult Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var lines = UnibetValues.SplitLines(content);
        var blocks = SplitBlocks(lines);
        if (blocks.Count == 0)
        {
            return new TournamentSummaryParseResult(null, [new ParseError(ParseErrorCodes.EmptyFile, 1, null)]);
        }

        // Unibet summary files can contain multiple tournament summaries.
        // We parse all of them and return the last one (most recent import).
        // But the interface expects a single summary. For multi-summary files,
        // we'd need to extend the interface. For now, return the first one.
        var summary = TryParseSummary(blocks[0]);
        if (summary is null)
        {
            return new TournamentSummaryParseResult(null, [new ParseError(ParseErrorCodes.UnrecognizedFormat, 1, null)]);
        }

        return new TournamentSummaryParseResult(summary, []);
    }

    /// <summary>Parses all summaries from a multi-tournament file.</summary>
    internal IReadOnlyList<ParsedTournamentSummary> ParseAll(string content)
    {
        var lines = UnibetValues.SplitLines(content);
        var blocks = SplitBlocks(lines);
        var summaries = new List<ParsedTournamentSummary>();
        foreach (var block in blocks)
        {
            var summary = TryParseSummary(block);
            if (summary is not null)
                summaries.Add(summary);
        }

        return summaries;
    }

    private static List<List<string>> SplitBlocks(string[] lines)
    {
        var blocks = new List<List<string>>();
        List<string>? current = null;
        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();
            if (line.Length == 0 || line == UnibetValues.SummaryFileHeader)
            {
                if (current is { Count: > 0 })
                    current = null;
                continue;
            }

            if (line.StartsWith("Unibet Tournament #", StringComparison.Ordinal))
            {
                current = [line];
                blocks.Add(current);
            }
            else
            {
                current?.Add(line);
            }
        }

        return blocks;
    }

    private static ParsedTournamentSummary? TryParseSummary(List<string> block)
    {
        if (block.Count < 5) return null;

        var header = UnibetPatterns.SummaryHeader().Match(block[0]);
        if (!header.Success) return null;
        var externalId = header.Groups["id"].Value;

        var buyInMatch = UnibetPatterns.SummaryBuyIn().Match(block[1]);
        if (!buyInMatch.Success) return null;
        if (!decimal.TryParse(buyInMatch.Groups["buyIn"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var prizePoolBuyIn))
            return null;
        if (!decimal.TryParse(buyInMatch.Groups["fee"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var fee))
            return null;

        var playersMatch = UnibetPatterns.SummaryPlayers().Match(block[2]);
        if (!playersMatch.Success) return null;
        if (!int.TryParse(playersMatch.Groups["count"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var registeredPlayers))
            return null;

        var poolMatch = UnibetPatterns.SummaryPrizePool().Match(block[3]);
        if (!poolMatch.Success) return null;
        if (!decimal.TryParse(poolMatch.Groups["amount"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var prizePool))
            return null;

        var startedMatch = UnibetPatterns.SummaryStarted().Match(block[4]);
        if (!startedMatch.Success) return null;
        var dateStr = startedMatch.Groups["date"].Value + " " + startedMatch.Groups["time"].Value;
        if (!DateTimeOffset.TryParseExact(dateStr, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var startedAt))
            return null;

        // Parse entries and find hero.
        string? heroName = null;
        int? heroPosition = null;
        var entries = new List<(int Position, string Name, decimal? Prize)>();
        for (var i = 5; i < block.Count; i++)
        {
            var entryMatch = UnibetPatterns.SummaryEntry().Match(block[i]);
            if (entryMatch.Success)
            {
                if (!int.TryParse(entryMatch.Groups["position"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var pos))
                    continue;
                decimal? prize = null;
                if (entryMatch.Groups["prize"].Success
                    && decimal.TryParse(entryMatch.Groups["prize"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var p))
                {
                    prize = p;
                }

                entries.Add((pos, entryMatch.Groups["name"].Value, prize));
                continue;
            }

            var heroFinish = UnibetPatterns.SummaryHeroFinish().Match(block[i]);
            if (heroFinish.Success)
            {
                if (int.TryParse(heroFinish.Groups["position"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var heroPos))
                    heroPosition = heroPos;
            }
        }

        // Find hero by matching the "You finished in Nth place" with the entry at that position.
        if (heroPosition is not null)
        {
            var heroEntry = entries.Find(e => e.Position == heroPosition);
            if (heroEntry.Name is not null)
                heroName = heroEntry.Name;
        }

        if (heroName is null) return null;

        // Find hero's prize from their entry.
        decimal? heroPrize = entries.Find(e => e.Name == heroName).Prize;

        return new ParsedTournamentSummary
        {
            Room = PokerRoom.Unibet,
            ExternalTournamentId = externalId,
            TournamentName = $"Spin €{prizePoolBuyIn + fee:0.##}",
            PlayerName = heroName,
            PrizePoolBuyIn = prizePoolBuyIn,
            BountyBuyIn = null,
            Fee = fee,
            Currency = UnibetValues.Currency,
            RegisteredPlayers = registeredPlayers,
            Mode = "sng",
            Type = null,
            Speed = "hyper",
            FlightId = null,
            PrizePool = prizePool,
            StartedAt = startedAt,
            Entries =
            [
                new ParsedTournamentEntry(
                    EntryNumber: 1,
                    LateRegistration: false,
                    PlayedDuration: null,
                    FinishPosition: heroPosition,
                    PrizeWinnings: heroPrize,
                    BountyWinnings: null),
            ],
        };
    }
}
