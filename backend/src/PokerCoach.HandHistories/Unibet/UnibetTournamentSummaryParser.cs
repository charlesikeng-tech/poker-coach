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
        if (block.Count < 4) return null;

        var header = UnibetPatterns.SummaryHeader().Match(block[0]);
        if (!header.Success) return null;
        var externalId = header.Groups["id"].Value;

        // Parse metadata lines by pattern (order and presence varies: freerolls omit Total Prize Pool).
        decimal prizePoolBuyIn = 0m;
        decimal fee = 0m;
        int registeredPlayers = 0;
        decimal prizePool = 0m;
        DateTimeOffset startedAt = default;
        bool hasBuyIn = false, hasPlayers = false, hasStarted = false;

        int entryStartIndex = 1;
        for (var i = 1; i < block.Count; i++)
        {
            var line = block[i];

            if (!hasBuyIn)
            {
                var buyInMatch = UnibetPatterns.SummaryBuyIn().Match(line);
                if (buyInMatch.Success)
                {
                    decimal.TryParse(buyInMatch.Groups["buyIn"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out prizePoolBuyIn);
                    decimal.TryParse(buyInMatch.Groups["fee"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out fee);
                    hasBuyIn = true;
                    entryStartIndex = i + 1;
                    continue;
                }
            }

            if (!hasPlayers)
            {
                var playersMatch = UnibetPatterns.SummaryPlayers().Match(line);
                if (playersMatch.Success)
                {
                    int.TryParse(playersMatch.Groups["count"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out registeredPlayers);
                    hasPlayers = true;
                    entryStartIndex = i + 1;
                    continue;
                }
            }

            var poolMatch = UnibetPatterns.SummaryPrizePool().Match(line);
            if (poolMatch.Success)
            {
                decimal.TryParse(poolMatch.Groups["amount"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out prizePool);
                entryStartIndex = i + 1;
                continue;
            }

            if (!hasStarted)
            {
                var startedMatch = UnibetPatterns.SummaryStarted().Match(line);
                if (startedMatch.Success)
                {
                    var dateStr = startedMatch.Groups["date"].Value + " " + startedMatch.Groups["time"].Value;
                    DateTimeOffset.TryParseExact(dateStr, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out startedAt);
                    hasStarted = true;
                    entryStartIndex = i + 1;
                    continue;
                }
            }

            // Once we hit a non-metadata line, the rest is entries.
            break;
        }

        if (!hasStarted) return null;

        // Parse entries and find hero.
        string? heroName = null;
        int? heroPosition = null;
        var entries = new List<(int Position, string Name, decimal? Prize)>();
        for (var i = entryStartIndex; i < block.Count; i++)
        {
            var line = block[i];

            // Skip "still_playing" entries (tournament not yet finished for these players).
            if (UnibetPatterns.SummaryStillPlaying().IsMatch(line))
                continue;

            var entryMatch = UnibetPatterns.SummaryEntry().Match(line);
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

            var heroFinish = UnibetPatterns.SummaryHeroFinish().Match(line);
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

        // Determine mode from player count: Unibet Spins are ≤ 10 players with a lottery prize pool.
        var isSpin = registeredPlayers <= 10;
        var mode = isSpin ? "spin" : "mtt";
        var speed = isSpin ? "hyper" : null;
        var tournamentName = isSpin
            ? $"Spin €{prizePoolBuyIn + fee:0.##}"
            : $"Tournament €{prizePoolBuyIn + fee:0.##}";

        return new ParsedTournamentSummary
        {
            Room = PokerRoom.Unibet,
            ExternalTournamentId = externalId,
            TournamentName = tournamentName,
            PlayerName = heroName,
            PrizePoolBuyIn = prizePoolBuyIn,
            BountyBuyIn = null,
            Fee = fee,
            Currency = UnibetValues.Currency,
            RegisteredPlayers = registeredPlayers,
            Mode = mode,
            Type = null,
            Speed = speed,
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
