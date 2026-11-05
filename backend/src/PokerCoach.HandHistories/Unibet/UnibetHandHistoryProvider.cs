using System.Diagnostics.CodeAnalysis;
using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.Unibet;

public sealed class UnibetHandHistoryProvider : IHandHistoryProvider
{
    public PokerRoom Room => PokerRoom.Unibet;

    public IHandHistoryParser HandHistories { get; } = new UnibetHandHistoryParser();

    public ITournamentSummaryParser TournamentSummaries { get; } = new UnibetTournamentSummaryParser();

    public HandHistoryFileKind Detect(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        using var reader = new StringReader(content.TrimStart('﻿'));
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.TrimEnd();
            if (trimmed.Length == 0) continue;

            if (trimmed == UnibetValues.FileHeader)
                return HandHistoryFileKind.HandHistory;

            if (trimmed == UnibetValues.SummaryFileHeader)
                return HandHistoryFileKind.TournamentSummary;

            if (trimmed.StartsWith("Unibet Hand #", StringComparison.Ordinal))
                return HandHistoryFileKind.HandHistory;

            if (trimmed.StartsWith("Unibet Tournament #", StringComparison.Ordinal))
                return HandHistoryFileKind.TournamentSummary;

            return HandHistoryFileKind.Unknown;
        }

        return HandHistoryFileKind.Unknown;
    }

    /// <summary>
    /// Unibet hand IDs are sequential integers. The hand ID itself serves as the table sequence.
    /// </summary>
    public bool TryReadTableSequence(string externalHandId, [NotNullWhen(true)] out TableSequence? sequence)
    {
        ArgumentNullException.ThrowIfNull(externalHandId);
        sequence = null;

        if (!long.TryParse(externalHandId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number))
            return false;

        sequence = new TableSequence(externalHandId, number);
        return true;
    }
}
