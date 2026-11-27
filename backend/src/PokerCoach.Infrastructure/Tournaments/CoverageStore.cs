using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Tournaments;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;
using PokerCoach.Infrastructure.Statistics;

namespace PokerCoach.Infrastructure.Tournaments;

/// <summary>Derived data (ADR-0006 pattern): recomputable at any time from hands, facts and the summary.</summary>
internal sealed class TournamentCoverageRecord
{
    public Guid TournamentId { get; set; }

    public int CoverageVersion { get; set; }

    public DateTimeOffset ComputedAt { get; set; }

    public CoverageStatus Status { get; set; }

    public int HandCount { get; set; }

    public int? FirstLevel { get; set; }

    public int? LastLevel { get; set; }

    public int MissingHands { get; set; }

    public int StackBreaks { get; set; }

    public int EntriesSeen { get; set; }

    public bool? StartMissing { get; set; }

    public bool EndSeen { get; set; }

    public TournamentCoverage ToDomain() =>
        new(Status, HandCount, FirstLevel, LastLevel, MissingHands, StackBreaks, EntriesSeen, StartMissing, EndSeen);
}

internal sealed class TournamentCoverageConfiguration : IEntityTypeConfiguration<TournamentCoverageRecord>
{
    public void Configure(EntityTypeBuilder<TournamentCoverageRecord> builder)
    {
        builder.ToTable("tournament_coverage", PokerSchema.Name);
        builder.HasKey(c => c.TournamentId);
        builder.Property(c => c.TournamentId).ValueGeneratedNever();
        builder.Property(c => c.Status).HasConversion<int>();
        builder.HasOne<TournamentRecord>().WithOne().HasForeignKey<TournamentCoverageRecord>(c => c.TournamentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CoverageStore(PokerCoachDbContext db, TimeProvider time) : ICoverageStore
{
    public async Task<IReadOnlyList<StaleTournament>> GetStaleAsync(int coverageVersion, int factsVersion, int batchSize, CancellationToken cancellationToken)
    {
        // Raw SQL: the LINQ version produced 3 identical correlated COUNT subqueries (EF null-safe comparison)
        // plus a double NOT EXISTS for the facts-readiness check, causing 30s+ execution times.
        // A single CTE computes hand count and facts readiness in one pass.
        // Scoped: the command and reader must be fully disposed before the EF queries below,
        // otherwise Npgsql raises "A command is already in progress" on the shared connection.
        var stale = new List<(Guid Id, PokerRoom Room)>();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken);
        await using (var command = new NpgsqlCommand
        {
            Connection = connection,
            CommandTimeout = 120, // Background worker: allow more than the 30s default (see ADR-0006).
            CommandText = """
            WITH tournament_readiness AS (
                SELECT h.tournament_id,
                       count(*)         AS hand_count,
                       count(f.hand_id) AS facts_count
                FROM poker.hands h
                LEFT JOIN poker.hand_hero_facts f
                       ON f.hand_id = h.id AND f.facts_version = @factsVersion
                WHERE h.tournament_id IS NOT NULL
                GROUP BY h.tournament_id
            )
            SELECT t.id, p.room
            FROM poker.tournaments t
            JOIN poker.poker_accounts p ON t.poker_account_id = p.id
            LEFT JOIN poker.tournament_coverage c ON t.id = c.tournament_id
            JOIN tournament_readiness r ON r.tournament_id = t.id
            WHERE r.hand_count = r.facts_count
              AND (c.tournament_id IS NULL
                   OR c.coverage_version < @coverageVersion
                   OR c.hand_count IS DISTINCT FROM r.hand_count
                   OR (t.summary_imported_at IS NOT NULL AND c.computed_at < t.summary_imported_at))
            ORDER BY t.id
            LIMIT @batchSize
            """
        })
        {
            command.Parameters.AddWithValue("factsVersion", factsVersion);
            command.Parameters.AddWithValue("coverageVersion", coverageVersion);
            command.Parameters.AddWithValue("batchSize", batchSize);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                stale.Add((reader.GetGuid(0), (PokerRoom)reader.GetInt32(1)));
            }
        }

        if (stale.Count == 0)
        {
            return [];
        }

        var hands = db.Set<HandRecord>();
        var facts = db.Set<HandHeroFactsRecord>();
        var ids = stale.Select(t => t.Id).ToList();
        var points = (await (
                from h in hands.AsNoTracking()
                join f in facts on h.Id equals f.HandId
                where h.TournamentId != null && ids.Contains(h.TournamentId.Value)
                select new { TournamentId = h.TournamentId!.Value, h.StartedAt, h.Level, h.ExternalHandId, h.HeroStack, f.NetChips })
            .ToListAsync(cancellationToken))
            .ToLookup(h => h.TournamentId, h => new StoredHandPoint(h.StartedAt, h.Level, h.ExternalHandId, h.HeroStack, h.NetChips));

        var entries = (await db.Set<TournamentEntryRecord>().AsNoTracking()
                .Where(e => ids.Contains(e.TournamentId))
                .OrderBy(e => e.EntryNumber)
                .Select(e => new { e.TournamentId, e.LateRegistration, e.FinishPosition, e.Rebuys, e.Addons })
                .ToListAsync(cancellationToken))
            .ToLookup(e => e.TournamentId);

        return stale
            .Select(t =>
            {
                var tournamentEntries = entries[t.Id].ToList();
                var summary = tournamentEntries.Count == 0
                    ? new SummaryFacts(null, null, null)
                    : new SummaryFacts(
                        tournamentEntries.Count,
                        tournamentEntries[0].LateRegistration,
                        tournamentEntries[^1].FinishPosition,
                        tournamentEntries.Sum(e => e.Rebuys + e.Addons));
                return new StaleTournament(t.Id, t.Room, summary, points[t.Id].ToList());
            })
            .ToList();
    }

    public async Task SaveAsync(IReadOnlyList<(Guid TournamentId, TournamentCoverage Coverage)> coverage, int version, CancellationToken cancellationToken)
    {
        var ids = coverage.Select(c => c.TournamentId).ToList();
        var existing = await db.Set<TournamentCoverageRecord>()
            .Where(c => ids.Contains(c.TournamentId))
            .ToDictionaryAsync(c => c.TournamentId, cancellationToken);
        var now = time.GetUtcNow();

        foreach (var (tournamentId, value) in coverage)
        {
            if (!existing.TryGetValue(tournamentId, out var record))
            {
                record = new TournamentCoverageRecord { TournamentId = tournamentId };
                db.Add(record);
            }

            record.CoverageVersion = version;
            record.ComputedAt = now;
            record.Status = value.Status;
            record.HandCount = value.HandCount;
            record.FirstLevel = value.FirstLevel;
            record.LastLevel = value.LastLevel;
            record.MissingHands = value.MissingHands;
            record.StackBreaks = value.StackBreaks;
            record.EntriesSeen = value.EntriesSeen;
            record.StartMissing = value.StartMissing;
            record.EndSeen = value.EndSeen;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23503" })
        {
            // Tournament deleted between GetStaleAsync and SaveAsync; skip the batch.
            // The worker retries and GetStaleAsync no longer returns the deleted tournament.
            db.ChangeTracker.Clear();
            return;
        }

        db.ChangeTracker.Clear();
    }
}
