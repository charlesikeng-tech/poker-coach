using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Tournaments;

internal sealed class ScoutingStore(PokerCoachDbContext db) : IScoutingStore
{
    /// <summary>
    /// Lightweight ownership check that returns the dominant table format for a tournament.
    /// Does NOT load hand details — only counts <c>max_seats</c> per hand row.
    /// </summary>
    public async Task<TableFormat?> GetTournamentFormatAsync(
        Guid userId,
        Guid tournamentId,
        CancellationToken cancellationToken)
    {
        var exists = await db.Set<TournamentRecord>()
            .AsNoTracking()
            .AnyAsync(
                t => t.Id == tournamentId
                     && db.Set<PokerAccountRecord>()
                         .Any(a => a.Id == t.PokerAccountId && a.UserId == userId && a.ConfirmedAt != null),
                cancellationToken);

        if (!exists)
        {
            return null;
        }

        // Dominant max_seats from indexed columns — no JSONB access.
        var dominantMaxSeats = await db.Set<HandRecord>()
            .AsNoTracking()
            .Where(h => h.TournamentId == tournamentId && h.MaxSeats > 0)
            .GroupBy(h => h.MaxSeats)
            .OrderByDescending(g => g.Count())
            .Select(g => (int?)g.Key)
            .FirstOrDefaultAsync(cancellationToken);

        return TableFormats.Of(dominantMaxSeats ?? 6);
    }

    /// <summary>
    /// Extracts distinct non-hero player names from the JSONB <c>details</c> column of all hands
    /// in a tournament. Uses PostgreSQL <c>jsonb_array_elements</c> for efficient set extraction.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetTournamentOpponentNamesAsync(
        Guid userId,
        Guid tournamentId,
        CancellationToken cancellationToken)
    {
        // Verify ownership: the tournament must belong to one of the user's poker accounts.
        var accountIds = await db.Set<PokerAccountRecord>()
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.ConfirmedAt != null)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        if (accountIds.Count == 0)
        {
            return [];
        }

        // Raw SQL: jsonb_array_elements extracts each seat, we filter out the hero.
        var names = await db.Database.SqlQueryRaw<string>(
            """
            SELECT DISTINCT seat->>'player' AS "Value"
            FROM poker.hands h, jsonb_array_elements(h.details->'seats') AS seat
            WHERE h.tournament_id = {0}
              AND h.poker_account_id = ANY({1})
              AND seat->>'player' != h.details->>'heroName'
            ORDER BY "Value"
            """,
            tournamentId,
            accountIds.ToArray())
            .ToListAsync(cancellationToken);

        return names;
    }
}
