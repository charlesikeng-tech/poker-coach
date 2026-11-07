using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Statistics;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Infrastructure.Import;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Statistics;

internal sealed class HandFactsStore(PokerCoachDbContext db) : IHandFactsStore
{
    public async Task<IReadOnlyList<PendingHand>> GetPendingAsync(int version, int batchSize, CancellationToken cancellationToken)
    {
        // Fast path: compare counts with index-only scans (instant).
        // When all hands have up-to-date facts the counts match and we skip the expensive anti-join entirely.
        var handsCount = await db.Set<HandRecord>().CountAsync(cancellationToken);
        var upToDateCount = await db.Set<HandHeroFactsRecord>().CountAsync(f => f.FactsVersion >= version, cancellationToken);
        if (handsCount <= upToDateCount)
        {
            return [];
        }

        // There is work: outdated facts (version bump) or newly imported hands without facts.
        // Run with a longer timeout — this is a background worker, not a user-facing request.
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 120;
        command.CommandText = """
            SELECT h.id, h.button_seat, h.big_blind, h.details, h.hero_cards
            FROM poker.hands h
            LEFT JOIN poker.hand_hero_facts f ON f.hand_id = h.id
            WHERE f.hand_id IS NULL OR f.facts_version < @version
            ORDER BY h.id
            LIMIT @batch
            """;

        var versionParam = command.CreateParameter();
        versionParam.ParameterName = "version";
        versionParam.Value = version;
        command.Parameters.Add(versionParam);

        var batchParam = command.CreateParameter();
        batchParam.ParameterName = "batch";
        batchParam.Value = batchSize;
        command.Parameters.Add(batchParam);

        var rows = new List<PendingHand>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new PendingHand(
                reader.GetGuid(0),
                ToAnalysis(reader.GetInt32(1), reader.GetInt64(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4))));
        }

        return rows;
    }

    public async Task<IReadOnlyList<Guid>> SaveAsync(IReadOnlyList<(Guid HandId, HeroHandFacts Facts)> facts, int version, CancellationToken cancellationToken)
    {
        var ids = facts.Select(f => f.HandId).ToList();
        var existing = await db.Set<HandHeroFactsRecord>()
            .Where(f => ids.Contains(f.HandId))
            .ToDictionaryAsync(f => f.HandId, cancellationToken);

        var newIds = ids.Where(id => !existing.ContainsKey(id)).ToList();
        var handMeta = newIds.Count > 0
            ? await db.Set<HandRecord>().AsNoTracking()
                .Where(h => newIds.Contains(h.Id))
                .Select(h => new { h.Id, h.PokerAccountId, h.GameType, h.StartedAt, h.MaxSeats, h.HeroCards, h.TournamentId, h.BigBlind, h.Level })
                .ToDictionaryAsync(h => h.Id, cancellationToken)
            : [];

        foreach (var (handId, handFacts) in facts)
        {
            if (!existing.TryGetValue(handId, out var record))
            {
                var meta = handMeta[handId];
                record = new HandHeroFactsRecord
                {
                    HandId = handId,
                    PokerAccountId = meta.PokerAccountId,
                    GameType = meta.GameType,
                    StartedAt = meta.StartedAt,
                    MaxSeats = meta.MaxSeats,
                    HeroCards = meta.HeroCards,
                    TournamentId = meta.TournamentId,
                    BigBlind = meta.BigBlind,
                    Level = meta.Level,
                };
                db.Add(record);
            }

            record.Apply(handFacts, version);
        }

        // One SaveChanges: one transaction. A concurrent worker on the same batch fails on the primary
        // key and its batch is simply picked up again.
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();

        var accountIds = existing.Values.Select(r => r.PokerAccountId)
            .Concat(handMeta.Values.Select(m => m.PokerAccountId))
            .Distinct()
            .ToList();
        var userIds = await db.Set<PokerAccountRecord>().AsNoTracking()
            .Where(a => accountIds.Contains(a.Id))
            .Select(a => a.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        // Cache invalidation is deferred to ImportWorker: it fires once when all facts are up to date,
        // instead of after every batch (which would cause repeated cache-cold queries during a recompute).

        return userIds;
    }

    /// <summary>Stored hand document to the analysis input. Imported hands always have a hero.</summary>
    internal static HandForAnalysis ToAnalysis(int buttonSeat, long bigBlind, string details, string? heroCards = null)
    {
        var document = HandDetailsDocument.FromJson(details)
            ?? throw new InvalidOperationException("Stored hand details are empty.");
        var hero = document.HeroName
            ?? throw new InvalidOperationException("Stored hand has no hero; the import never stores such hands.");

        return new HandForAnalysis(
            buttonSeat,
            bigBlind,
            hero,
            document.Seats.Select(s => new SeatState(s.Number, s.Player, s.Stack)).ToList(),
            document.Actions
                .Select(a => new HandAction(a.Street, a.Player, HandForAnalysisMapper.Map(a.Type), a.Amount, a.IsAllIn))
                .ToList(),
            document.Collections
                .GroupBy(c => c.Player, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Sum(c => c.Amount), StringComparer.Ordinal),
            HandForAnalysisMapper.KnownCards(
                hero,
                ParseCards(heroCards is null ? [] : Enumerable.Range(0, heroCards.Length / 2).Select(i => heroCards.Substring(i * 2, 2))),
                document.ShownCards.Select(s => (s.Player, ParseCards(s.Cards)))));
    }

    /// <summary>Stored card texts ("Ah"); an unreadable one makes the whole hand unknown (empty).</summary>
    private static IReadOnlyList<Card> ParseCards(IEnumerable<string> texts)
    {
        var cards = new List<Card>();
        foreach (var text in texts)
        {
            if (!Card.TryParse(text, out var card))
            {
                return [];
            }

            cards.Add(card);
        }

        return cards;
    }
}
