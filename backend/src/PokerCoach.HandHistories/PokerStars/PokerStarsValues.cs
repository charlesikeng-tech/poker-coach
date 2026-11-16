using System.Globalization;
using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.PokerStars;

/// <summary>Number, date and card conversions for PokerStars hand histories. All culture-invariant.</summary>
internal static class PokerStarsValues
{
    internal const string Currency = "EUR";
    internal const string HandHeaderPrefix = "PokerStars Hand #";
    internal const long MaxChipAmount = 1_000_000_000_000;

    private const string DateFormat = "yyyy/MM/dd HH:mm:ss";

    internal static bool TryParseChips(string text, out long value) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
        && value <= MaxChipAmount;

    internal static bool TryParseInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    internal static bool TryParseDecimal(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    /// <summary>Parses a CET/CEST/ET timestamp and returns UTC.</summary>
    internal static bool TryParseDateTime(string dateText, string tzAbbreviation, out DateTimeOffset value)
    {
        value = default;
        if (!DateTimeOffset.TryParseExact(dateText, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return false;
        }

        var offset = tzAbbreviation switch
        {
            "CEST" => TimeSpan.FromHours(2),
            "CET" => TimeSpan.FromHours(1),
            "EDT" => TimeSpan.FromHours(-4),
            "EST" or "ET" => TimeSpan.FromHours(-5),
            "UTC" or "GMT" => TimeSpan.Zero,
            _ => TimeSpan.FromHours(1),
        };

        value = new DateTimeOffset(local.DateTime, offset);
        return true;
    }

    /// <summary>Parses space-separated cards ("Ah Kd 2c").</summary>
    internal static bool TryParseCards(string text, out List<Card> cards)
    {
        cards = [];
        foreach (var token in text.Split(' '))
        {
            if (!Card.TryParse(token, out var card))
            {
                return false;
            }

            cards.Add(card);
        }

        return true;
    }

    /// <summary>Converts a Roman numeral string (I–L) to an integer. Covers typical poker levels up to ~50.</summary>
    internal static bool TryParseRomanNumeral(string text, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var result = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var current = RomanDigit(text[i]);
            if (current == 0)
            {
                return false;
            }

            if (i + 1 < text.Length)
            {
                var next = RomanDigit(text[i + 1]);
                if (next > current)
                {
                    result += next - current;
                    i++;
                    continue;
                }
            }

            result += current;
        }

        value = result;
        return result > 0;
    }

    /// <summary>Splits content into lines, accepting LF or CRLF, a leading BOM and trailing spaces.</summary>
    internal static string[] SplitLines(string content)
    {
        var lines = content.TrimStart('﻿').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = lines[i].TrimEnd();
        }

        return lines;
    }

    private static int RomanDigit(char c) => c switch
    {
        'I' => 1,
        'V' => 5,
        'X' => 10,
        'L' => 50,
        'C' => 100,
        'D' => 500,
        'M' => 1000,
        _ => 0,
    };
}
