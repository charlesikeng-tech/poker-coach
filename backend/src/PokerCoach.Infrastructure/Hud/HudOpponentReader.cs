using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Hud;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Hud;

internal sealed class HudOpponentReader(PokerCoachDbContext db) : IHudOpponentReader
{
    public async Task<HudOpponentListResult> ListAsync(
        Guid userId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = db.Set<HudOpponentStatsRecord>().AsNoTracking()
            .Where(h => h.UserId == userId);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(h => h.OpponentName.Contains(search));

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(h => h.Hands)
            .ThenBy(h => h.OpponentName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r =>
        {
            var stats = ToStats(r);
            var format = r.PredominantMaxSeats is { } ms ? TableFormats.Of(ms) : (TableFormat?)null;
            return new HudOpponentListItem(
                r.OpponentName,
                r.Room,
                r.Hands,
                stats.Classify(format),
                stats.VpipRate,
                stats.PfrRate,
                stats.ThreeBetRate,
                r.SyncedAt);
        }).ToList();

        return new HudOpponentListResult(items, totalCount);
    }

    public async Task<HudOpponentDetail?> GetByNameAsync(
        Guid userId,
        string opponentName,
        CancellationToken cancellationToken)
    {
        var row = await db.Set<HudOpponentStatsRecord>().AsNoTracking()
            .FirstOrDefaultAsync(h => h.UserId == userId && h.OpponentName == opponentName, cancellationToken);

        if (row is null) return null;

        var stats = ToStats(row);
        var format = row.PredominantMaxSeats is { } ms ? TableFormats.Of(ms) : (TableFormat?)null;
        return new HudOpponentDetail(row.OpponentName, row.Room, stats, stats.Classify(format), row.SyncedAt);
    }

    private static OpponentStats ToStats(HudOpponentStatsRecord r) =>
        new(r.Hands, r.Vpip, r.Pfr,
            r.RfiOpportunity, r.Rfi,
            r.StealOpportunity, r.Steal,
            r.ThreeBetOpportunity, r.ThreeBet,
            r.FoldToThreeBetOpportunity, r.FoldToThreeBet,
            r.SawFlop,
            r.CbetFlopOpportunity, r.CbetFlop,
            r.FoldToCbetFlopOpportunity, r.FoldToCbetFlop,
            r.WentToShowdown, r.WonAtShowdown,
            r.PostflopAggressive, r.PostflopDecisions,
            r.SqueezeOpportunity, r.Squeeze,
            r.CbetTurnOpportunity, r.CbetTurn,
            r.FoldToCbetTurnOpportunity, r.FoldToCbetTurn,
            r.CheckRaiseFlopOpportunity, r.CheckRaiseFlop,
            r.DonkBetFlopOpportunity, r.DonkBetFlop,
            r.ProbeBetTurnOpportunity, r.ProbeBetTurn);
}
