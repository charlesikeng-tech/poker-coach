namespace PokerCoach.HandHistories.Tests;

/// <summary>
/// Real files, anonymized: the account owner is "Hero", opponents are "VilainNN" / "VillainNN" variants
/// that keep the shape of the original names (spaces, dots, dashes).
/// </summary>
internal static class GoldenFiles
{
    /// <summary>10 € PKO, 6-max, hero 108th / 994. Partial coverage: levels 12–22, one table, 72 hands.</summary>
    public const string CassiopeiaHands = "20260905_CASSIOPEIA_1161415333__real_holdem_no-limit.txt";

    public const string CassiopeiaSummary = "20260905_CASSIOPEIA_1161415333__real_holdem_no-limit_summary.txt";

    /// <summary>5 € PKO, 6-max, hero 11th / 753 with bounties won. Level 1 to bust, 6 tables, 222 hands.</summary>
    public const string AcceleratorHands = "20260916_ACCELERATOR_1169257027__real_holdem_no-limit.txt";

    public const string AcceleratorSummary = "20260916_ACCELERATOR_1169257027__real_holdem_no-limit_summary.txt";

    /// <summary>
    /// 2 € + 2.50 € PKO, late registration, hero 2686th / 3808: out of the money, no bounty, so no
    /// "You won" line. Ends with a stray "\r" line as received.
    /// </summary>
    public const string QuantumSummary = "20261008_QUANTUM_1181101290__real_holdem_no-limit_summary.txt";

    /// <summary>10 € PKO, hero 185th / 550: out of the money with one bounty ("You won Bounty 1€").</summary>
    public const string ArcturusSummary = "20261002_ARCTURUS_1177277971__real_holdem_no-limit_summary.txt";

    /// <summary>
    /// 5 € PKO with a re-entry: two complete blocks in one file (1151st after 50 min, then 978th),
    /// both late registration. Registered players and prize pool grow from the first block to the second.
    /// </summary>
    /// <summary>
    /// Hands of the same ASTEROID tournament: 21 hands of the first entry (table #122, levels 1–3, bust),
    /// then 33 of the re-entry (table #165 from level 4, starting stack again).
    /// </summary>
    public const string AsteroidHands = "20261003_ASTEROID_1178140542__real_holdem_no-limit.txt";

    /// <summary>
    /// Rebuy/add-on knockout ("mtt" mode), another summary variant: space before the id, rebuy and add-on
    /// prices and counts, a single "Levels :" prefix, no speed or flight lines, prize pool with cents.
    /// </summary>
    public const string CassiopeiaRebuySummary = "20261006_CASSIOPEIA__1180179656__real_holdem_no-limit_summary.txt";

    public const string AsteroidSummary = "20261003_ASTEROID_1178140542__real_holdem_no-limit_summary.txt";

    /// <summary>SNG Double or Nothing, 6-max, turbo, hero 6th / 6 (last): 17 hands, all-in tiny stacks, side pots.</summary>
    public const string DoubleOrNothingHands = "20261017_Double or Nothing Deglingos(1204313352)_real_holdem_no-limit.txt";

    public const string DoubleOrNothingSummary = "20261017_Double or Nothing Deglingos(1204313352)_real_holdem_no-limit_summary.txt";

    /// <summary>0.01€/0.02€ NL Hold'em cash game, 5-max, 64 hands. Multiple villains enter mid-session (OOP BB posts), rake and no-rake pots, showdowns.</summary>
    public const string AalenCashHands = "20261017_Aalen 09_real_holdem_no-limit.txt";

    /// <summary>7 hands: fold preflop, raise + flop, hero wins, 5-max, showdown, all-in, side pot.</summary>
    public const string BetclicCash6Max = "cash_nlhe_025_050_6max.txt";

    /// <summary>27 hands: SKO Hyper Blast €5, bounties, side pots, BB all-in, heads-up, eliminations.</summary>
    public const string BetclicTournamentSko = "tournament_sko_hyper_blast.txt";

    /// <summary>2 hands: SKO with ante (140 chips) and without (Ante: 0), elimination + bounty.</summary>
    public const string BetclicTournamentSkoAnte = "tournament_sko_ante.txt";

    /// <summary>5 hands: Spin &amp; Rush 10€, 3-max, side pot, eliminations with prize, fold preflop, limp-shove.</summary>
    public const string BetclicSpinRush = "spin_rush_10.txt";

    /// <summary>2 hands: TRIAD SMASH KO 3-max MTT. One with "finished 295th" line, one bounty-only (no "finished" line).</summary>
    public const string BetclicTriad3Max = "tournament_triad_3max.txt";

    /// <summary>7 hands: fold preflop, 3-bet + flop/turn, hero DEALER walk, hero wins + mucks, all-in showdown, raise + all-in turn, 4-bet all-in preflop.</summary>
    public const string PmuCash6Max = "cash_nlhe_025_050_6max.txt";

    public static string Read(string fileName) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GoldenFiles", "Winamax", fileName));

    public static string ReadBetclic(string fileName) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GoldenFiles", "Betclic", fileName));

    public static string ReadPmu(string fileName) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GoldenFiles", "Pmu", fileName));

    /// <summary>6 hands: Spin 3-max, showdown, fold preflop, all-in split pot, side pot, HU shove, elimination + prize.</summary>
    public const string UnibetSpin3Max = "spin_3max.txt";

    /// <summary>3 summaries: hero 3rd, hero 2nd, hero 1st with prize.</summary>
    public const string UnibetSpin3MaxSummaries = "spin_3max_summaries.txt";

    public static string ReadUnibet(string fileName) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GoldenFiles", "Unibet", fileName));

    /// <summary>3 hands: MTT 8-max with antes, showdowns (main+side pot, split pot), hero eliminated.</summary>
    public const string PokerStarsMtt8Max = "tournament_mtt_8max.txt";

    /// <summary>4 hands: Spin 3-max, all-in HU, fold preflop, 3-player showdown, villain elimination, no-showdown pot.</summary>
    public const string PokerStarsSpin3Max = "tournament_spin_3max.txt";

    public static string ReadPokerStars(string fileName) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GoldenFiles", "PokerStars", fileName));

    /// <summary>Replaces the first occurrence only, and fails loudly if the text is not there.</summary>
    public static string ReplaceFirst(string content, string oldValue, string newValue)
    {
        var index = content.IndexOf(oldValue, StringComparison.Ordinal);
        if (index < 0)
        {
            throw new InvalidOperationException($"Golden file does not contain: {oldValue}");
        }

        return content[..index] + newValue + content[(index + oldValue.Length)..];
    }
}
