using System.Diagnostics.CodeAnalysis;
using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.PokerStars;

/// <summary>
/// PokerStars hand history provider. Detects tournament hand-history files; tournament summary files are
/// not yet supported (PokerStars stores them separately from hand histories).
/// </summary>
public sealed class PokerStarsHandHistoryProvider : IHandHistoryProvider
{
    public PokerRoom Room => PokerRoom.PokerStars;

    public IHandHistoryParser HandHistories { get; } = new PokerStarsHandHistoryParser();

    public ITournamentSummaryParser TournamentSummaries { get; } = new PokerStarsTournamentSummaryParser();

    public HandHistoryFileKind Detect(string content)
    {
        // Skip optional BOM and blank lines; find the first meaningful line.
        var lines = content.TrimStart('﻿').Split('\n');
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith(PokerStarsValues.HandHeaderPrefix, StringComparison.Ordinal))
            {
                return HandHistoryFileKind.HandHistory;
            }

            // Transcript header: "Transcript for last ..." — keep scanning for the first hand.
            if (line.StartsWith("Transcript for last ", StringComparison.Ordinal)
                || line.StartsWith("***", StringComparison.Ordinal))
            {
                continue;
            }

            // Unknown content before any hand header.
            return HandHistoryFileKind.Unknown;
        }

        return HandHistoryFileKind.Unknown;
    }

    /// <summary>
    /// PokerStars hand IDs are global sequential numbers (not per-table), so they don't carry table
    /// sequence information.
    /// </summary>
    public bool TryReadTableSequence(string externalHandId, [NotNullWhen(true)] out TableSequence? sequence)
    {
        sequence = null;
        return false;
    }
}

/// <summary>PokerStars tournament summary parser — not yet implemented (separate file format).</summary>
internal sealed class PokerStarsTournamentSummaryParser : ITournamentSummaryParser
{
    public PokerRoom Room => PokerRoom.PokerStars;

    public TournamentSummaryParseResult Parse(string content) =>
        new(null, [new ParseError(ParseErrorCodes.UnrecognizedFormat, 1, null)]);
}
