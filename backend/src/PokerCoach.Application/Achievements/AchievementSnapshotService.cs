using PokerCoach.Application.Hands;

namespace PokerCoach.Application.Achievements;

public sealed record AchievementSnapshot(
    int Tournaments,
    int Hands,
    decimal Profit,
    decimal? Roi,
    decimal? ItmRate,
    int CashHands,
    decimal? CashBbPer100,
    int DrillAttempts,
    int DrillCorrect,
    int DrillStreak,
    int DebriefCount,
    int BookmarkCount);

/// <summary>Lightweight read store for achievement snapshot data.</summary>
public interface IAchievementReadStore
{
    /// <summary>All-time tournament performance figures for the user.</summary>
    Task<(int Tournaments, decimal Profit, decimal? Roi, decimal? ItmRate)> TournamentTotalsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Total analysed hands (all game types).</summary>
    Task<int> CountHandsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Cash game BB/100 and hand count.</summary>
    Task<(int Hands, decimal? BbPer100)> CashTotalsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Aggregate drill stats across all formats and modes.</summary>
    Task<(int Attempts, int Correct, int Streak)> DrillTotalsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Number of AI coaching reports for the user.</summary>
    Task<int> CountDebriefsAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed class AchievementSnapshotService(
    IAchievementReadStore store,
    IHandBookmarkStore bookmarks)
{
    public async Task<AchievementSnapshot> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Run all independent queries in parallel.
        var tournamentTask = store.TournamentTotalsAsync(userId, cancellationToken);
        var handsTask = store.CountHandsAsync(userId, cancellationToken);
        var cashTask = store.CashTotalsAsync(userId, cancellationToken);
        var drillTask = store.DrillTotalsAsync(userId, cancellationToken);
        var debriefTask = store.CountDebriefsAsync(userId, cancellationToken);
        var bookmarkTask = bookmarks.CountAsync(userId, tag: null, cancellationToken);

        await Task.WhenAll(tournamentTask, handsTask, cashTask, drillTask, debriefTask, bookmarkTask);

        var (tournaments, profit, roi, itmRate) = tournamentTask.Result;
        var (cashHands, cashBbPer100) = cashTask.Result;
        var (drillAttempts, drillCorrect, drillStreak) = drillTask.Result;

        return new AchievementSnapshot(
            Tournaments: tournaments,
            Hands: handsTask.Result,
            Profit: profit,
            Roi: roi,
            ItmRate: itmRate,
            CashHands: cashHands,
            CashBbPer100: cashBbPer100,
            DrillAttempts: drillAttempts,
            DrillCorrect: drillCorrect,
            DrillStreak: drillStreak,
            DebriefCount: debriefTask.Result,
            BookmarkCount: bookmarkTask.Result);
    }
}
