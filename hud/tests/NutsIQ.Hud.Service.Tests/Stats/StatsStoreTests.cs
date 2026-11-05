using Microsoft.Data.Sqlite;
using NutsIQ.Hud.Service.Stats;
using Xunit;

namespace NutsIQ.Hud.Service.Tests.Stats;

public sealed class StatsStoreTests : IDisposable
{
    private readonly string _dbPath;

    public StatsStoreTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"hud-test-{Guid.NewGuid()}.db");
    }

    [Fact]
    public void SaveAll_and_LoadAll_roundtrip()
    {
        var counts = new PlayerStatCounts
        {
            Hands = 42,
            Vpip = 20,
            Pfr = 15,
            RfiOpportunity = 30,
            Rfi = 12,
            StealOpportunity = 10,
            Steal = 5,
            ThreeBetOpportunity = 8,
            ThreeBet = 3,
            FoldToThreeBetOpportunity = 5,
            FoldToThreeBet = 2,
            SawFlop = 18,
            CbetFlopOpportunity = 10,
            CbetFlop = 7,
            FoldToCbetFlopOpportunity = 8,
            FoldToCbetFlop = 4,
            WentToShowdown = 10,
            WonAtShowdown = 6,
            PostflopAggressive = 14,
            PostflopDecisions = 30,
        };

        var snapshots = new Dictionary<string, PlayerStatCounts>(StringComparer.Ordinal)
        {
            ["VillainX"] = counts,
        };

        // Save.
        using (var store = new StatsStore(_dbPath))
        {
            store.SaveAll(snapshots);
        }

        // Load in a new instance.
        using (var store = new StatsStore(_dbPath))
        {
            var loaded = store.LoadAll();
            Assert.Single(loaded);
            Assert.True(loaded.ContainsKey("VillainX"));
            var c = loaded["VillainX"];
            Assert.Equal(42, c.Hands);
            Assert.Equal(20, c.Vpip);
            Assert.Equal(15, c.Pfr);
            Assert.Equal(12, c.Rfi);
            Assert.Equal(5, c.Steal);
            Assert.Equal(3, c.ThreeBet);
            Assert.Equal(7, c.CbetFlop);
            Assert.Equal(6, c.WonAtShowdown);
            Assert.Equal(14, c.PostflopAggressive);
        }
    }

    [Fact]
    public void SaveAll_updates_existing_rows()
    {
        var counts = new PlayerStatCounts { Hands = 10, Vpip = 5 };
        var snapshots = new Dictionary<string, PlayerStatCounts>(StringComparer.Ordinal)
        {
            ["Player1"] = counts,
        };

        using var store = new StatsStore(_dbPath);
        store.SaveAll(snapshots);

        // Update.
        counts.Hands = 20;
        counts.Vpip = 12;
        store.SaveAll(snapshots);

        var loaded = store.LoadAll();
        Assert.Equal(20, loaded["Player1"].Hands);
        Assert.Equal(12, loaded["Player1"].Vpip);
    }

    [Fact]
    public void LoadAll_returns_empty_on_fresh_db()
    {
        using var store = new StatsStore(_dbPath);
        var loaded = store.LoadAll();
        Assert.Empty(loaded);
    }

    [Fact]
    public void MigrateSchema_adds_missing_columns_to_existing_db()
    {
        // Simulate an old DB with only a subset of columns.
        using (var conn = new SqliteConnection($"Data Source={_dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE player_stats (
                    player_name TEXT PRIMARY KEY,
                    hands INTEGER NOT NULL DEFAULT 0,
                    vpip INTEGER NOT NULL DEFAULT 0,
                    pfr INTEGER NOT NULL DEFAULT 0
                );
                CREATE TABLE file_offsets (
                    file_path TEXT PRIMARY KEY,
                    offset INTEGER NOT NULL DEFAULT 0
                );
                """;
            cmd.ExecuteNonQuery();

            // Insert a row so we can verify data survives the migration.
            using var insert = conn.CreateCommand();
            insert.CommandText = "INSERT INTO player_stats (player_name, hands, vpip, pfr) VALUES ('OldPlayer', 100, 40, 25)";
            insert.ExecuteNonQuery();
        }

        // Open with StatsStore — MigrateSchema should add the missing columns.
        using var store = new StatsStore(_dbPath);
        var loaded = store.LoadAll();

        Assert.Single(loaded);
        var stats = loaded["OldPlayer"];
        // Original values preserved.
        Assert.Equal(100, stats.Hands);
        Assert.Equal(40, stats.Vpip);
        Assert.Equal(25, stats.Pfr);
        // New columns default to 0.
        Assert.Equal(0, stats.ThreeBet);
        Assert.Equal(0, stats.CbetFlop);
        Assert.Equal(0, stats.ProbeBetTurn);

        // Verify we can write new stats using the migrated columns.
        var updated = new Dictionary<string, PlayerStatCounts>(StringComparer.Ordinal)
        {
            ["OldPlayer"] = new PlayerStatCounts { Hands = 101, Vpip = 41, Pfr = 25, ThreeBet = 5 },
        };
        store.SaveAll(updated);

        var reloaded = store.LoadAll();
        Assert.Equal(101, reloaded["OldPlayer"].Hands);
        Assert.Equal(5, reloaded["OldPlayer"].ThreeBet);
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }
}
