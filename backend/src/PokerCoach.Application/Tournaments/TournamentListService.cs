using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tournaments;

/// <summary>Raw facts of one tournament, as stored. Buy-in parts are null when their source was not imported.</summary>
/// <param name="Entries">Empty when no summary was imported.</param>
public sealed record TournamentFacts(
    Guid Id,
    string Name,
    DateTimeOffset? StartedAt,
    string? Currency,
    decimal? PrizePoolBuyIn,
    decimal? BountyBuyIn,
    decimal? BuyInExcludingFee,
    decimal? Fee,
    int? RegisteredPlayers,
    int HandCount,
    IReadOnlyList<EntryOutcome> Entries,
    PokerRoom Room,
    string? Type = null,
    string? Speed = null,
    TournamentCoverage? Coverage = null,
    decimal? RebuyCost = null,
    decimal? AddonCost = null,
    /// <summary>Raw provider format: "sng", "tt" (MTT), "mtt" (rebuy MTT). Null when no summary imported.</summary>
    string? Mode = null,
    /// <summary>Normalized sub-format, derived from Mode at import time. Null when no summary imported.</summary>
    TournamentSubFormat? SubFormat = null,
    /// <summary>Total prize pool of the tournament (set by the room, often a multiplier × buy-in × players in Spins).</summary>
    decimal? PrizePool = null);

public interface ITournamentReadStore
{
    /// <summary>
    /// Tournaments of the user's confirmed poker accounts only (ADR-0005: an unconfirmed pseudonym does
    /// not count), started within the optional bounds, most recent first.
    /// </summary>
    Task<IReadOnlyList<TournamentFacts>> ListAsync(Guid userId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken, PokerRoom? room = null, TournamentSubFormat? subFormat = null);

    /// <summary>Distinct rooms that have tournaments in the period (room filter not applied, returns all rooms with data).</summary>
    Task<IReadOnlyList<PokerRoom>> ListRoomsAsync(Guid userId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken);
}

/// <summary>Result of a tournament deletion attempt.</summary>
public enum TournamentDeleteResult
{
    /// <summary>Tournament deleted.</summary>
    Deleted,

    /// <summary>Tournament not found or does not belong to the user.</summary>
    NotFound,

    /// <summary>Tournament has a summary or entries: it cannot be deleted.</summary>
    HasSummary,
}

public interface ITournamentDeleteStore
{
    /// <summary>
    /// Deletes a tournament that has no summary (no entries), along with its hands, hand facts and coaching reports.
    /// Returns <see cref="TournamentDeleteResult.NotFound"/> when the tournament does not exist or belongs to another user,
    /// <see cref="TournamentDeleteResult.HasSummary"/> when entries exist, or <see cref="TournamentDeleteResult.Deleted"/> on success.
    /// </summary>
    Task<TournamentDeleteResult> DeleteAsync(Guid userId, Guid tournamentId, CancellationToken cancellationToken);
}

/// <param name="To">Exclusive upper bound.</param>
/// <param name="Search">Part of the tournament name, case-insensitive; totals follow the search.</param>
/// <param name="Mode">"sng", "mtt" or "spin" to restrict to one format family; null means all.</param>
/// <param name="Status">"known" for results only, "missing" for tournaments without a result; null means all.</param>
public sealed record TournamentFilter(DateTimeOffset? From, DateTimeOffset? To, decimal? MinBuyIn, decimal? MaxBuyIn, int Page, int PageSize, string? Search = null, string? Mode = null, string? Status = null);

/// <param name="BuyIn">Price of one entry, fee included; null when unknown.</param>
/// <param name="FinishPosition">Position of the last entry.</param>
/// <param name="Coverage">Null while it is being computed.</param>
public sealed record TournamentListItem(
    Guid Id,
    string Name,
    DateTimeOffset? StartedAt,
    string? Currency,
    decimal? BuyIn,
    int? RegisteredPlayers,
    int? FinishPosition,
    int HandCount,
    TournamentResult Result,
    PokerRoom Room,
    TournamentCoverage? Coverage = null);

public sealed record TournamentPage(IReadOnlyList<TournamentListItem> Items, int Page, int PageSize, int TotalCount, PerformanceFigures Totals);

/// <summary>
/// The tournaments screen: list, filters and totals. Results are computed in memory over all filtered
/// tournaments (totals need them all anyway). A player has thousands of tournaments, not millions:
/// move the aggregation to SQL when a profile shows it matters.
/// </summary>
public sealed class TournamentListService(ITournamentReadStore store)
{
    public async Task<TournamentPage> ListAsync(Guid userId, TournamentFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var facts = await store.ListAsync(userId, filter.From, filter.To, cancellationToken);
        var rows = facts
            .Where(f => filter.Mode is null
                || (filter.Mode == "sng" && f.Mode == "sng")
                || (filter.Mode == "mtt" && (f.Mode == "tt" || f.Mode == "mtt"))
                || (filter.Mode == "spin" && f.Mode == "spin"))
            .Select(f => (Facts: f, Item: ToItem(f)))
            .Where(r => filter.MinBuyIn is null || (r.Item.BuyIn is { } b && b >= filter.MinBuyIn))
            .Where(r => filter.MaxBuyIn is null || (r.Item.BuyIn is { } b && b <= filter.MaxBuyIn))
            .Where(r => string.IsNullOrWhiteSpace(filter.Search) || r.Item.Name.Contains(filter.Search.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(r => filter.Status is null
                || (filter.Status == "known" && r.Item.Result.Status == TournamentResultStatus.Known)
                || (filter.Status == "missing" && r.Item.Result.Status != TournamentResultStatus.Known))
            .ToList();

        var items = rows.Select(r => r.Item).ToList();
        var page = items.Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToList();
        return new TournamentPage(page, filter.Page, filter.PageSize, items.Count,
            PerformanceFigures.Of(rows.Select(r => ToBreakdown(r.Facts, r.Item.Result)).ToList()));
    }

    internal static TournamentListItem ToItem(TournamentFacts facts)
    {
        var buyIn = BuyInPerEntry(facts);
        return new TournamentListItem(
            facts.Id,
            facts.Name,
            facts.StartedAt,
            facts.Currency,
            buyIn,
            facts.RegisteredPlayers,
            facts.Entries.Count == 0 ? null : facts.Entries[^1].FinishPosition,
            facts.HandCount,
            TournamentResult.Compute(buyIn, facts.Entries, facts.RebuyCost, facts.AddonCost),
            facts.Room,
            facts.Coverage);
    }

    /// <summary>The summary splits the buy-in (prize pool + bounty + fee); hands only give it without the fee, plus the fee.</summary>
    internal static decimal? BuyInPerEntry(TournamentFacts facts) =>
        facts.PrizePoolBuyIn is { } prizePool && facts.Fee is { } fee
            ? prizePool + (facts.BountyBuyIn ?? 0m) + fee
            : facts.BuyInExcludingFee is { } excludingFee && facts.Fee is { } handFee
                ? excludingFee + handFee
                : null;

    /// <summary>Pairs a tournament result with its buy-in component breakdown for aggregation.</summary>
    internal static TournamentResultWithBreakdown ToBreakdown(TournamentFacts facts, TournamentResult result)
    {
        if (result.Status != TournamentResultStatus.Known)
            return new TournamentResultWithBreakdown(result, null, 0m, null, 0m);

        var entries = facts.Entries.Count;
        var totalFees = facts.Fee is { } fee ? fee * entries : (decimal?)null;
        var totalBountyBuyIns = (facts.BountyBuyIn ?? 0m) * entries;
        var totalPrizePoolBuyIns = facts.PrizePoolBuyIn is { } pp ? pp * entries : (decimal?)null;

        var rebuys = facts.Entries.Sum(e => e.Rebuys);
        var addons = facts.Entries.Sum(e => e.Addons);
        var totalRebuysCost = (rebuys * (facts.RebuyCost ?? 0m)) + (addons * (facts.AddonCost ?? 0m));

        return new TournamentResultWithBreakdown(result, totalFees, totalBountyBuyIns, totalPrizePoolBuyIns, totalRebuysCost);
    }
}
