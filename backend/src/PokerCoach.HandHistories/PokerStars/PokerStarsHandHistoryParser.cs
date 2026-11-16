using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.PokerStars;

/// <summary>
/// Parses PokerStars No-Limit Hold'em tournament hand-history files.
/// Strict: a hand is accepted only when every line is understood and its chips balance. Rejected hands
/// are reported as errors; the other hands in the file are still returned.
/// </summary>
public sealed class PokerStarsHandHistoryParser : IHandHistoryParser
{
    public PokerRoom Room => PokerRoom.PokerStars;

    public HandHistoryParseResult Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var lines = PokerStarsValues.SplitLines(content);
        var blocks = SplitIntoHandBlocks(lines);

        if (blocks.Count == 0)
        {
            return new HandHistoryParseResult([], [new ParseError(ParseErrorCodes.EmptyFile, 1, null)]);
        }

        var hands = new List<ParsedHand>(blocks.Count);
        var errors = new List<ParseError>();
        foreach (var block in blocks)
        {
            var (hand, error) = new PokerStarsHandReader(block).Read();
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
    /// Infer tournament summaries from hands — PokerStars tournament summaries are separate files, but for
    /// hands-only files we can infer basic summary data from the elimination lines within the hands.
    /// </summary>
    public IReadOnlyList<ParsedTournamentSummary> InferTournamentSummaries(IReadOnlyList<ParsedHand> hands)
    {
        if (hands.Count == 0)
        {
            return [];
        }

        // Group by tournament; for each, find the hero's elimination (if any).
        var tournaments = hands.GroupBy(h => h.ExternalTournamentId).ToList();
        var summaries = new List<ParsedTournamentSummary>();

        foreach (var group in tournaments)
        {
            var tournamentId = group.Key;
            if (tournamentId is null)
            {
                continue;
            }

            var firstHand = group.First();
            var heroName = firstHand.HeroName;
            if (heroName is null || firstHand.BuyIn is null)
            {
                continue;
            }

            // Find hero's finish position from elimination lines.
            int? finishPosition = null;
            foreach (var hand in group)
            {
                var elimination = hand.Eliminations.FirstOrDefault(e => e.PlayerName == heroName);
                if (elimination is not null)
                {
                    finishPosition = elimination.FinishPosition;
                    break;
                }
            }

            var lastHand = group.Last();
            var entry = new ParsedTournamentEntry(
                EntryNumber: 1,
                LateRegistration: false,
                PlayedDuration: lastHand.StartedAt - firstHand.StartedAt,
                FinishPosition: finishPosition,
                PrizeWinnings: null,
                BountyWinnings: null);

            summaries.Add(new ParsedTournamentSummary
            {
                Room = PokerRoom.PokerStars,
                ExternalTournamentId = tournamentId,
                TournamentName = firstHand.TournamentName ?? tournamentId,
                PlayerName = heroName,
                PrizePoolBuyIn = firstHand.BuyIn.AmountExcludingFee,
                BountyBuyIn = null,
                Fee = firstHand.BuyIn.Fee,
                Currency = firstHand.BuyIn.Currency,
                RegisteredPlayers = 0,
                Mode = null,
                Type = null,
                Speed = null,
                FlightId = null,
                PrizePool = 0,
                StartedAt = firstHand.StartedAt,
                Entries = [entry],
            });
        }

        return summaries;
    }

    private static List<List<SourceLine>> SplitIntoHandBlocks(string[] lines)
    {
        var blocks = new List<List<SourceLine>>();
        List<SourceLine>? current = null;

        for (var i = 0; i < lines.Length; i++)
        {
            var text = lines[i];
            if (text.Length == 0)
            {
                continue;
            }

            // Skip transcript separator lines ("*********** # 2 **************").
            // In-hand markers (*** FLOP ***, *** SUMMARY ***) always start with "*** " (3 stars + space).
            if (text.Length > 3 && text[0] == '*' && text[1] == '*' && text[2] == '*' && text[3] != ' ')
            {
                continue;
            }

            if (text.StartsWith(PokerStarsValues.HandHeaderPrefix, StringComparison.Ordinal))
            {
                current = [new SourceLine(i + 1, text)];
                blocks.Add(current);
            }
            else if (current is not null)
            {
                current.Add(new SourceLine(i + 1, text));
            }
            // Lines before the first hand header (transcript header, separator lines) are silently skipped.
        }

        return blocks;
    }
}
