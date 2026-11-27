using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Tournaments;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;
using PokerCoach.Infrastructure.Statistics;

namespace PokerCoach.Infrastructure.Tournaments;

internal sealed class EntryAttributionStore(PokerCoachDbContext db) : IEntryAttributionStore
{
    public async Task<IReadOnlyList<UnattributedTournament>> GetStaleAsync(int factsVersion, int batchSize, CancellationToken cancellationToken)
    {
        // Background worker: allow more than the 30s default — the correlated EXISTS subqueries
        // can be expensive on large hands tables (aligns with HandFactsStore and CoverageStore).
        var previousTimeout = db.Database.GetCommandTimeout();
        db.Database.SetCommandTimeout(120);
        try
        {
            // Tournaments that have entries (summary imported) and at least one hand whose
            // tournament_entry_id is null — meaning attribution has not run or new hands arrived.
            // All hands must have current facts (we need HeroStack and NetChips).
            var tournamentIds = await (
                    from t in db.Set<TournamentRecord>().AsNoTracking()
                    join e in db.Set<TournamentEntryRecord>().AsNoTracking() on t.Id equals e.TournamentId
                    where db.Set<HandRecord>().Any(h =>
                        h.TournamentId == t.Id && h.TournamentEntryId == null)
                    where !db.Set<HandRecord>().Any(h =>
                        h.TournamentId == t.Id
                        && !db.Set<HandHeroFactsRecord>().Any(f => f.HandId == h.Id && f.FactsVersion == factsVersion))
                    select t.Id)
                .Distinct()
                .OrderBy(id => id)
                .Take(batchSize)
                .ToListAsync(cancellationToken);

            if (tournamentIds.Count == 0)
            {
                return [];
            }

            var hands = (await (
                    from h in db.Set<HandRecord>().AsNoTracking()
                    join f in db.Set<HandHeroFactsRecord>().AsNoTracking() on h.Id equals f.HandId
                    where h.TournamentId != null && tournamentIds.Contains(h.TournamentId.Value)
                          && h.HeroStack != null
                    orderby h.StartedAt, h.Id
                    select new { TournamentId = h.TournamentId!.Value, h.Id, h.StartedAt, HeroStack = h.HeroStack!.Value, f.NetChips })
                .ToListAsync(cancellationToken))
                .ToLookup(h => h.TournamentId, h => new AttributableHand(h.Id, h.StartedAt, h.HeroStack, h.NetChips));

            var entries = (await db.Set<TournamentEntryRecord>().AsNoTracking()
                    .Where(e => tournamentIds.Contains(e.TournamentId))
                    .OrderBy(e => e.EntryNumber)
                    .Select(e => new { e.TournamentId, e.Id, e.EntryNumber, e.Rebuys, e.Addons })
                    .ToListAsync(cancellationToken))
                .ToLookup(e => e.TournamentId, e => new AvailableEntry(e.Id, e.EntryNumber, e.Rebuys, e.Addons));

            return tournamentIds
                .Select(id => new UnattributedTournament(id, hands[id].ToList(), entries[id].ToList()))
                .ToList();
        }
        finally
        {
            db.Database.SetCommandTimeout(previousTimeout);
        }
    }

    public async Task SaveAsync(IReadOnlyList<(Guid HandId, Guid? EntryId)> attributions, CancellationToken cancellationToken)
    {
        if (attributions.Count == 0)
        {
            return;
        }

        // Batch UPDATE using unnest: faster than one UPDATE per hand.
        const string sql = """
            UPDATE poker.hands AS h
            SET tournament_entry_id = v.entry_id
            FROM unnest($1::uuid[], $2::uuid[]) AS v(hand_id, entry_id)
            WHERE h.id = v.hand_id
            """;

        var handIds = attributions.Select(a => a.HandId).ToArray();
        var entryIds = attributions.Select(a => a.EntryId).ToArray();

        var connection = db.Database.GetDbConnection() as NpgsqlConnection
            ?? throw new InvalidOperationException("Expected NpgsqlConnection.");
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.Add(new NpgsqlParameter<Guid[]> { NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Uuid, TypedValue = handIds });
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Uuid, Value = entryIds });

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
