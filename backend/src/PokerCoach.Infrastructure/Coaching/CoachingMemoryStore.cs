using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PokerCoach.Application.Coaching;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Coaching;

internal sealed class CoachingMemoryStore(
    PokerCoachDbContext db,
    ILogger<CoachingMemoryStore> logger,
    TimeProvider time) : ICoachingMemoryStore
{
    /// <summary>Per-user cap on stored memories. Oldest are evicted on save.</summary>
    private const int MaxPerUser = 50;

    public async Task<IReadOnlyList<CoachingMemory>> SearchAsync(Guid userId, string query, int limit, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            // No query: return most recent memories.
            return await db.Set<CoachingMemoryRecord>()
                .Where(m => m.UserId == userId)
                .OrderByDescending(m => m.CreatedAt)
                .Take(limit)
                .Select(m => new CoachingMemory(m.Id, m.Fact, m.SourceKind, m.CreatedAt))
                .ToListAsync(cancellationToken);
        }

        // PostgreSQL full-text search: rank by relevance, then recency.
        // Uses websearch_to_tsquery which handles natural language queries gracefully.
        var results = await db.Set<CoachingMemoryRecord>()
            .FromSqlInterpolated($"""
                SELECT m.*
                FROM coaching.memories m
                WHERE m.user_id = {userId}
                ORDER BY ts_rank_cd(to_tsvector('simple', m.fact), plainto_tsquery('simple', {query})) DESC,
                         m.created_at DESC
                LIMIT {limit}
                """)
            .AsNoTracking()
            .Select(m => new CoachingMemory(m.Id, m.Fact, m.SourceKind, m.CreatedAt))
            .ToListAsync(cancellationToken);

        return results;
    }

    public async Task SaveAsync(Guid userId, IReadOnlyList<string> facts, string sourceKind, CancellationToken cancellationToken)
    {
        if (facts.Count == 0) return;

        var now = time.GetUtcNow();
        foreach (var fact in facts)
        {
            if (string.IsNullOrWhiteSpace(fact)) continue;
            db.Set<CoachingMemoryRecord>().Add(new CoachingMemoryRecord
            {
                Id = Guid.CreateVersion7(now),
                UserId = userId,
                Fact = fact.Length > 512 ? fact[..512] : fact,
                SourceKind = sourceKind,
                CreatedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        // Evict oldest when over cap.
        await EvictAsync(userId, cancellationToken);
    }

    public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Set<CoachingMemoryRecord>().CountAsync(m => m.UserId == userId, cancellationToken);

    private async Task EvictAsync(Guid userId, CancellationToken cancellationToken)
    {
        var count = await CountAsync(userId, cancellationToken);
        if (count <= MaxPerUser) return;

        var toRemove = count - MaxPerUser;
        var oldest = await db.Set<CoachingMemoryRecord>()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.CreatedAt)
            .Take(toRemove)
            .ToListAsync(cancellationToken);

        db.Set<CoachingMemoryRecord>().RemoveRange(oldest);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Evicted {Count} coaching memories for user {UserId} (cap {Max})", oldest.Count, userId, MaxPerUser);
    }
}
