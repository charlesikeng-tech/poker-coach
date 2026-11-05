using System.Globalization;

namespace PokerCoach.HandHistories.Unibet;

internal static class UnibetValues
{
    internal const string FileHeader = "=== HAND HISTORIES ===";
    internal const string SummaryFileHeader = "=== TOURNAMENT SUMMARIES ===";
    internal const string Currency = "EUR";

    internal const string SeatedPlayersMarker = "*** Seated players ***";
    internal const string BlindsAndButtonMarker = "*** Blinds and button ***";
    internal const string HoleCardsMarker = "*** Hole cards ***";
    internal const string PreflopMarker = "*** Preflop ***";
    internal const string ShowdownMarker = "*** Showdown ***";
    internal const string SummaryMarker = "*** Summary ***";

    internal static string[] SplitLines(string content) =>
        content.Split(["\r\n", "\n"], StringSplitOptions.None);

    internal static bool TryParseChips(string text, out long chips)
    {
        chips = 0;
        // Unibet prints tournament chips as "500" or "10.00" for blinds.
        // Blinds like "10.00" are decimal but represent whole chips; we store as long.
        if (text.Contains('.'))
        {
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var dec))
                return false;
            chips = (long)dec;
            return true;
        }

        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out chips);
    }
}
