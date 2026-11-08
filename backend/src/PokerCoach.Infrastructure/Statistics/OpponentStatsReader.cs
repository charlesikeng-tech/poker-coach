using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Hands;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Statistics;

internal sealed class OpponentStatsReader(PokerCoachDbContext db) : IOpponentStatsReader
{
    public async Task<IReadOnlyDictionary<string, OpponentStats>> GetAsync(
        Guid pokerAccountId,
        IReadOnlyCollection<string> opponentNames,
        CancellationToken cancellationToken)
    {
        if (opponentNames.Count == 0)
            return new Dictionary<string, OpponentStats>();

        var rows = await db.Set<OpponentStatsRecord>()
            .AsNoTracking()
            .Where(o => o.PokerAccountId == pokerAccountId && opponentNames.Contains(o.OpponentName))
            .ToListAsync(cancellationToken);

        return ToStats(rows);
    }

    public async Task<IReadOnlyDictionary<string, OpponentStats>> GetByUserAsync(
        Guid userId,
        IReadOnlyCollection<string> opponentNames,
        CancellationToken cancellationToken)
    {
        if (opponentNames.Count == 0)
            return new Dictionary<string, OpponentStats>();

        var rows = await (
                from o in db.Set<OpponentStatsRecord>().AsNoTracking()
                join a in db.Set<PokerAccountRecord>() on o.PokerAccountId equals a.Id
                where a.UserId == userId && opponentNames.Contains(o.OpponentName)
                select o)
            .ToListAsync(cancellationToken);

        return ToStats(rows);
    }

    public async Task<IReadOnlyDictionary<string, Guid>> GetIdsAsync(
        Guid pokerAccountId,
        IReadOnlyCollection<string> opponentNames,
        CancellationToken cancellationToken)
    {
        if (opponentNames.Count == 0)
            return new Dictionary<string, Guid>();

        return await db.Set<OpponentStatsRecord>()
            .AsNoTracking()
            .Where(o => o.PokerAccountId == pokerAccountId && opponentNames.Contains(o.OpponentName))
            .ToDictionaryAsync(o => o.OpponentName, o => o.Id, cancellationToken);
    }

    /// <summary>
    /// Converts rows to a dictionary keyed by opponent name. When the same opponent appears on
    /// multiple poker accounts (possible in <see cref="GetByUserAsync"/>), counters are summed
    /// so the caller gets a single consolidated view per opponent.
    /// </summary>
    private static Dictionary<string, OpponentStats> ToStats(List<OpponentStatsRecord> rows)
    {
        var result = new Dictionary<string, OpponentStats>(rows.Count, StringComparer.Ordinal);

        foreach (var r in rows)
        {
            var stats = new OpponentStats(
                r.Hands, r.Vpip, r.Pfr,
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

            if (result.TryGetValue(r.OpponentName, out var existing))
            {
                result[r.OpponentName] = new OpponentStats(
                    existing.Hands + stats.Hands,
                    existing.Vpip + stats.Vpip,
                    existing.Pfr + stats.Pfr,
                    existing.RfiOpportunity + stats.RfiOpportunity,
                    existing.Rfi + stats.Rfi,
                    existing.StealOpportunity + stats.StealOpportunity,
                    existing.Steal + stats.Steal,
                    existing.ThreeBetOpportunity + stats.ThreeBetOpportunity,
                    existing.ThreeBet + stats.ThreeBet,
                    existing.FoldToThreeBetOpportunity + stats.FoldToThreeBetOpportunity,
                    existing.FoldToThreeBet + stats.FoldToThreeBet,
                    existing.SawFlop + stats.SawFlop,
                    existing.CbetFlopOpportunity + stats.CbetFlopOpportunity,
                    existing.CbetFlop + stats.CbetFlop,
                    existing.FoldToCbetFlopOpportunity + stats.FoldToCbetFlopOpportunity,
                    existing.FoldToCbetFlop + stats.FoldToCbetFlop,
                    existing.WentToShowdown + stats.WentToShowdown,
                    existing.WonAtShowdown + stats.WonAtShowdown,
                    existing.PostflopAggressive + stats.PostflopAggressive,
                    existing.PostflopDecisions + stats.PostflopDecisions,
                    existing.SqueezeOpportunity + stats.SqueezeOpportunity,
                    existing.Squeeze + stats.Squeeze,
                    existing.CbetTurnOpportunity + stats.CbetTurnOpportunity,
                    existing.CbetTurn + stats.CbetTurn,
                    existing.FoldToCbetTurnOpportunity + stats.FoldToCbetTurnOpportunity,
                    existing.FoldToCbetTurn + stats.FoldToCbetTurn,
                    existing.CheckRaiseFlopOpportunity + stats.CheckRaiseFlopOpportunity,
                    existing.CheckRaiseFlop + stats.CheckRaiseFlop,
                    existing.DonkBetFlopOpportunity + stats.DonkBetFlopOpportunity,
                    existing.DonkBetFlop + stats.DonkBetFlop,
                    existing.ProbeBetTurnOpportunity + stats.ProbeBetTurnOpportunity,
                    existing.ProbeBetTurn + stats.ProbeBetTurn);
            }
            else
            {
                result[r.OpponentName] = stats;
            }
        }

        return result;
    }
}
