using System.Text.RegularExpressions;

namespace PokerCoach.HandHistories.PokerStars;

/// <summary>
/// Line grammar of PokerStars tournament hand-history files. Player names in action lines are split by
/// looking up seated players (names can contain spaces, dots, non-ASCII); regex only matches the rest.
/// </summary>
internal static partial class PokerStarsPatterns
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;

    // PokerStars Hand #262723817623: Tournament #4045247136, €45+€5 EUR Hold'em No Limit - Level I (50/100) - 2026/11/15 20:18:08 CET [2026/11/15 14:18:08 ET]
    [GeneratedRegex(
        @"^PokerStars Hand #(?<id>[0-9]+): Tournament #(?<tourneyId>[0-9]+), (?<buyIn>.+?) Hold'em No Limit - Level (?<level>[IVXLCDM]+) \((?<sb>[0-9]+)/(?<bb>[0-9]+)\) - (?<date>[0-9]{4}/[0-9]{2}/[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}) (?<tz>[A-Z]+) \[.+\]$",
        Options)]
    internal static partial Regex HandHeader();

    // €45+€5 EUR  or  €9.30+€0.70 EUR
    [GeneratedRegex(
        @"^[€$£](?<amount>[0-9]+(?:\.[0-9]+)?)\+[€$£](?<fee>[0-9]+(?:\.[0-9]+)?) (?<currency>[A-Z]+)$",
        Options)]
    internal static partial Regex BuyIn();

    // Table '4045247136 32' 8-max Seat #3 is the button
    [GeneratedRegex(
        @"^Table '(?<table>[^']+)' (?<maxSeats>[0-9]+)-max Seat #(?<button>[0-9]+) is the button$",
        Options)]
    internal static partial Regex TableLine();

    // Seat 1: 73snooker (10095 in chips)
    // Seat 2: chinagua86 (9930 in chips) is sitting out
    // Seat 4: supra33 (34270 in chips) out of hand (moved from another table into small blind)
    [GeneratedRegex(
        @"^Seat (?<seat>[0-9]+): (?<name>.+) \((?<stack>[0-9]+) in chips\)",
        Options)]
    internal static partial Regex SeatLine();

    // posts the ante 10 / posts small blind 50 / posts big blind 100
    [GeneratedRegex(
        @"^posts (?:the )?(?<kind>ante|small blind|big blind) (?<amount>[0-9]+)$",
        Options)]
    internal static partial Regex Post();

    // calls 350 / calls 335 and is all-in / bets 400
    [GeneratedRegex(
        @"^(?<kind>calls|bets) (?<amount>[0-9]+)(?<allIn> and is all-in)?$",
        Options)]
    internal static partial Regex CallOrBet();

    // raises 5 to 105 and is all-in / raises 295 to 400
    [GeneratedRegex(
        @"^raises (?<by>[0-9]+) to (?<to>[0-9]+)(?<allIn> and is all-in)?$",
        Options)]
    internal static partial Regex Raise();

    // shows [8d 8h] (a full house, Eights full of Sixes)
    [GeneratedRegex(
        @"^shows \[(?<cards>[^\]]+)\] \((?<description>.+)\)$",
        Options)]
    internal static partial Regex Shows();

    // collected 2085 from side pot / collected 500 from main pot / collected 60 from pot
    [GeneratedRegex(
        @"^collected (?<amount>[0-9]+) from (?:(?<main>main) pot|(?<side>side) pot|pot)$",
        Options)]
    internal static partial Regex Collected();

    // Uncalled bet (1500) returned to titilafougue27
    [GeneratedRegex(
        @"^Uncalled bet \((?<amount>[0-9]+)\) returned to (?<player>.+)$",
        Options)]
    internal static partial Regex UncalledBet();

    // *** FLOP *** [7d 8c Qc]
    // *** TURN *** [7d 8c Qc] [6h]
    // *** RIVER *** [7d 8c Qc 6h] [6s]
    // Captures only the last bracket group (the new cards).
    [GeneratedRegex(
        @"^\*\*\* (?<street>FLOP|TURN|RIVER) \*\*\* (?:\[[^\]]+\] )*\[(?<cards>[^\]]+)\]$",
        Options)]
    internal static partial Regex StreetMarker();

    // Total pot 2585 Main pot 500. Side pot 2085. | Rake 0
    // Total pot 60 | Rake 0
    [GeneratedRegex(
        @"^Total pot (?<amount>[0-9]+).* \| Rake (?<rake>[0-9]+)$",
        Options)]
    internal static partial Regex TotalPot();

    // Board [7d 8c Qc 6h 6s]
    [GeneratedRegex(@"^Board \[(?<cards>[^\]]+)\]$", Options)]
    internal static partial Regex SummaryBoard();

    // Seat 1: ... (summary section seat line)
    [GeneratedRegex(@"^Seat [0-9]+: .+$", Options)]
    internal static partial Regex SummarySeat();

    // finished the tournament in 491st place (after player name split)
    [GeneratedRegex(
        @"^finished the tournament in (?<position>[0-9]+)(?:st|nd|rd|th) place$",
        Options)]
    internal static partial Regex FinishedTournament();
}
