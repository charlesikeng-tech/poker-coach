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
    public void SaveAll_and_LoadAll_roundtrip_all_32_fields()
    {
        var counts = new PlayerStatCounts
        {
            Hands = 200,
            Vpip = 60,
            Pfr = 40,
            RfiOpportunity = 150,
            Rfi = 45,
            StealOpportunity = 50,
            Steal = 20,
            ThreeBetOpportunity = 30,
            ThreeBet = 8,
            FoldToThreeBetOpportunity = 20,
            FoldToThreeBet = 12,
            SawFlop = 80,
            CbetFlopOpportunity = 40,
            CbetFlop = 28,
            FoldToCbetFlopOpportunity = 30,
            FoldToCbetFlop = 15,
            WentToShowdown = 35,
            WonAtShowdown = 18,
            PostflopAggressive = 50,
            PostflopDecisions = 120,
            SqueezeOpportunity = 12,
            Squeeze = 4,
            CbetTurnOpportunity = 20,
            CbetTurn = 14,
            FoldToCbetTurnOpportunity = 15,
            FoldToCbetTurn = 9,
            CheckRaiseFlopOpportunity = 10,
            CheckRaiseFlop = 3,
            DonkBetFlopOpportunity = 8,
            DonkBetFlop = 2,
            ProbeBetTurnOpportunity = 6,
            ProbeBetTurn = 3,
            PredominantMaxSeats = 9,
        };

        var snapshots = new Dictionary<string, PlayerStatCounts>(StringComparer.Ordinal)
        {
            ["FullProfile"] = counts,
        };

        using (var store = new StatsStore(_dbPath))
        {
            store.SaveAll(snapshots);
        }

        using (var store = new StatsStore(_dbPath))
        {
            var loaded = store.LoadAll();
            Assert.Single(loaded);
            var c = loaded["FullProfile"];

            // Core stats.
            Assert.Equal(200, c.Hands);
            Assert.Equal(60, c.Vpip);
            Assert.Equal(40, c.Pfr);
            Assert.Equal(150, c.RfiOpportunity);
            Assert.Equal(45, c.Rfi);
            Assert.Equal(50, c.StealOpportunity);
            Assert.Equal(20, c.Steal);
            Assert.Equal(30, c.ThreeBetOpportunity);
            Assert.Equal(8, c.ThreeBet);
            Assert.Equal(20, c.FoldToThreeBetOpportunity);
            Assert.Equal(12, c.FoldToThreeBet);
            Assert.Equal(80, c.SawFlop);
            Assert.Equal(40, c.CbetFlopOpportunity);
            Assert.Equal(28, c.CbetFlop);
            Assert.Equal(30, c.FoldToCbetFlopOpportunity);
            Assert.Equal(15, c.FoldToCbetFlop);
            Assert.Equal(35, c.WentToShowdown);
            Assert.Equal(18, c.WonAtShowdown);
            Assert.Equal(50, c.PostflopAggressive);
            Assert.Equal(120, c.PostflopDecisions);

            // Extended stats.
            Assert.Equal(12, c.SqueezeOpportunity);
            Assert.Equal(4, c.Squeeze);
            Assert.Equal(20, c.CbetTurnOpportunity);
            Assert.Equal(14, c.CbetTurn);
            Assert.Equal(15, c.FoldToCbetTurnOpportunity);
            Assert.Equal(9, c.FoldToCbetTurn);
            Assert.Equal(10, c.CheckRaiseFlopOpportunity);
            Assert.Equal(3, c.CheckRaiseFlop);
            Assert.Equal(8, c.DonkBetFlopOpportunity);
            Assert.Equal(2, c.DonkBetFlop);
            Assert.Equal(6, c.ProbeBetTurnOpportunity);
            Assert.Equal(3, c.ProbeBetTurn);

            // Format.
            Assert.Equal(9, c.PredominantMaxSeats);
        }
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

    [Fact]
    public void MigrateSchema_renames_PascalCase_column_to_snake_case()
    {
        // Simulate a pre-B1 DB where the column was named PascalCase by EF convention.
        using (var conn = new SqliteConnection($"Data Source={_dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE player_stats (
                    player_name TEXT PRIMARY KEY,
                    hands INTEGER NOT NULL DEFAULT 0,
                    vpip INTEGER NOT NULL DEFAULT 0,
                    pfr INTEGER NOT NULL DEFAULT 0,
                    PredominantMaxSeats INTEGER NOT NULL DEFAULT 6
                );
                CREATE TABLE file_offsets (
                    file_path TEXT PRIMARY KEY,
                    offset INTEGER NOT NULL DEFAULT 0
                );
                """;
            cmd.ExecuteNonQuery();

            using var insert = conn.CreateCommand();
            insert.CommandText = "INSERT INTO player_stats (player_name, hands, vpip, pfr, PredominantMaxSeats) VALUES ('OldVillain', 50, 20, 10, 9)";
            insert.ExecuteNonQuery();
        }

        // MigrateSchema should rename PredominantMaxSeats → predominant_max_seats.
        using var store = new StatsStore(_dbPath);
        var loaded = store.LoadAll();

        Assert.Single(loaded);
        var stats = loaded["OldVillain"];
        Assert.Equal(50, stats.Hands);
        Assert.Equal(9, stats.PredominantMaxSeats);
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }
}
