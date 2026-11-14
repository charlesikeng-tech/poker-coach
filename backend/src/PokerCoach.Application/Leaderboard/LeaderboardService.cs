namespace PokerCoach.Application.Leaderboard;

/// <summary>One row in the leaderboard: anonymised drill metrics for a player.</summary>
public sealed record LeaderboardEntry(
    int Rank,
    string Alias,
    bool IsYou,
    int DrillAttempts,
    int DrillCorrect);

/// <summary>The leaderboard response: top entries plus the current player's context.</summary>
public sealed record LeaderboardResult(
    IReadOnlyList<LeaderboardEntry> Entries,
    LeaderboardEntry? You,
    int TotalPlayers);

/// <summary>Raw per-user drill aggregate from the store.</summary>
public sealed record DrillAggregate(Guid UserId, int Attempts, int Correct);

/// <summary>Reads cross-user drill aggregates for the leaderboard.</summary>
public interface ILeaderboardReadStore
{
    /// <summary>Drill attempts and correct answers per user in the given period, filtered to users with at least <paramref name="minAttempts"/>.</summary>
    Task<IReadOnlyList<DrillAggregate>> DrillAggregatesAsync(DateTimeOffset since, int minAttempts, CancellationToken cancellationToken);
}

/// <summary>
/// Builds the anonymous leaderboard from training data. Ranked by a composite score: accuracy (70%)
/// and normalised volume (30%). No financial data, no real names.
/// </summary>
public sealed class LeaderboardService(ILeaderboardReadStore store, TimeProvider time)
{
    /// <summary>Minimum drill attempts to appear on the leaderboard.</summary>
    public const int MinAttempts = 50;

    /// <summary>Maximum entries returned.</summary>
    public const int TopEntries = 50;

    /// <summary>Default period in days.</summary>
    public const int DefaultPeriodDays = 30;

    public async Task<LeaderboardResult> GetAsync(Guid userId, int periodDays, CancellationToken cancellationToken)
    {
        var since = time.GetUtcNow().AddDays(-periodDays);
        var aggregates = await store.DrillAggregatesAsync(since, MinAttempts, cancellationToken);

        if (aggregates.Count == 0)
        {
            return new LeaderboardResult([], null, 0);
        }

        var maxVolume = aggregates.Max(a => a.Attempts);

        var scored = aggregates
            .Select(a =>
            {
                var accuracy = (double)a.Correct / a.Attempts;
                var volumeNorm = (double)a.Attempts / maxVolume;
                var score = accuracy * 0.7 + volumeNorm * 0.3;
                return (a.UserId, a.Attempts, a.Correct, Score: score);
            })
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Attempts)
            .ToList();

        var entries = new List<LeaderboardEntry>();
        LeaderboardEntry? you = null;

        for (var i = 0; i < scored.Count; i++)
        {
            var s = scored[i];
            var rank = i + 1;
            var alias = AnonymousAlias(s.UserId);
            var isYou = s.UserId == userId;
            var entry = new LeaderboardEntry(rank, alias, isYou, s.Attempts, s.Correct);

            if (rank <= TopEntries)
            {
                entries.Add(entry);
            }

            if (isYou)
            {
                you = entry;
            }
        }

        return new LeaderboardResult(entries, you, scored.Count);
    }

    /// <summary>Stable anonymous alias from a user ID. Deterministic hash → "Player #XXXX".</summary>
    internal static string AnonymousAlias(Guid userId)
    {
        // Use the first 4 bytes of the GUID as a stable hash (not Guid.GetHashCode which varies
        // across runtimes and can collide easily on synthetic patterns).
        var bytes = userId.ToByteArray();
        var number = Math.Abs(BitConverter.ToInt32(bytes, 0)) % 10_000;
        return $"Player #{number:D4}";
    }
}
