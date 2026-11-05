using System.Text.RegularExpressions;

namespace PokerCoach.HandHistories.Unibet;

internal static partial class UnibetPatterns
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;

    /// <summary>
    /// Unibet Hand #1458230169, Tournament #78861105, €4.65 + €0.35 - 10.00/20.00 - No Limit Hold'Em - Total prize €15 - UTC 08:44:12 2026/03/24
    /// Freeroll variant omits "Total prize €X": ... - No Limit Hold'Em - UTC 19:00:00 2026/04/05
    /// </summary>
    [GeneratedRegex(@"^Unibet Hand #(?<handId>\d+), Tournament #(?<tournamentId>\d+), €(?<buyIn>\d+(?:\.\d+)?) \+ €(?<fee>\d+(?:\.\d+)?) - (?<sb>\d+(?:\.\d+)?)/(?<bb>\d+(?:\.\d+)?) - .+?(?:\s-\sTotal prize €(?<prize>\d+(?:\.\d+)?))? - UTC (?<time>\d{2}:\d{2}:\d{2}) (?<date>\d{4}/\d{2}/\d{2})$", Options)]
    internal static partial Regex HandHeader();

    /// <summary>Table "79361983" 3-max</summary>
    [GeneratedRegex(@"^Table ""(?<tableId>[^""]+)"" (?<maxSeats>\d+)-max$", Options)]
    internal static partial Regex TableLine();

    /// <summary>Seat 1: Hero[Unibet_0000] (500)  or  Seat 1: VeryNiceDog (6168) (sitting out)</summary>
    [GeneratedRegex(@"^Seat (?<seat>\d+): (?<name>.+?) \((?<stack>\d+(?:\.\d+)?)\)(?:\s+\(sitting out\))?$", Options)]
    internal static partial Regex SeatLine();

    /// <summary>Prince_L0yal has the button</summary>
    [GeneratedRegex(@"^(?<name>.+) has the button$", Options)]
    internal static partial Regex ButtonLine();

    /// <summary>Hero posts small blind 10</summary>
    [GeneratedRegex(@"^(?<name>.+) posts (?<kind>small blind|big blind) (?<amount>\d+(?:\.\d+)?)(?:, and is all-in)?$", Options)]
    internal static partial Regex PostBlind();

    /// <summary>Adele14810 posts ante 5</summary>
    [GeneratedRegex(@"^(?<name>.+) posts ante (?<amount>\d+(?:\.\d+)?)(?:, and is all-in)?$", Options)]
    internal static partial Regex PostAnte();

    /// <summary>Dealt to Hero[Unibet_0000] [5c Qs]</summary>
    [GeneratedRegex(@"^Dealt to (?<name>.+?) \[(?<cards>[^\]]+)\]$", Options)]
    internal static partial Regex DealtTo();

    /// <summary>Dealt in Vilain1 (no cards shown)</summary>
    [GeneratedRegex(@"^Dealt in (?<name>.+)$", Options)]
    internal static partial Regex DealtIn();

    /// <summary>*** Flop *** [4d 7d 2s]</summary>
    [GeneratedRegex(@"^\*\*\* (?<street>Flop|Turn|River) \*\*\* .*\[(?<cards>[^\]]+)\]$", Options)]
    internal static partial Regex StreetLine();

    [GeneratedRegex(@"^(?<name>.+?) folds(?:\s+\(timed out\))?$", Options)]
    internal static partial Regex Fold();

    [GeneratedRegex(@"^(?<name>.+?) checks(?:\s+\(timed out\))?$", Options)]
    internal static partial Regex Check();

    [GeneratedRegex(@"^(?<name>.+?) calls (?<amount>\d+(?:\.\d+)?)(?:, and is all-in)?$", Options)]
    internal static partial Regex Call();

    [GeneratedRegex(@"^(?<name>.+?) bets (?<amount>\d+(?:\.\d+)?)(?:, and is all-in)?$", Options)]
    internal static partial Regex Bet();

    [GeneratedRegex(@"^(?<name>.+?) raises (?<increment>\d+(?:\.\d+)?) to (?<to>\d+(?:\.\d+)?)(?:, and is all-in)?$", Options)]
    internal static partial Regex Raise();

    /// <summary>Vilain1 shows [2c Jh], A Pair of Deuces</summary>
    [GeneratedRegex(@"^(?<name>.+?) shows \[(?<cards>[^\]]+)\], (?<description>.+)$", Options)]
    internal static partial Regex Shows();

    /// <summary>Prince_L0yal wins 170</summary>
    [GeneratedRegex(@"^(?<name>.+?) wins (?<amount>\d+(?:\.\d+)?)$", Options)]
    internal static partial Regex WinsSingle();

    /// <summary>Vilain6 wins 105 from main pot</summary>
    [GeneratedRegex(@"^(?<name>.+?) wins (?<amount>\d+(?:\.\d+)?) from main pot$", Options)]
    internal static partial Regex WinsMainSplit();

    /// <summary>Gregdu28 wins main pot, 321</summary>
    [GeneratedRegex(@"^(?<name>.+?) wins main pot, (?<amount>\d+(?:\.\d+)?)$", Options)]
    internal static partial Regex WinsMainPot();

    /// <summary>Gregdu28 wins side pot #1, 1036</summary>
    [GeneratedRegex(@"^(?<name>.+?) wins side pot #(?<number>\d+), (?<amount>\d+(?:\.\d+)?)$", Options)]
    internal static partial Regex WinsSidePot();

    /// <summary>Uncalled bet returned to Hero[Unibet_0000]: 455</summary>
    [GeneratedRegex(@"^Uncalled bet returned to (?<name>.+?): (?<amount>\d+(?:\.\d+)?)$", Options)]
    internal static partial Regex UncalledBet();

    /// <summary>AApAche26 finished the tournament in 2nd place</summary>
    [GeneratedRegex(@"^(?<name>.+?) finished the tournament in (?<position>\d+)(?:st|nd|rd|th) place(?:, and won €(?<prize>\d+(?:\.\d+)?))?$", Options)]
    internal static partial Regex FinishedLine();

    // --- Summary file patterns ---

    /// <summary>Unibet Tournament #79482940, No Limit Holdem</summary>
    [GeneratedRegex(@"^Unibet Tournament #(?<id>\d+), .+$", Options)]
    internal static partial Regex SummaryHeader();

    /// <summary>Buy-In: €9.30 + €0.70</summary>
    [GeneratedRegex(@"^Buy-In: €(?<buyIn>\d+(?:\.\d+)?) \+ €(?<fee>\d+(?:\.\d+)?)$", Options)]
    internal static partial Regex SummaryBuyIn();

    /// <summary>3 players</summary>
    [GeneratedRegex(@"^(?<count>\d+) players$", Options)]
    internal static partial Regex SummaryPlayers();

    /// <summary>Total Prize Pool: €20.00</summary>
    [GeneratedRegex(@"^Total Prize Pool: €(?<amount>\d+(?:\.\d+)?)$", Options)]
    internal static partial Regex SummaryPrizePool();

    /// <summary>Tournament started 2026/03/31 07:29:10 UTC</summary>
    [GeneratedRegex(@"^Tournament started (?<date>\d{4}/\d{2}/\d{2}) (?<time>\d{2}:\d{2}:\d{2}) UTC$", Options)]
    internal static partial Regex SummaryStarted();

    /// <summary>1: Capora7 finished €20.00  OR  2: Unibet_xxx finished</summary>
    [GeneratedRegex(@"^(?<position>\d+): (?<name>.+?) finished(?:\s+€(?<prize>\d+(?:\.\d+)?))?(?:\s*)$", Options)]
    internal static partial Regex SummaryEntry();

    /// <summary>-: Palino still_playing</summary>
    [GeneratedRegex(@"^-: .+ still_playing\s*$", Options)]
    internal static partial Regex SummaryStillPlaying();

    /// <summary>You finished in 2nd place.</summary>
    [GeneratedRegex(@"^You finished in (?<position>\d+)(?:st|nd|rd|th) place\.$", Options)]
    internal static partial Regex SummaryHeroFinish();
}
