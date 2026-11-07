using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tournaments;

/// <summary>ROI and volume breakdown for one multiplier tier.</summary>
public sealed record MultiplierTierStats(
    /// <summary>Multiplier value (2, 3, 5, 10, …). Tournaments that didn't match a known tier are grouped under 0.</summary>
    int Multiplier,
    int Count,
    decimal TotalCost,
    decimal TotalWinnings,
    decimal Profit,
    /// <summary>ROI for this tier (profit / cost), null when cost is 0.</summary>
    decimal? Roi);

/// <summary>Aggregate Spin performance across all sessions.</summary>
public sealed record SpinPerformanceStats(
    int TotalSpins,
    int TotalSessions,
    int TotalHands,
    decimal TotalBuyIns,
    decimal TotalWinnings,
    decimal Profit,
    /// <summary>Overall ROI (profit / buy-ins), null when buy-ins are 0.</summary>
    decimal? Roi,
    /// <summary>Lower bound of 95 % confidence interval on ROI; null with fewer than 10 results.</summary>
    decimal? RoiLow,
    /// <summary>Upper bound of 95 % confidence interval on ROI; null with fewer than 10 results.</summary>
    decimal? RoiHigh,
    /// <summary>Proportion of spins with a prize > 0 (ITM).</summary>
    decimal? Itm,
    decimal? AvgBuyIn,
    string? Currency,
    IReadOnlyList<MultiplierTierStats> MultiplierTiers);

/// <summary>Computes aggregate Spin performance KPIs from tournament facts.</summary>
public sealed class SpinPerformanceService(ITournamentReadStore store)
{
    private const int MinResultsForInterval = 10;

    public async Task<SpinPerformanceStats> GetAsync(
        Guid userId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
    {
        var facts = await store.ListAsync(userId, from, to, cancellationToken);
        var spins = facts
            .Where(f => f.SubFormat == TournamentSubFormat.Spin)
            .ToList();

        var sessions = SpinSessionService.GroupSessions(
            spins.OrderBy(f => f.StartedAt ?? DateTimeOffset.MaxValue).ToList());

        // Per-spin cost and winnings.
        var spinResults = new List<SpinResult>();
        foreach (var spin in spins)
        {
            var buyIn = TournamentListService.BuyInPerEntry(spin);
            if (buyIn is null) continue;

            var entries = Math.Max(spin.Entries.Count, 1);
            var rebuys = spin.Entries.Sum(e => e.Rebuys) * (spin.RebuyCost ?? 0m);
            var addons = spin.Entries.Sum(e => e.Addons) * (spin.AddonCost ?? 0m);
            var cost = buyIn.Value * entries + rebuys + addons;
            var winnings = spin.Entries.Sum(e => (e.PrizeWinnings ?? 0m) + (e.BountyWinnings ?? 0m));
            var multiplier = DeriveMultiplier(spin);

            spinResults.Add(new SpinResult(cost, winnings, multiplier, spin.Entries.Any(e => e.PrizeWinnings is > 0)));
        }

        var totalBuyIns = spinResults.Sum(s => s.Cost);
        var totalWinnings = spinResults.Sum(s => s.Winnings);
        var profit = totalWinnings - totalBuyIns;
        var roi = totalBuyIns > 0 ? Math.Round(profit / totalBuyIns, 4) : (decimal?)null;

        // ROI confidence interval.
        var interval = spinResults.Count >= MinResultsForInterval
            ? RoiInterval.Of(spinResults.Select(s => (s.Cost, s.Winnings - s.Cost)))
            : null;

        var itmCount = spinResults.Count(s => s.Itm);
        var itm = spinResults.Count > 0
            ? Math.Round((decimal)itmCount / spinResults.Count, 4)
            : (decimal?)null;

        var buyIns = spinResults.Where(s => s.Cost > 0).Select(s => s.Cost).ToList();
        var avgBuyIn = buyIns.Count > 0 ? Math.Round(buyIns.Average(), 2) : (decimal?)null;

        // Group by multiplier tier.
        var tiers = spinResults
            .GroupBy(s => s.Multiplier)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var tierCost = g.Sum(s => s.Cost);
                var tierWinnings = g.Sum(s => s.Winnings);
                var tierProfit = tierWinnings - tierCost;
                return new MultiplierTierStats(
                    g.Key,
                    g.Count(),
                    tierCost,
                    tierWinnings,
                    tierProfit,
                    tierCost > 0 ? Math.Round(tierProfit / tierCost, 4) : null);
            })
            .ToList();

        var currency = spins.FirstOrDefault(s => s.Currency is not null)?.Currency;

        return new SpinPerformanceStats(
            spins.Count,
            sessions.Count,
            spins.Sum(s => s.HandCount),
            totalBuyIns,
            totalWinnings,
            profit,
            roi,
            interval?.Low,
            interval?.High,
            itm,
            avgBuyIn,
            currency,
            tiers);
    }

    /// <summary>
    /// Derives the multiplier from the prize pool and buy-in data.
    /// Returns the nearest standard tier (2, 3, 5, 10, 25, …) or 0 when it cannot be computed.
    /// </summary>
    internal static int DeriveMultiplier(TournamentFacts spin)
    {
        if (spin.PrizePool is not { } prizePool || prizePool <= 0)
            return 0;

        // PrizePoolBuyIn is the per-player contribution to the prize pool (excluding fee and bounty).
        var perPlayer = spin.PrizePoolBuyIn ?? spin.BuyInExcludingFee;
        var players = spin.RegisteredPlayers;
        if (perPlayer is not { } pp || pp <= 0 || players is not { } n || n <= 0)
            return 0;

        var raw = prizePool / (pp * n);
        return SnapToTier(raw);
    }

    /// <summary>Snaps a raw multiplier ratio to the nearest standard Spin tier.</summary>
    private static int SnapToTier(decimal raw)
    {
        // Standard tiers used by most rooms (Winamax/Betclic Expresso, PokerStars Spin, GGPoker Spin & Gold).
        ReadOnlySpan<int> tiers = [2, 3, 4, 5, 6, 8, 10, 25, 50, 100, 250, 1000, 10000];
        var rounded = (int)Math.Round(raw);
        if (rounded < 2) return 2; // Floor at 2x for rounding artefacts.

        var best = tiers[0];
        var bestDist = Math.Abs(rounded - best);
        foreach (var tier in tiers)
        {
            var dist = Math.Abs(rounded - tier);
            if (dist < bestDist)
            {
                best = tier;
                bestDist = dist;
            }
        }

        return best;
    }

    private sealed record SpinResult(decimal Cost, decimal Winnings, int Multiplier, bool Itm);
}
