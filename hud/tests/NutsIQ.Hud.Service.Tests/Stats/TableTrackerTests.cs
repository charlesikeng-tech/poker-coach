using NutsIQ.Hud.Service.Stats;
using NutsIQ.Hud.Service.Tables;
using PokerCoach.Domain.Poker;
using PokerCoach.HandHistories;
using Xunit;

namespace NutsIQ.Hud.Service.Tests.Stats;

public sealed class TableTrackerTests
{
    private static ParsedHand MakeHand(
        string tableName = "Table1",
        string heroName = "Hero",
        IReadOnlyList<ParsedSeat>? seats = null,
        IReadOnlyList<ParsedAction>? actions = null)
    {
        seats ??=
        [
            new ParsedSeat(1, heroName, 10_000, null),
            new ParsedSeat(2, "VillainA", 8_000, null),
            new ParsedSeat(3, "VillainB", 12_000, null),
        ];

        actions ??=
        [
            new ParsedAction(1, Street.Preflop, heroName, ParsedActionType.PostSmallBlind, 50, null, false),
            new ParsedAction(2, Street.Preflop, "VillainA", ParsedActionType.PostBigBlind, 100, null, false),
            new ParsedAction(3, Street.Preflop, "VillainB", ParsedActionType.Fold, 0, null, false),
            new ParsedAction(4, Street.Preflop, heroName, ParsedActionType.Raise, 250, 300, false),
            new ParsedAction(5, Street.Preflop, "VillainA", ParsedActionType.Call, 200, null, false),
            new ParsedAction(6, Street.Flop, heroName, ParsedActionType.Bet, 400, null, false),
            new ParsedAction(7, Street.Flop, "VillainA", ParsedActionType.Fold, 0, null, false),
        ];

        return new ParsedHand
        {
            Room = PokerRoom.Winamax,
            GameType = GameType.Tournament,
            ExternalHandId = Guid.NewGuid().ToString(),
            TournamentName = "Test Tournament",
            ExternalTournamentId = "T001",
            BuyIn = new HandBuyIn(10m, 1m, "EUR"),
            TableName = tableName,
            MaxSeats = 6,
            IsRealMoney = true,
            Level = 1,
            Ante = null,
            SmallBlind = 50,
            BigBlind = 100,
            StartedAt = DateTimeOffset.UtcNow,
            ButtonSeat = 1,
            Seats = seats,
            HeroName = heroName,
            HeroCards = [new Card(Rank.Ace, Suit.Spades), new Card(Rank.King, Suit.Spades)],
            Actions = actions,
            Board = [],
            ShownCards = [],
            Collections = [new ParsedPotCollection(heroName, 600, PotKind.Single, null)],
            TotalPot = 600,
            LineNumber = 1,
        };
    }

    [Fact]
    public void ProcessHands_detects_hero_name()
    {
        var tracker = new TableTracker();
        Assert.Null(tracker.HeroName);

        tracker.ProcessHands("/fake/file.txt", [MakeHand()]);

        Assert.Equal("Hero", tracker.HeroName);
    }

    [Fact]
    public void ProcessHands_creates_active_table()
    {
        var tracker = new TableTracker();
        tracker.ProcessHands("/fake/file.txt", [MakeHand(tableName: "MyTable")]);

        Assert.Single(tracker.ActiveTables);
        Assert.Equal("MyTable", tracker.ActiveTables[0].TableName);
    }

    [Fact]
    public void ProcessHands_accumulates_opponent_stats()
    {
        var tracker = new TableTracker();
        tracker.ProcessHands("/fake/file.txt", [MakeHand()]);

        // VillainA had a decision (called preflop then folded flop).
        var stats = tracker.GetPlayerStats("VillainA");
        Assert.NotNull(stats);
        Assert.Equal(1, stats.Hands);
        Assert.Equal(100.0, stats.Vpip); // Called preflop.

        // VillainB folded preflop immediately — had a decision.
        var statsB = tracker.GetPlayerStats("VillainB");
        Assert.NotNull(statsB);
        Assert.Equal(1, statsB.Hands);
        Assert.Equal(0.0, statsB.Vpip); // Folded.
    }

    [Fact]
    public void ProcessHands_includes_hero_in_stats()
    {
        var tracker = new TableTracker();
        tracker.ProcessHands("/fake/file.txt", [MakeHand()]);

        var heroStats = tracker.GetPlayerStats("Hero");
        Assert.NotNull(heroStats);
        Assert.Equal(1, heroStats.Hands);
        Assert.Equal(100.0, heroStats.Vpip); // Raised preflop.
        Assert.Equal(100.0, heroStats.Pfr);
    }

    [Fact]
    public void TableUpdated_event_fires_with_all_player_stats()
    {
        var tracker = new TableTracker();
        ActiveTable? eventTable = null;
        IReadOnlyList<PlayerStats>? eventStats = null;
        tracker.TableUpdated += (table, stats) =>
        {
            eventTable = table;
            eventStats = stats;
        };

        tracker.ProcessHands("/fake/file.txt", [MakeHand()]);

        Assert.NotNull(eventTable);
        Assert.NotNull(eventStats);
        // All 3 players: Hero + VillainA + VillainB.
        Assert.Equal(3, eventStats.Count);
        Assert.Contains(eventStats, s => s.PlayerName == "Hero");
        Assert.Contains(eventStats, s => s.PlayerName == "VillainA");
        Assert.Contains(eventStats, s => s.PlayerName == "VillainB");
    }

    [Fact]
    public void Multi_table_tracking()
    {
        var tracker = new TableTracker();
        tracker.ProcessHands("/fake/table1.txt", [MakeHand(tableName: "Table1")]);
        tracker.ProcessHands("/fake/table2.txt", [MakeHand(tableName: "Table2")]);

        Assert.Equal(2, tracker.ActiveTables.Count);
    }

    [Fact]
    public void Snapshot_and_restore_preserves_stats()
    {
        var tracker = new TableTracker();
        tracker.ProcessHands("/fake/file.txt", [MakeHand()]);

        var snapshots = tracker.GetAllSnapshots();
        var positionalSnapshots = tracker.GetAllPositionalSnapshots();

        var newTracker = new TableTracker();
        newTracker.RestoreStats(snapshots);
        newTracker.RestorePositionalStats(positionalSnapshots);

        var original = tracker.GetPlayerStats("VillainA");
        var restored = newTracker.GetPlayerStats("VillainA");
        Assert.NotNull(original);
        Assert.NotNull(restored);
        // Record equality uses reference equality for IReadOnlyList; compare without ByPosition,
        // then verify positional data separately.
        Assert.Equal(original with { ByPosition = null }, restored with { ByPosition = null });
        Assert.Equal(original.ByPosition?.Count ?? 0, restored.ByPosition?.Count ?? 0);
        if (original.ByPosition is not null)
        {
            for (var i = 0; i < original.ByPosition.Count; i++)
                Assert.Equal(original.ByPosition[i], restored!.ByPosition![i]);
        }
    }
}
