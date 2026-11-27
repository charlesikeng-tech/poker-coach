using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Achievements;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Infrastructure.Coaching;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;
using PokerCoach.Infrastructure.Statistics;

namespace PokerCoach.Infrastructure.Achievements;

internal sealed class AchievementReadStore(PokerCoachDbContext db) : IAchievementReadStore
{
    public async Task<(int Tournaments, decimal Profit, decimal? Roi, decimal? ItmRate)> TournamentTotalsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var accountIds = await ConfirmedAccountIdsAsync(userId, cancellationToken);
        if (accountIds.Count == 0)
            return (0, 0m, null, null);

        // Aggregate from tournament entries.
        var rows = await (
            from e in db.Set<TournamentEntryRecord>()
            join t in db.Set<TournamentRecord>() on e.TournamentId equals t.Id
            where accountIds.Contains(t.PokerAccountId)
            select new
            {
                BuyIn = (t.BuyInExcludingFee ?? 0m) + (t.Fee ?? 0m)
                    + e.Rebuys * (t.RebuyCost ?? 0m) + e.Addons * (t.AddonCost ?? 0m),
                Prize = (e.PrizeWinnings ?? 0m) + (e.BountyWinnings ?? 0m),
                HasResult = e.FinishPosition != null,
                Itm = e.PrizeWinnings > 0m || e.BountyWinnings > 0m,
            })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
            return (0, 0m, null, null);

        var totalBuyIns = rows.Sum(r => r.BuyIn);
        var totalPrize = rows.Sum(r => r.Prize);
        var profit = totalPrize - totalBuyIns;
        var withResult = rows.Count(r => r.HasResult);
        var roi = totalBuyIns > 0 ? Math.Round(profit / totalBuyIns * 100m, 2) : (decimal?)null;
        var itmRate = withResult > 0 ? Math.Round((decimal)rows.Count(r => r.Itm) / withResult, 4) : (decimal?)null;

        return (rows.Count, profit, roi, itmRate);
    }

    public async Task<int> CountHandsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var accountIds = await ConfirmedAccountIdsAsync(userId, cancellationToken);
        if (accountIds.Count == 0)
            return 0;

        return await db.Set<HandHeroFactsRecord>()
            .CountAsync(f => accountIds.Contains(f.PokerAccountId) && f.FactsVersion == HeroHandFacts.Version, cancellationToken);
    }

    public async Task<(int Hands, decimal? BbPer100)> CashTotalsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var accountIds = await ConfirmedAccountIdsAsync(userId, cancellationToken);
        if (accountIds.Count == 0)
            return (0, null);

        var agg = await db.Set<HandHeroFactsRecord>()
            .Where(f => accountIds.Contains(f.PokerAccountId)
                        && f.GameType == GameType.CashGame
                        && f.FactsVersion == HeroHandFacts.Version)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), NetBb = g.Sum(f => f.NetBigBlinds) })
            .FirstOrDefaultAsync(cancellationToken);

        if (agg is null || agg.Count == 0)
            return (0, null);

        return (agg.Count, Math.Round(agg.NetBb / agg.Count * 100m, 2));
    }

    public async Task<(int Attempts, int Correct, int Streak)> DrillTotalsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        // Union all 4 drill tables.
        var totals = await db.Database.SqlQueryRaw<DrillTotalRow>(
            """
            SELECT
              count(*)::int AS "Attempts",
              count(*) FILTER (WHERE correct)::int AS "Correct"
            FROM (
              SELECT correct, created_at FROM training.opening_attempts WHERE user_id = {0}
              UNION ALL
              SELECT correct, created_at FROM training.cbet_attempts WHERE user_id = {0}
              UNION ALL
              SELECT correct, created_at FROM training.sizing_attempts WHERE user_id = {0}
              UNION ALL
              SELECT correct, created_at FROM training.postflop_attempts WHERE user_id = {0}
            ) combined
            """,
            userId)
            .SingleAsync(cancellationToken);

        // Streak: consecutive correct answers across all drills, most recent first.
        var streak = 0;
        if (totals.Correct > 0)
        {
            var recentCorrect = await db.Database.SqlQueryRaw<bool>(
                """
                SELECT correct AS "Value"
                FROM (
                  SELECT correct, created_at FROM training.opening_attempts WHERE user_id = {0}
                  UNION ALL
                  SELECT correct, created_at FROM training.cbet_attempts WHERE user_id = {0}
                  UNION ALL
                  SELECT correct, created_at FROM training.sizing_attempts WHERE user_id = {0}
                  UNION ALL
                  SELECT correct, created_at FROM training.postflop_attempts WHERE user_id = {0}
                ) combined
                ORDER BY created_at DESC
                LIMIT 100
                """,
                userId)
                .ToListAsync(cancellationToken);

            foreach (var correct in recentCorrect)
            {
                if (!correct) break;
                streak++;
            }
        }

        return (totals.Attempts, totals.Correct, streak);
    }

    public async Task<int> CountDebriefsAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await db.Set<CoachingReportRecord>()
            .CountAsync(r => r.UserId == userId, cancellationToken);
    }

    private async Task<List<Guid>> ConfirmedAccountIdsAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await db.Set<PokerAccountRecord>()
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.ConfirmedAt != null)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);
    }
}

internal sealed class DrillTotalRow
{
    public int Attempts { get; set; }
    public int Correct { get; set; }
}
