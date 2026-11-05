using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tournaments;

/// <summary>A tournament whose hands need entry attribution (or re-attribution).</summary>
public sealed record UnattributedTournament(
    Guid TournamentId,
    IReadOnlyList<AttributableHand> Hands,
    IReadOnlyList<AvailableEntry> Entries);

public interface IEntryAttributionStore
{
    /// <summary>
    /// Tournaments that have entries (summary imported), hands with facts, and whose hands are not
    /// yet attributed to entries (or whose attribution is stale — e.g. new hands or summary reimport).
    /// </summary>
    Task<IReadOnlyList<UnattributedTournament>> GetStaleAsync(int factsVersion, int batchSize, CancellationToken cancellationToken);

    /// <summary>Persists the hand → entry mapping. Null entry means the hand could not be attributed.</summary>
    Task SaveAsync(IReadOnlyList<(Guid HandId, Guid? EntryId)> attributions, CancellationToken cancellationToken);
}

/// <summary>
/// Background backfill that assigns each tournament hand to its entry, using the bust-detection
/// heuristic. Runs after coverage (which depends on facts), in the same ImportWorker pipeline.
/// </summary>
public sealed class EntryAttributionBackfill(IEntryAttributionStore store)
{
    public const int BatchSize = 100;

    /// <returns>Tournaments processed; 0 when everything is up to date.</returns>
    public async Task<int> ProcessBatchAsync(int factsVersion, CancellationToken cancellationToken)
    {
        var stale = await store.GetStaleAsync(factsVersion, BatchSize, cancellationToken);
        if (stale.Count == 0)
        {
            return 0;
        }

        var allAttributions = new List<(Guid HandId, Guid? EntryId)>();
        foreach (var tournament in stale)
        {
            var attributions = EntryAttribution.Assign(tournament.Hands, tournament.Entries);
            allAttributions.AddRange(attributions);
        }

        await store.SaveAsync(allAttributions, cancellationToken);
        return stale.Count;
    }
}
