using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tournaments;

/// <summary>A gap larger than this between two consecutive Spin tournaments starts a new session.</summary>
public static class SpinSessionGap
{
    public static readonly TimeSpan Max = TimeSpan.FromMinutes(30);
}

/// <summary>Summary of a group of Spin tournaments played in one sitting.</summary>
public sealed record SpinSessionSummary(
    /// <summary>Id of the first tournament in the session (stable identifier).</summary>
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    int DurationMinutes,
    /// <summary>Number of Spin tournaments played.</summary>
    int SpinCount,
    /// <summary>Total hands across all spins.</summary>
    int TotalHands,
    /// <summary>Average buy-in per entry (fee included), null when unknown.</summary>
    decimal? AvgBuyIn,
    string? Currency,
    /// <summary>Net profit/loss for the session (total winnings − total cost).</summary>
    decimal NetMoney,
    /// <summary>ROI = (net / total cost) × 100, null when cost is unknown.</summary>
    decimal? Roi,
    /// <summary>Proportion of tournaments with a prize > 0 (ITM, in the money).</summary>
    decimal? Itm,
    /// <summary>Most common table size in the session (registered players).</summary>
    int? TableSize,
    PokerRoom Room);

public sealed record SpinSessionPage(
    IReadOnlyList<SpinSessionSummary> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed class SpinSessionService(ITournamentReadStore store)
{
    public async Task<SpinSessionPage> ListAsync(
        Guid userId, DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, CancellationToken cancellationToken,
        decimal? maxBuyIn = null, decimal? minBuyIn = null, int? tableSize = null)
    {
        var facts = await store.ListAsync(userId, from, to, cancellationToken);
        var spins = FilterSpins(facts, maxBuyIn, minBuyIn, tableSize);

        var sessions = GroupSessions(spins);
        var total = sessions.Count;
        var items = sessions
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new SpinSessionPage(items, page, pageSize, total);
    }

    /// <summary>Filters and orders Spin tournaments by buy-in and table size.</summary>
    internal static IReadOnlyList<TournamentFacts> FilterSpins(
        IReadOnlyList<TournamentFacts> facts, decimal? maxBuyIn, decimal? minBuyIn, int? tableSize)
    {
        IEnumerable<TournamentFacts> spins = facts
            .Where(f => f.SubFormat == TournamentSubFormat.Spin);

        if (maxBuyIn.HasValue)
            spins = spins.Where(f => TournamentListService.BuyInPerEntry(f) is { } bi && bi <= maxBuyIn.Value);

        if (minBuyIn.HasValue)
            spins = spins.Where(f => TournamentListService.BuyInPerEntry(f) is { } bi && bi >= minBuyIn.Value);

        if (tableSize.HasValue)
            spins = spins.Where(f => f.RegisteredPlayers == tableSize.Value);

        return spins
            .OrderBy(f => f.StartedAt ?? DateTimeOffset.MaxValue)
            .ToList();
    }

    internal static IReadOnlyList<SpinSessionSummary> GroupSessions(IReadOnlyList<TournamentFacts> spins)
    {
        if (spins.Count == 0) return [];

        var sessions = new List<List<TournamentFacts>>();
        var current = new List<TournamentFacts> { spins[0] };

        for (var i = 1; i < spins.Count; i++)
        {
            var prev = spins[i - 1].StartedAt ?? DateTimeOffset.MinValue;
            var curr = spins[i].StartedAt ?? DateTimeOffset.MinValue;

            if (curr - prev > SpinSessionGap.Max)
            {
                sessions.Add(current);
                current = [];
            }

            current.Add(spins[i]);
        }

        sessions.Add(current);

        return sessions
            .Select(Summarise)
            .OrderByDescending(s => s.StartedAt)
            .ToList();
    }

    private static SpinSessionSummary Summarise(List<TournamentFacts> spins)
    {
        var first = spins[0];
        var last = spins[^1];
        var startedAt = first.StartedAt ?? DateTimeOffset.MinValue;
        var endedAt = last.StartedAt ?? DateTimeOffset.MinValue;
        var duration = (int)Math.Round((endedAt - startedAt).TotalMinutes);

        var totalHands = spins.Sum(s => s.HandCount);

        var buyIns = spins
            .Select(TournamentListService.BuyInPerEntry)
            .Where(b => b.HasValue)
            .Select(b => b!.Value)
            .ToList();

        var avgBuyIn = buyIns.Count > 0 ? Math.Round(buyIns.Average(), 2) : (decimal?)null;

        // Total cost = sum of buy-in per entry × entries count + rebuys/addons.
        var totalCost = spins.Sum(s =>
        {
            var bi = TournamentListService.BuyInPerEntry(s);
            if (bi is null) return 0m;
            var entries = Math.Max(s.Entries.Count, 1);
            var rebuys = s.Entries.Sum(e => e.Rebuys) * (s.RebuyCost ?? 0m);
            var addons = s.Entries.Sum(e => e.Addons) * (s.AddonCost ?? 0m);
            return bi.Value * entries + rebuys + addons;
        });

        var totalWinnings = spins.Sum(s =>
            s.Entries.Sum(e => (e.PrizeWinnings ?? 0m) + (e.BountyWinnings ?? 0m)));

        var netMoney = Math.Round(totalWinnings - totalCost, 2);
        var roi = totalCost > 0 ? Math.Round((totalWinnings - totalCost) / totalCost * 100m, 1) : (decimal?)null;

        var itmCount = spins.Count(s => s.Entries.Any(e => e.PrizeWinnings is > 0));
        var itm = spins.Count > 0 ? Math.Round((decimal)itmCount / spins.Count * 100m, 1) : (decimal?)null;

        // Most common table size.
        var tableSize = spins
            .Where(s => s.RegisteredPlayers.HasValue)
            .GroupBy(s => s.RegisteredPlayers!.Value)
            .OrderByDescending(g => g.Count())
            .Select(g => (int?)g.Key)
            .FirstOrDefault();

        return new SpinSessionSummary(
            first.Id,
            startedAt,
            endedAt,
            duration,
            spins.Count,
            totalHands,
            avgBuyIn,
            first.Currency,
            netMoney,
            roi,
            itm,
            tableSize,
            first.Room);
    }
}
