using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Tournaments;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Tournaments;

internal sealed class ScoutingStore(PokerCoachDbContext db) : IScoutingStore
{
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
