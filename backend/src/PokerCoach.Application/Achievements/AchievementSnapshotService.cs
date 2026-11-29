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
    /// <summary>Confirmed poker account IDs for the user.</summary>
    Task<List<Guid>> ConfirmedAccountIdsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>All-time tournament performance figures for the user.</summary>
    Task<(int Tournaments, decimal Profit, decimal? Roi, decimal? ItmRate)> TournamentTotalsAsync(List<Guid> accountIds, CancellationToken cancellationToken);

    /// <summary>Total analysed hands (all game types).</summary>
    Task<int> CountHandsAsync(List<Guid> accountIds, CancellationToken cancellationToken);

    /// <summary>Cash game BB/100 and hand count.</summary>
    Task<(int Hands, decimal? BbPer100)> CashTotalsAsync(List<Guid> accountIds, CancellationToken cancellationToken);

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
        // All store methods share the same DbContext — queries must be sequential.
        // Account IDs are fetched once and reused by the three methods that need them.
        var accountIds = await store.ConfirmedAccountIdsAsync(userId, cancellationToken);
        var (tournaments, profit, roi, itmRate) = await store.TournamentTotalsAsync(accountIds, cancellationToken);
        var hands = await store.CountHandsAsync(accountIds, cancellationToken);
        var (cashHands, cashBbPer100) = await store.CashTotalsAsync(accountIds, cancellationToken);
        var (drillAttempts, drillCorrect, drillStreak) = await store.DrillTotalsAsync(userId, cancellationToken);
        var debriefCount = await store.CountDebriefsAsync(userId, cancellationToken);
        var bookmarkCount = await bookmarks.CountAsync(userId, tag: null, cancellationToken);

        return new AchievementSnapshot(
            Tournaments: tournaments,
            Hands: hands,
            Profit: profit,
            Roi: roi,
            ItmRate: itmRate,
            CashHands: cashHands,
            CashBbPer100: cashBbPer100,
            DrillAttempts: drillAttempts,
            DrillCorrect: drillCorrect,
            DrillStreak: drillStreak,
            DebriefCount: debriefCount,
            BookmarkCount: bookmarkCount);
    }
}
