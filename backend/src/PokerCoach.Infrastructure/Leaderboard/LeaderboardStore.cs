using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Leaderboard;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Leaderboard;

/// <summary>
/// Aggregates drill attempts across all four training tables (opening, sizing, c-bet, postflop)
/// into per-user totals. The UNION ALL lets PostgreSQL scan each table's (user_id, created_at) index.
/// </summary>
internal sealed class LeaderboardStore(PokerCoachDbContext db) : ILeaderboardReadStore
{
    public async Task<IReadOnlyList<DrillAggregate>> DrillAggregatesAsync(
        DateTimeOffset since,
        int minAttempts,
        CancellationToken cancellationToken)
    {
        // Raw SQL because UNION ALL across four unrelated entity sets is cleaner than four LINQ
        // Concat calls that produce identical SQL but are harder to read and audit.
        var rows = await db.Database.SqlQueryRaw<DrillAggregateRow>(
            """
            SELECT user_id AS "UserId", SUM(attempts)::int AS "Attempts", SUM(correct)::int AS "Correct"
            FROM (
                SELECT user_id, COUNT(*) AS attempts, COUNT(*) FILTER (WHERE correct) AS correct
                FROM training.opening_attempts
                WHERE created_at >= {0}
                GROUP BY user_id
                UNION ALL
                SELECT user_id, COUNT(*) AS attempts, COUNT(*) FILTER (WHERE correct) AS correct
                FROM training.sizing_attempts
                WHERE created_at >= {0}
                GROUP BY user_id
                UNION ALL
                SELECT user_id, COUNT(*) AS attempts, COUNT(*) FILTER (WHERE correct) AS correct
                FROM training.cbet_attempts
                WHERE created_at >= {0}
                GROUP BY user_id
                UNION ALL
                SELECT user_id, COUNT(*) AS attempts, COUNT(*) FILTER (WHERE correct) AS correct
                FROM training.postflop_attempts
                WHERE created_at >= {0}
                GROUP BY user_id
            ) sub
            GROUP BY user_id
            HAVING SUM(attempts) >= {1}
            """,
            since,
            minAttempts).ToListAsync(cancellationToken);

        return rows.Select(r => new DrillAggregate(r.UserId, r.Attempts, r.Correct)).ToList();
    }

    /// <summary>Projection record for EF Core's <see cref="RelationalQueryableExtensions.SqlQueryRaw{TResult}"/>.</summary>
    private sealed class DrillAggregateRow
    {
        public Guid UserId { get; set; }
        public int Attempts { get; set; }
        public int Correct { get; set; }
    }
}
