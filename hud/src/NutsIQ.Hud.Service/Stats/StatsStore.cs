using Microsoft.EntityFrameworkCore;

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

    public void Dispose() => _db.Dispose();
}

internal sealed class StatsDbContext : DbContext
{
    private readonly string _dbPath;

    public StatsDbContext(string dbPath) => _dbPath = dbPath;

    public DbSet<PlayerStatsRow> Players => Set<PlayerStatsRow>();
    public DbSet<FileOffsetRow> FileOffsets => Set<FileOffsetRow>();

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
        });

        model.Entity<FileOffsetRow>(e =>
        {
            e.ToTable("file_offsets");
            e.HasKey(f => f.FilePath);
            e.Property(f => f.FilePath).HasColumnName("file_path").HasMaxLength(512);
            e.Property(f => f.Offset).HasColumnName("offset");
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
}

internal sealed class FileOffsetRow
{
    public required string FilePath { get; set; }
    public long Offset { get; set; }
}
