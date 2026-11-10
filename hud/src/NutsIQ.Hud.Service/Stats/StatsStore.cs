using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Persists player stat counts to a local SQLite database so the HUD retains stats across restarts.
/// </summary>
public sealed class StatsStore : IDisposable
{
    private readonly StatsDbContext _db;

    public StatsStore(string dbPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(dbPath);
        _db = new StatsDbContext(dbPath);
        _db.Database.EnsureCreated();
        MigrateSchema();
    }

    /// <summary>
    /// Compares the EF model to the actual SQLite schema and adds any missing columns.
    /// Handles upgrades from any previous version — all stat columns are int counters defaulting to 0.
    /// </summary>
    private void MigrateSchema()
    {
        var connection = _db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            connection.Open();

        foreach (var entityType in _db.Model.GetEntityTypes())
        {
            var tableName = entityType.GetTableName();
            if (tableName is null) continue;

            // Read existing columns from SQLite.
            var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $"PRAGMA table_info({tableName})";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    existingColumns.Add(reader.GetString(1));
            }

            // Table doesn't exist — EnsureCreated missed it (DB predates this entity).
            // Create it now via raw SQL generated from the model.
            if (existingColumns.Count == 0)
            {
                var script = _db.Database.GenerateCreateScript();
                // Extract only the CREATE TABLE statement for this table.
                foreach (var statement in script.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = statement.Trim();
                    if (trimmed.StartsWith($"CREATE TABLE \"{tableName}\"", StringComparison.OrdinalIgnoreCase))
                    {
                        using var create = connection.CreateCommand();
                        create.CommandText = trimmed;
                        create.ExecuteNonQuery();
                        Console.WriteLine($"  [migrate] created table '{tableName}'");
                        break;
                    }
                }

                continue;
            }

            // Rename PascalCase column to snake_case (pre-B1 → unified naming).
            if (tableName == "player_stats"
                && existingColumns.Contains("PredominantMaxSeats")
                && !existingColumns.Contains("predominant_max_seats"))
            {
                using var rename = connection.CreateCommand();
                rename.CommandText = "ALTER TABLE player_stats RENAME COLUMN PredominantMaxSeats TO predominant_max_seats";
                rename.ExecuteNonQuery();
                existingColumns.Remove("PredominantMaxSeats");
                existingColumns.Add("predominant_max_seats");
                Console.WriteLine("  [migrate] player_stats: renamed 'PredominantMaxSeats' → 'predominant_max_seats'");
            }

            // Add any column present in the EF model but missing in the database.
            foreach (var property in entityType.GetProperties())
            {
                var columnName = property.GetColumnName();
                if (columnName is null || existingColumns.Contains(columnName))
                    continue;

                var storeType = property.GetRelationalTypeMapping().StoreType;
                var defaultClause = property.ClrType == typeof(int) || property.ClrType == typeof(long)
                    ? " NOT NULL DEFAULT 0"
                    : "";

                using var alter = connection.CreateCommand();
                alter.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {storeType}{defaultClause}";
                alter.ExecuteNonQuery();
                Console.WriteLine($"  [migrate] {tableName}: added column '{columnName}'");
            }
        }
    }

    /// <summary>Loads all persisted player stats.</summary>
    public IReadOnlyDictionary<string, PlayerStatCounts> LoadAll()
    {
        return _db.Players
            .AsNoTracking()
            .ToDictionary(
                p => p.PlayerName,
                p => new PlayerStatCounts
                {
                    Hands = p.Hands,
                    Vpip = p.Vpip,
                    Pfr = p.Pfr,
                    RfiOpportunity = p.RfiOpportunity,
                    Rfi = p.Rfi,
                    StealOpportunity = p.StealOpportunity,
                    Steal = p.Steal,
                    ThreeBetOpportunity = p.ThreeBetOpportunity,
                    ThreeBet = p.ThreeBet,
                    FoldToThreeBetOpportunity = p.FoldToThreeBetOpportunity,
                    FoldToThreeBet = p.FoldToThreeBet,
                    SawFlop = p.SawFlop,
                    CbetFlopOpportunity = p.CbetFlopOpportunity,
                    CbetFlop = p.CbetFlop,
                    FoldToCbetFlopOpportunity = p.FoldToCbetFlopOpportunity,
                    FoldToCbetFlop = p.FoldToCbetFlop,
                    WentToShowdown = p.WentToShowdown,
                    WonAtShowdown = p.WonAtShowdown,
                    PostflopAggressive = p.PostflopAggressive,
                    PostflopDecisions = p.PostflopDecisions,
                    SqueezeOpportunity = p.SqueezeOpportunity,
                    Squeeze = p.Squeeze,
                    CbetTurnOpportunity = p.CbetTurnOpportunity,
                    CbetTurn = p.CbetTurn,
                    FoldToCbetTurnOpportunity = p.FoldToCbetTurnOpportunity,
                    FoldToCbetTurn = p.FoldToCbetTurn,
                    CheckRaiseFlopOpportunity = p.CheckRaiseFlopOpportunity,
                    CheckRaiseFlop = p.CheckRaiseFlop,
                    DonkBetFlopOpportunity = p.DonkBetFlopOpportunity,
                    DonkBetFlop = p.DonkBetFlop,
                    ProbeBetTurnOpportunity = p.ProbeBetTurnOpportunity,
                    ProbeBetTurn = p.ProbeBetTurn,
                    PredominantMaxSeats = p.PredominantMaxSeats,
                },
                StringComparer.Ordinal);
    }

    /// <summary>Saves all player stats (upsert). Call periodically and on shutdown.</summary>
    public void SaveAll(IReadOnlyDictionary<string, PlayerStatCounts> snapshots)
    {
        var existing = _db.Players.ToDictionary(p => p.PlayerName, StringComparer.Ordinal);

        foreach (var (name, counts) in snapshots)
        {
            if (existing.TryGetValue(name, out var row))
            {
                ApplyCounts(row, counts);
            }
            else
            {
                row = new PlayerStatsRow { PlayerName = name };
                ApplyCounts(row, counts);
                _db.Players.Add(row);
            }
        }

        _db.SaveChanges();
    }

    private static void ApplyCounts(PlayerStatsRow row, PlayerStatCounts counts)
    {
        row.Hands = counts.Hands;
        row.Vpip = counts.Vpip;
        row.Pfr = counts.Pfr;
        row.RfiOpportunity = counts.RfiOpportunity;
        row.Rfi = counts.Rfi;
        row.StealOpportunity = counts.StealOpportunity;
        row.Steal = counts.Steal;
        row.ThreeBetOpportunity = counts.ThreeBetOpportunity;
        row.ThreeBet = counts.ThreeBet;
        row.FoldToThreeBetOpportunity = counts.FoldToThreeBetOpportunity;
        row.FoldToThreeBet = counts.FoldToThreeBet;
        row.SawFlop = counts.SawFlop;
        row.CbetFlopOpportunity = counts.CbetFlopOpportunity;
        row.CbetFlop = counts.CbetFlop;
        row.FoldToCbetFlopOpportunity = counts.FoldToCbetFlopOpportunity;
        row.FoldToCbetFlop = counts.FoldToCbetFlop;
        row.WentToShowdown = counts.WentToShowdown;
        row.WonAtShowdown = counts.WonAtShowdown;
        row.PostflopAggressive = counts.PostflopAggressive;
        row.PostflopDecisions = counts.PostflopDecisions;
        row.SqueezeOpportunity = counts.SqueezeOpportunity;
        row.Squeeze = counts.Squeeze;
        row.CbetTurnOpportunity = counts.CbetTurnOpportunity;
        row.CbetTurn = counts.CbetTurn;
        row.FoldToCbetTurnOpportunity = counts.FoldToCbetTurnOpportunity;
        row.FoldToCbetTurn = counts.FoldToCbetTurn;
        row.CheckRaiseFlopOpportunity = counts.CheckRaiseFlopOpportunity;
        row.CheckRaiseFlop = counts.CheckRaiseFlop;
        row.DonkBetFlopOpportunity = counts.DonkBetFlopOpportunity;
        row.DonkBetFlop = counts.DonkBetFlop;
        row.ProbeBetTurnOpportunity = counts.ProbeBetTurnOpportunity;
        row.ProbeBetTurn = counts.ProbeBetTurn;
        row.PredominantMaxSeats = counts.PredominantMaxSeats;
    }

    // --- File offset persistence ---

    /// <summary>Loads all persisted file read offsets.</summary>
    public IReadOnlyDictionary<string, long> LoadFileOffsets()
    {
        return _db.FileOffsets
            .AsNoTracking()
            .ToDictionary(f => f.FilePath, f => f.Offset, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Saves all file read offsets (upsert).</summary>
    public void SaveFileOffsets(IReadOnlyDictionary<string, long> offsets)
    {
        var existing = _db.FileOffsets.ToDictionary(f => f.FilePath, StringComparer.OrdinalIgnoreCase);

        foreach (var (path, offset) in offsets)
        {
            if (existing.TryGetValue(path, out var row))
            {
                row.Offset = offset;
            }
            else
            {
                _db.FileOffsets.Add(new FileOffsetRow { FilePath = path, Offset = offset });
            }
        }

        _db.SaveChanges();
    }

    // --- Positional stats persistence ---

    /// <summary>Loads all per-position stats, grouped by player name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<HudPosition, PositionalStatCounts>> LoadAllPositional()
    {
        var rows = _db.PositionalStats.AsNoTracking().ToList();
        return rows
            .GroupBy(r => r.PlayerName, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyDictionary<HudPosition, PositionalStatCounts>)g.ToDictionary(
                    r => (HudPosition)r.Position,
                    r => new PositionalStatCounts
                    {
                        Hands = r.Hands,
                        Vpip = r.Vpip,
                        Pfr = r.Pfr,
                        RfiOpportunity = r.RfiOpportunity,
                        Rfi = r.Rfi,
                        StealOpportunity = r.StealOpportunity,
                        Steal = r.Steal,
                    }),
                StringComparer.Ordinal);
    }

    /// <summary>Saves all per-position stats (upsert).</summary>
    public void SaveAllPositional(IReadOnlyDictionary<string, IReadOnlyDictionary<HudPosition, PositionalStatCounts>> snapshots)
    {
        var existing = _db.PositionalStats
            .ToDictionary(r => (r.PlayerName, r.Position));

        foreach (var (playerName, positions) in snapshots)
        {
            foreach (var (pos, counts) in positions)
            {
                var key = (playerName, Position: (int)pos);
                if (existing.TryGetValue(key, out var row))
                {
                    row.Hands = counts.Hands;
                    row.Vpip = counts.Vpip;
                    row.Pfr = counts.Pfr;
                    row.RfiOpportunity = counts.RfiOpportunity;
                    row.Rfi = counts.Rfi;
                    row.StealOpportunity = counts.StealOpportunity;
                    row.Steal = counts.Steal;
                }
                else
                {
                    _db.PositionalStats.Add(new PositionalStatsRow
                    {
                        PlayerName = playerName,
                        Position = (int)pos,
                        Hands = counts.Hands,
                        Vpip = counts.Vpip,
                        Pfr = counts.Pfr,
                        RfiOpportunity = counts.RfiOpportunity,
                        Rfi = counts.Rfi,
                        StealOpportunity = counts.StealOpportunity,
                        Steal = counts.Steal,
                    });
                }
            }
        }

        _db.SaveChanges();
    }

    // --- Session persistence ---

    /// <summary>Saves a completed session.</summary>
    public void SaveSession(SessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _db.Sessions.Add(new SessionRow
        {
            Id = session.Id,
            StartedAt = session.StartedAt.ToString("O"),
            EndedAt = session.EndedAt?.ToString("O") ?? "",
            Hands = session.Hands,
            Tables = string.Join(",", session.Tables),
            Vpip = session.Vpip,
            Pfr = session.Pfr,
            Af = session.Af,
        });
        _db.SaveChanges();
    }

    /// <summary>Loads the most recent completed sessions (newest first).</summary>
    public IReadOnlyList<SessionInfo> LoadSessions(int limit = 50)
    {
        return _db.Sessions
            .AsNoTracking()
            .OrderByDescending(s => s.StartedAt)
            .Take(limit)
            .AsEnumerable()
            .Select(r => new SessionInfo(
                r.Id,
                DateTimeOffset.Parse(r.StartedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                string.IsNullOrEmpty(r.EndedAt) ? null : DateTimeOffset.Parse(r.EndedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                r.Hands,
                r.Tables.Split(',', StringSplitOptions.RemoveEmptyEntries),
                r.Vpip,
                r.Pfr,
                r.Af))
            .ToList();
    }

    public void Dispose() => _db.Dispose();
}

internal sealed class StatsDbContext : DbContext
{
    private readonly string _dbPath;

    public StatsDbContext(string dbPath) => _dbPath = dbPath;

    public DbSet<PlayerStatsRow> Players => Set<PlayerStatsRow>();
    public DbSet<FileOffsetRow> FileOffsets => Set<FileOffsetRow>();
    public DbSet<PositionalStatsRow> PositionalStats => Set<PositionalStatsRow>();
    public DbSet<SessionRow> Sessions => Set<SessionRow>();

    protected override void OnConfiguring(DbContextOptionsBuilder options) =>
        options.UseSqlite($"Data Source={_dbPath}");

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<PlayerStatsRow>(e =>
        {
            e.ToTable("player_stats");
            e.HasKey(p => p.PlayerName);
            e.Property(p => p.PlayerName).HasColumnName("player_name").HasMaxLength(50);
            e.Property(p => p.Hands).HasColumnName("hands");
            e.Property(p => p.Vpip).HasColumnName("vpip");
            e.Property(p => p.Pfr).HasColumnName("pfr");
            e.Property(p => p.RfiOpportunity).HasColumnName("rfi_opportunity");
            e.Property(p => p.Rfi).HasColumnName("rfi");
            e.Property(p => p.StealOpportunity).HasColumnName("steal_opportunity");
            e.Property(p => p.Steal).HasColumnName("steal");
            e.Property(p => p.ThreeBetOpportunity).HasColumnName("three_bet_opportunity");
            e.Property(p => p.ThreeBet).HasColumnName("three_bet");
            e.Property(p => p.FoldToThreeBetOpportunity).HasColumnName("fold_to_three_bet_opportunity");
            e.Property(p => p.FoldToThreeBet).HasColumnName("fold_to_three_bet");
            e.Property(p => p.SawFlop).HasColumnName("saw_flop");
            e.Property(p => p.CbetFlopOpportunity).HasColumnName("cbet_flop_opportunity");
            e.Property(p => p.CbetFlop).HasColumnName("cbet_flop");
            e.Property(p => p.FoldToCbetFlopOpportunity).HasColumnName("fold_to_cbet_flop_opportunity");
            e.Property(p => p.FoldToCbetFlop).HasColumnName("fold_to_cbet_flop");
            e.Property(p => p.WentToShowdown).HasColumnName("went_to_showdown");
            e.Property(p => p.WonAtShowdown).HasColumnName("won_at_showdown");
            e.Property(p => p.PostflopAggressive).HasColumnName("postflop_aggressive");
            e.Property(p => p.PostflopDecisions).HasColumnName("postflop_decisions");
            e.Property(p => p.SqueezeOpportunity).HasColumnName("squeeze_opportunity");
            e.Property(p => p.Squeeze).HasColumnName("squeeze");
            e.Property(p => p.CbetTurnOpportunity).HasColumnName("cbet_turn_opportunity");
            e.Property(p => p.CbetTurn).HasColumnName("cbet_turn");
            e.Property(p => p.FoldToCbetTurnOpportunity).HasColumnName("fold_to_cbet_turn_opportunity");
            e.Property(p => p.FoldToCbetTurn).HasColumnName("fold_to_cbet_turn");
            e.Property(p => p.CheckRaiseFlopOpportunity).HasColumnName("check_raise_flop_opportunity");
            e.Property(p => p.CheckRaiseFlop).HasColumnName("check_raise_flop");
            e.Property(p => p.DonkBetFlopOpportunity).HasColumnName("donk_bet_flop_opportunity");
            e.Property(p => p.DonkBetFlop).HasColumnName("donk_bet_flop");
            e.Property(p => p.ProbeBetTurnOpportunity).HasColumnName("probe_bet_turn_opportunity");
            e.Property(p => p.ProbeBetTurn).HasColumnName("probe_bet_turn");
            e.Property(p => p.PredominantMaxSeats).HasColumnName("predominant_max_seats");
        });

        model.Entity<FileOffsetRow>(e =>
        {
            e.ToTable("file_offsets");
            e.HasKey(f => f.FilePath);
            e.Property(f => f.FilePath).HasColumnName("file_path").HasMaxLength(512);
            e.Property(f => f.Offset).HasColumnName("offset");
        });

        model.Entity<PositionalStatsRow>(e =>
        {
            e.ToTable("player_positional_stats");
            e.HasKey(p => new { p.PlayerName, p.Position });
            e.Property(p => p.PlayerName).HasColumnName("player_name").HasMaxLength(50);
            e.Property(p => p.Position).HasColumnName("position");
            e.Property(p => p.Hands).HasColumnName("hands");
            e.Property(p => p.Vpip).HasColumnName("vpip");
            e.Property(p => p.Pfr).HasColumnName("pfr");
            e.Property(p => p.RfiOpportunity).HasColumnName("rfi_opportunity");
            e.Property(p => p.Rfi).HasColumnName("rfi");
            e.Property(p => p.StealOpportunity).HasColumnName("steal_opportunity");
            e.Property(p => p.Steal).HasColumnName("steal");
        });

        model.Entity<SessionRow>(e =>
        {
            e.ToTable("sessions");
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).HasColumnName("id").HasMaxLength(8);
            e.Property(s => s.StartedAt).HasColumnName("started_at").HasMaxLength(50);
            e.Property(s => s.EndedAt).HasColumnName("ended_at").HasMaxLength(50);
            e.Property(s => s.Hands).HasColumnName("hands");
            e.Property(s => s.Tables).HasColumnName("tables").HasMaxLength(500);
            e.Property(s => s.Vpip).HasColumnName("vpip");
            e.Property(s => s.Pfr).HasColumnName("pfr");
            e.Property(s => s.Af).HasColumnName("af");
        });
    }
}

internal sealed class PlayerStatsRow
{
    public required string PlayerName { get; set; }
    public int Hands { get; set; }
    public int Vpip { get; set; }
    public int Pfr { get; set; }
    public int RfiOpportunity { get; set; }
    public int Rfi { get; set; }
    public int StealOpportunity { get; set; }
    public int Steal { get; set; }
    public int ThreeBetOpportunity { get; set; }
    public int ThreeBet { get; set; }
    public int FoldToThreeBetOpportunity { get; set; }
    public int FoldToThreeBet { get; set; }
    public int SawFlop { get; set; }
    public int CbetFlopOpportunity { get; set; }
    public int CbetFlop { get; set; }
    public int FoldToCbetFlopOpportunity { get; set; }
    public int FoldToCbetFlop { get; set; }
    public int WentToShowdown { get; set; }
    public int WonAtShowdown { get; set; }
    public int PostflopAggressive { get; set; }
    public int PostflopDecisions { get; set; }
    public int SqueezeOpportunity { get; set; }
    public int Squeeze { get; set; }
    public int CbetTurnOpportunity { get; set; }
    public int CbetTurn { get; set; }
    public int FoldToCbetTurnOpportunity { get; set; }
    public int FoldToCbetTurn { get; set; }
    public int CheckRaiseFlopOpportunity { get; set; }
    public int CheckRaiseFlop { get; set; }
    public int DonkBetFlopOpportunity { get; set; }
    public int DonkBetFlop { get; set; }
    public int ProbeBetTurnOpportunity { get; set; }
    public int ProbeBetTurn { get; set; }
    public int PredominantMaxSeats { get; set; } = 6;
}

internal sealed class FileOffsetRow
{
    public required string FilePath { get; set; }
    public long Offset { get; set; }
}

internal sealed class PositionalStatsRow
{
    public required string PlayerName { get; set; }
    public int Position { get; set; }
    public int Hands { get; set; }
    public int Vpip { get; set; }
    public int Pfr { get; set; }
    public int RfiOpportunity { get; set; }
    public int Rfi { get; set; }
    public int StealOpportunity { get; set; }
    public int Steal { get; set; }
}

internal sealed class SessionRow
{
    public required string Id { get; set; }
    public required string StartedAt { get; set; }
    public string EndedAt { get; set; } = "";
    public int Hands { get; set; }
    public string Tables { get; set; } = "";
    public double? Vpip { get; set; }
    public double? Pfr { get; set; }
    public double? Af { get; set; }
}
