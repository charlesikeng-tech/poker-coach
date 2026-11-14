using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Ranges;
using PokerCoach.Application.Statistics;
using PokerCoach.Application.Training;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Training;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Domain.Tournaments;
using PokerCoach.Infrastructure.Poker;
using PokerCoach.Infrastructure.Tournaments;

namespace PokerCoach.Infrastructure.Statistics;

/// <summary>One aggregate query (COUNT ... FILTER per flag, grouped by position): no hand leaves the database.</summary>
/// <remarks>
/// Each method creates its own <see cref="PokerCoachDbContext"/> from the factory so that independent
/// queries can run in parallel from the service layer (<c>Task.WhenAll</c>) without violating EF Core's
/// single-thread-per-context rule.
/// </remarks>
internal sealed class StatisticsReadStore(IDbContextFactory<PokerCoachDbContext> dbFactory, IMemoryCache cache) : IStatisticsReadStore, ICashPerformanceReadStore, ICashSessionReadStore, IRangeReadStore, IAllInReadStore, IRealSpotStore, IPlayedSizingStore, ISpinSessionHandStore
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    /// <summary>Generation entries live longer than the data cache so an invalidation always causes a miss.</summary>
    private static readonly TimeSpan GenerationTtl = TimeSpan.FromHours(1);

    /// <summary>Set once from the singleton <see cref="IMemoryCache"/>; used by the static <see cref="InvalidateUser"/>.</summary>
    private static IMemoryCache? SharedCache;

    internal static void InvalidateUser(Guid userId)
    {
        if (SharedCache is not { } c) return;
        var key = $"stats:gen:{userId}";
        var gen = c.TryGetValue(key, out long current) ? current + 1 : 1;
        c.Set(key, gen, GenerationTtl);
    }

    private async Task<T> Cached<T>(string method, Guid userId, int factsVersion, StatisticsFilter filter, Func<PokerCoachDbContext, Task<T>> factory)
    {
        SharedCache ??= cache;
        var gen = cache.TryGetValue($"stats:gen:{userId}", out long g) ? g : 0L;
        var key = $"stats:{userId}:{factsVersion}:{gen}:{method}:{filter.GetHashCode()}";
        if (cache.TryGetValue(key, out object? cached))
            return (T)cached!;
        await using var db = dbFactory.CreateDbContext();
        var result = await factory(db);
        cache.Set(key, (object)result!, CacheDuration);
        return result;
    }
    public Task<IReadOnlyList<(PokerPosition? Position, HeroStatCounts Counts)>> CountByPositionAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountByPositionAsync), userId, factsVersion, filter, async db =>
        {
            var rows = await Filtered(db, userId, filter, factsVersion)
                .GroupBy(x => new { x.F.Position, x.F.PlayersDealt })
                .Select(g => new
                {
                    g.Key.Position,
                    g.Key.PlayersDealt,
                    Hands = g.Count(),
                    PreflopDecisions = g.Count(x => x.F.HadPreflopDecision),
                    Vpip = g.Count(x => x.F.Vpip),
                    Pfr = g.Count(x => x.F.Pfr),
                    RfiOpportunities = g.Count(x => x.F.RfiOpportunity),
                    Rfi = g.Count(x => x.F.Rfi),
                    Limp = g.Count(x => x.F.Limp),
                    StealOpportunities = g.Count(x => x.F.StealOpportunity),
                    Steal = g.Count(x => x.F.Steal),
                    ThreeBetOpportunities = g.Count(x => x.F.ThreeBetOpportunity),
                    ThreeBet = g.Count(x => x.F.ThreeBet),
                    FoldToThreeBetOpportunities = g.Count(x => x.F.FoldToThreeBetOpportunity),
                    FoldToThreeBet = g.Count(x => x.F.FoldToThreeBet),
                    SawFlop = g.Count(x => x.F.SawFlop),
                    CbetFlopOpportunities = g.Count(x => x.F.CbetFlopOpportunity),
                    CbetFlop = g.Count(x => x.F.CbetFlop),
                    WentToShowdown = g.Count(x => x.F.WentToShowdown),
                    WonAtShowdown = g.Count(x => x.F.WonAtShowdown),
                    NetBigBlinds = g.Sum(x => x.F.NetBigBlinds),
                    FoldToCbetFlopOpportunities = g.Count(x => x.F.FoldToCbetFlopOpportunity),
                    FoldToCbetFlop = g.Count(x => x.F.FoldToCbetFlop),
                    RaiseCbetFlop = g.Count(x => x.F.RaiseCbetFlop),
                    CbetTurnOpportunities = g.Count(x => x.F.CbetTurnOpportunity),
                    CbetTurn = g.Count(x => x.F.CbetTurn),
                    CheckRaiseFlopOpportunities = g.Count(x => x.F.CheckRaiseFlopOpportunity),
                    CheckRaiseFlop = g.Count(x => x.F.CheckRaiseFlop),
                    WonWhenSawFlop = g.Count(x => x.F.WonWhenSawFlop),
                    PostflopAggressive = g.Sum(x => x.F.PostflopAggressive),
                    PostflopDecisions = g.Sum(x => x.F.PostflopDecisions),
                    FoldToCbetTurnOpportunities = g.Count(x => x.F.FoldToCbetTurnOpportunity),
                    FoldToCbetTurn = g.Count(x => x.F.FoldToCbetTurn),
                    DonkBetFlopOpportunities = g.Count(x => x.F.DonkBetFlopOpportunity),
                    DonkBetFlop = g.Count(x => x.F.DonkBetFlop),
                    ProbeBetTurnOpportunities = g.Count(x => x.F.ProbeBetTurnOpportunity),
                    ProbeBetTurn = g.Count(x => x.F.ProbeBetTurn),
                    SqueezeOpportunities = g.Count(x => x.F.SqueezeOpportunity),
                    Squeeze = g.Count(x => x.F.Squeeze),
                    CbetFlopSizingSum = g.Sum(x => x.F.CbetFlopPotFraction ?? 0m),
                    CbetFlopSizingCount = g.Count(x => x.F.CbetFlopPotFraction != null),
                    CbetTurnSizingSum = g.Sum(x => x.F.CbetTurnPotFraction ?? 0m),
                    CbetTurnSizingCount = g.Count(x => x.F.CbetTurnPotFraction != null),
                    AllInAdjustedNetBigBlinds = g.Sum(x => x.F.AllInExpectedNetChips != null && x.F.BigBlind > 0
                        ? (decimal)x.F.AllInExpectedNetChips.Value / x.F.BigBlind
                        : x.F.NetBigBlinds),
                    CbetRiverOpportunities = g.Count(x => x.F.CbetRiverOpportunity),
                    CbetRiver = g.Count(x => x.F.CbetRiver),
                    FoldToCbetRiverOpportunities = g.Count(x => x.F.FoldToCbetRiverOpportunity),
                    FoldToCbetRiver = g.Count(x => x.F.FoldToCbetRiver),
                    CbetRiverSizingSum = g.Sum(x => x.F.CbetRiverPotFraction ?? 0m),
                    CbetRiverSizingCount = g.Count(x => x.F.CbetRiverPotFraction != null),
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<(PokerPosition? Position, HeroStatCounts Counts)> result = rows
                .Select(r => (
                    Position: r.Position is { } p && filter.Format is { } format ? OpeningSeat.Canonical(p, r.PlayersDealt, format) : r.Position,
                    Counts: new HeroStatCounts(
                        r.Hands,
                        r.PreflopDecisions,
                        r.Vpip,
                        r.Pfr,
                        r.RfiOpportunities,
                        r.Rfi,
                        r.Limp,
                        r.StealOpportunities,
                        r.Steal,
                        r.ThreeBetOpportunities,
                        r.ThreeBet,
                        r.FoldToThreeBetOpportunities,
                        r.FoldToThreeBet,
                        r.SawFlop,
                        r.CbetFlopOpportunities,
                        r.CbetFlop,
                        r.WentToShowdown,
                        r.WonAtShowdown,
                        r.NetBigBlinds,
                        r.FoldToCbetFlopOpportunities,
                        r.FoldToCbetFlop,
                        r.RaiseCbetFlop,
                        r.CbetTurnOpportunities,
                        r.CbetTurn,
                        r.CheckRaiseFlopOpportunities,
                        r.CheckRaiseFlop,
                        r.WonWhenSawFlop,
                        r.PostflopAggressive,
                        r.PostflopDecisions,
                        r.FoldToCbetTurnOpportunities,
                        r.FoldToCbetTurn,
                        r.DonkBetFlopOpportunities,
                        r.DonkBetFlop,
                        r.ProbeBetTurnOpportunities,
                        r.ProbeBetTurn,
                        r.SqueezeOpportunities,
                        r.Squeeze,
                        r.CbetFlopSizingSum,
                        r.CbetFlopSizingCount,
                        r.CbetTurnSizingSum,
                        r.CbetTurnSizingCount,
                        r.AllInAdjustedNetBigBlinds,
                        r.CbetRiverOpportunities,
                        r.CbetRiver,
                        r.FoldToCbetRiverOpportunities,
                        r.FoldToCbetRiver,
                        r.CbetRiverSizingSum,
                        r.CbetRiverSizingCount)))
                .GroupBy(r => r.Position)
                .Select(g => (g.Key, g.Aggregate(HeroStatCounts.Zero, (total, r) => total.Add(r.Counts))))
                .ToList();
            return result;
        });
    }

    /// <summary>One aggregate query grouped by year and month (timestamps are UTC: Npgsql reads them AT TIME ZONE UTC).</summary>
    public Task<IReadOnlyList<(DateOnly Month, HeroStatCounts Counts)>> CountByMonthAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountByMonthAsync), userId, factsVersion, filter, async db =>
        {
            var rows = await Filtered(db, userId, filter, factsVersion)
                .GroupBy(x => new { x.StartedAt.Year, x.StartedAt.Month })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    Hands = g.Count(),
                    PreflopDecisions = g.Count(x => x.F.HadPreflopDecision),
                    Vpip = g.Count(x => x.F.Vpip),
                    Pfr = g.Count(x => x.F.Pfr),
                    RfiOpportunities = g.Count(x => x.F.RfiOpportunity),
                    Rfi = g.Count(x => x.F.Rfi),
                    Limp = g.Count(x => x.F.Limp),
                    StealOpportunities = g.Count(x => x.F.StealOpportunity),
                    Steal = g.Count(x => x.F.Steal),
                    ThreeBetOpportunities = g.Count(x => x.F.ThreeBetOpportunity),
                    ThreeBet = g.Count(x => x.F.ThreeBet),
                    FoldToThreeBetOpportunities = g.Count(x => x.F.FoldToThreeBetOpportunity),
                    FoldToThreeBet = g.Count(x => x.F.FoldToThreeBet),
                    SawFlop = g.Count(x => x.F.SawFlop),
                    CbetFlopOpportunities = g.Count(x => x.F.CbetFlopOpportunity),
                    CbetFlop = g.Count(x => x.F.CbetFlop),
                    WentToShowdown = g.Count(x => x.F.WentToShowdown),
                    WonAtShowdown = g.Count(x => x.F.WonAtShowdown),
                    NetBigBlinds = g.Sum(x => x.F.NetBigBlinds),
                    FoldToCbetFlopOpportunities = g.Count(x => x.F.FoldToCbetFlopOpportunity),
                    FoldToCbetFlop = g.Count(x => x.F.FoldToCbetFlop),
                    RaiseCbetFlop = g.Count(x => x.F.RaiseCbetFlop),
                    CbetTurnOpportunities = g.Count(x => x.F.CbetTurnOpportunity),
                    CbetTurn = g.Count(x => x.F.CbetTurn),
                    CheckRaiseFlopOpportunities = g.Count(x => x.F.CheckRaiseFlopOpportunity),
                    CheckRaiseFlop = g.Count(x => x.F.CheckRaiseFlop),
                    WonWhenSawFlop = g.Count(x => x.F.WonWhenSawFlop),
                    PostflopAggressive = g.Sum(x => x.F.PostflopAggressive),
                    PostflopDecisions = g.Sum(x => x.F.PostflopDecisions),
                    FoldToCbetTurnOpportunities = g.Count(x => x.F.FoldToCbetTurnOpportunity),
                    FoldToCbetTurn = g.Count(x => x.F.FoldToCbetTurn),
                    DonkBetFlopOpportunities = g.Count(x => x.F.DonkBetFlopOpportunity),
                    DonkBetFlop = g.Count(x => x.F.DonkBetFlop),
                    ProbeBetTurnOpportunities = g.Count(x => x.F.ProbeBetTurnOpportunity),
                    ProbeBetTurn = g.Count(x => x.F.ProbeBetTurn),
                    SqueezeOpportunities = g.Count(x => x.F.SqueezeOpportunity),
                    Squeeze = g.Count(x => x.F.Squeeze),
                    CbetFlopSizingSum = g.Sum(x => x.F.CbetFlopPotFraction ?? 0m),
                    CbetFlopSizingCount = g.Count(x => x.F.CbetFlopPotFraction != null),
                    CbetTurnSizingSum = g.Sum(x => x.F.CbetTurnPotFraction ?? 0m),
                    CbetTurnSizingCount = g.Count(x => x.F.CbetTurnPotFraction != null),
                    AllInAdjustedNetBigBlinds = g.Sum(x => x.F.AllInExpectedNetChips != null && x.F.BigBlind > 0
                        ? (decimal)x.F.AllInExpectedNetChips.Value / x.F.BigBlind
                        : x.F.NetBigBlinds),
                    CbetRiverOpportunities = g.Count(x => x.F.CbetRiverOpportunity),
                    CbetRiver = g.Count(x => x.F.CbetRiver),
                    FoldToCbetRiverOpportunities = g.Count(x => x.F.FoldToCbetRiverOpportunity),
                    FoldToCbetRiver = g.Count(x => x.F.FoldToCbetRiver),
                    CbetRiverSizingSum = g.Sum(x => x.F.CbetRiverPotFraction ?? 0m),
                    CbetRiverSizingCount = g.Count(x => x.F.CbetRiverPotFraction != null),
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<(DateOnly Month, HeroStatCounts Counts)> result = rows
                .OrderBy(r => r.Year).ThenBy(r => r.Month)
                .Select(r => (new DateOnly(r.Year, r.Month, 1), new HeroStatCounts(
                    r.Hands, r.PreflopDecisions, r.Vpip, r.Pfr, r.RfiOpportunities, r.Rfi, r.Limp, r.StealOpportunities, r.Steal,
                    r.ThreeBetOpportunities, r.ThreeBet, r.FoldToThreeBetOpportunities, r.FoldToThreeBet, r.SawFlop,
                    r.CbetFlopOpportunities, r.CbetFlop, r.WentToShowdown, r.WonAtShowdown, r.NetBigBlinds,
                    r.FoldToCbetFlopOpportunities, r.FoldToCbetFlop, r.RaiseCbetFlop, r.CbetTurnOpportunities, r.CbetTurn,
                    r.CheckRaiseFlopOpportunities, r.CheckRaiseFlop, r.WonWhenSawFlop, r.PostflopAggressive, r.PostflopDecisions,
                    r.FoldToCbetTurnOpportunities, r.FoldToCbetTurn, r.DonkBetFlopOpportunities, r.DonkBetFlop,
                    r.ProbeBetTurnOpportunities, r.ProbeBetTurn,
                    r.SqueezeOpportunities, r.Squeeze,
                    r.CbetFlopSizingSum, r.CbetFlopSizingCount,
                    r.CbetTurnSizingSum, r.CbetTurnSizingCount,
                    r.AllInAdjustedNetBigBlinds,
                    r.CbetRiverOpportunities, r.CbetRiver,
                    r.FoldToCbetRiverOpportunities, r.FoldToCbetRiver,
                    r.CbetRiverSizingSum, r.CbetRiverSizingCount)))
                .ToList();
            return result;
        });
    }

    public async Task<IReadOnlyList<(DateOnly WeekStart, PokerPosition? Position, HeroStatCounts Counts)>> CountByWeekAndPositionAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var rows = await Filtered(db, userId, filter, factsVersion)
            .GroupBy(x => new { x.StartedAt.Year, x.StartedAt.Month, x.StartedAt.Day, x.F.Position, x.F.PlayersDealt })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                g.Key.Position,
                g.Key.PlayersDealt,
                Hands = g.Count(),
                PreflopDecisions = g.Count(x => x.F.HadPreflopDecision),
                Vpip = g.Count(x => x.F.Vpip),
                Pfr = g.Count(x => x.F.Pfr),
                RfiOpportunities = g.Count(x => x.F.RfiOpportunity),
                Rfi = g.Count(x => x.F.Rfi),
                Limp = g.Count(x => x.F.Limp),
                StealOpportunities = g.Count(x => x.F.StealOpportunity),
                Steal = g.Count(x => x.F.Steal),
                ThreeBetOpportunities = g.Count(x => x.F.ThreeBetOpportunity),
                ThreeBet = g.Count(x => x.F.ThreeBet),
                FoldToThreeBetOpportunities = g.Count(x => x.F.FoldToThreeBetOpportunity),
                FoldToThreeBet = g.Count(x => x.F.FoldToThreeBet),
                SawFlop = g.Count(x => x.F.SawFlop),
                CbetFlopOpportunities = g.Count(x => x.F.CbetFlopOpportunity),
                CbetFlop = g.Count(x => x.F.CbetFlop),
                WentToShowdown = g.Count(x => x.F.WentToShowdown),
                WonAtShowdown = g.Count(x => x.F.WonAtShowdown),
                NetBigBlinds = g.Sum(x => x.F.NetBigBlinds),
                FoldToCbetFlopOpportunities = g.Count(x => x.F.FoldToCbetFlopOpportunity),
                FoldToCbetFlop = g.Count(x => x.F.FoldToCbetFlop),
                RaiseCbetFlop = g.Count(x => x.F.RaiseCbetFlop),
                CbetTurnOpportunities = g.Count(x => x.F.CbetTurnOpportunity),
                CbetTurn = g.Count(x => x.F.CbetTurn),
                CheckRaiseFlopOpportunities = g.Count(x => x.F.CheckRaiseFlopOpportunity),
                CheckRaiseFlop = g.Count(x => x.F.CheckRaiseFlop),
                WonWhenSawFlop = g.Count(x => x.F.WonWhenSawFlop),
                PostflopAggressive = g.Sum(x => x.F.PostflopAggressive),
                PostflopDecisions = g.Sum(x => x.F.PostflopDecisions),
                FoldToCbetTurnOpportunities = g.Count(x => x.F.FoldToCbetTurnOpportunity),
                FoldToCbetTurn = g.Count(x => x.F.FoldToCbetTurn),
                DonkBetFlopOpportunities = g.Count(x => x.F.DonkBetFlopOpportunity),
                DonkBetFlop = g.Count(x => x.F.DonkBetFlop),
                ProbeBetTurnOpportunities = g.Count(x => x.F.ProbeBetTurnOpportunity),
                ProbeBetTurn = g.Count(x => x.F.ProbeBetTurn),
                SqueezeOpportunities = g.Count(x => x.F.SqueezeOpportunity),
                Squeeze = g.Count(x => x.F.Squeeze),
                CbetFlopSizingSum = g.Sum(x => x.F.CbetFlopPotFraction ?? 0m),
                CbetFlopSizingCount = g.Count(x => x.F.CbetFlopPotFraction != null),
                CbetTurnSizingSum = g.Sum(x => x.F.CbetTurnPotFraction ?? 0m),
                CbetTurnSizingCount = g.Count(x => x.F.CbetTurnPotFraction != null),
                AllInAdjustedNetBigBlinds = g.Sum(x => x.F.AllInExpectedNetChips != null && x.F.BigBlind > 0
                    ? (decimal)x.F.AllInExpectedNetChips.Value / x.F.BigBlind
                    : x.F.NetBigBlinds),
                CbetRiverOpportunities = g.Count(x => x.F.CbetRiverOpportunity),
                CbetRiver = g.Count(x => x.F.CbetRiver),
                FoldToCbetRiverOpportunities = g.Count(x => x.F.FoldToCbetRiverOpportunity),
                FoldToCbetRiver = g.Count(x => x.F.FoldToCbetRiver),
                CbetRiverSizingSum = g.Sum(x => x.F.CbetRiverPotFraction ?? 0m),
                CbetRiverSizingCount = g.Count(x => x.F.CbetRiverPotFraction != null),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r =>
            {
                var day = new DateOnly(r.Year, r.Month, r.Day);
                var sinceMonday = ((int)day.DayOfWeek + 6) % 7;
                return (
                    WeekStart: day.AddDays(-sinceMonday),
                    Position: r.Position is { } p && filter.Format is { } format
                        ? OpeningSeat.Canonical(p, r.PlayersDealt, format)
                        : r.Position,
                    Counts: new HeroStatCounts(
                        r.Hands, r.PreflopDecisions, r.Vpip, r.Pfr,
                        r.RfiOpportunities, r.Rfi, r.Limp,
                        r.StealOpportunities, r.Steal,
                        r.ThreeBetOpportunities, r.ThreeBet,
                        r.FoldToThreeBetOpportunities, r.FoldToThreeBet,
                        r.SawFlop, r.CbetFlopOpportunities, r.CbetFlop,
                        r.WentToShowdown, r.WonAtShowdown, r.NetBigBlinds,
                        r.FoldToCbetFlopOpportunities, r.FoldToCbetFlop, r.RaiseCbetFlop,
                        r.CbetTurnOpportunities, r.CbetTurn,
                        r.CheckRaiseFlopOpportunities, r.CheckRaiseFlop,
                        r.WonWhenSawFlop, r.PostflopAggressive, r.PostflopDecisions,
                        r.FoldToCbetTurnOpportunities, r.FoldToCbetTurn,
                        r.DonkBetFlopOpportunities, r.DonkBetFlop,
                        r.ProbeBetTurnOpportunities, r.ProbeBetTurn,
                        r.SqueezeOpportunities, r.Squeeze,
                        r.CbetFlopSizingSum, r.CbetFlopSizingCount,
                        r.CbetTurnSizingSum, r.CbetTurnSizingCount,
                        r.AllInAdjustedNetBigBlinds,
                        r.CbetRiverOpportunities, r.CbetRiver,
                        r.FoldToCbetRiverOpportunities, r.FoldToCbetRiver,
                        r.CbetRiverSizingSum, r.CbetRiverSizingCount));
            })
            .GroupBy(r => (r.WeekStart, r.Position))
            .Select(g => (g.Key.WeekStart, g.Key.Position, g.Aggregate(HeroStatCounts.Zero, (total, r) => total.Add(r.Counts))))
            .ToList();
    }

    /// <summary>One query for all three phases (early/middle/late), grouped by level band then aggregated.</summary>
    public async Task<IReadOnlyList<(TournamentPhase Phase, HeroStatCounts Counts)>> CountByPhaseAsync(
        Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        // Group by phase bucket derived from Level (same boundaries as TournamentPhases).
        var rows = await Filtered(db, userId, filter with { Phase = null }, factsVersion)
            .GroupBy(x => x.Level <= TournamentPhases.LastEarlyLevel ? 0 : x.Level <= TournamentPhases.LastMiddleLevel ? 1 : 2)
            .Select(g => new
            {
                PhaseKey = g.Key,
                Hands = g.Count(),
                PreflopDecisions = g.Count(x => x.F.HadPreflopDecision),
                Vpip = g.Count(x => x.F.Vpip),
                Pfr = g.Count(x => x.F.Pfr),
                RfiOpportunities = g.Count(x => x.F.RfiOpportunity),
                Rfi = g.Count(x => x.F.Rfi),
                Limp = g.Count(x => x.F.Limp),
                StealOpportunities = g.Count(x => x.F.StealOpportunity),
                Steal = g.Count(x => x.F.Steal),
                ThreeBetOpportunities = g.Count(x => x.F.ThreeBetOpportunity),
                ThreeBet = g.Count(x => x.F.ThreeBet),
                FoldToThreeBetOpportunities = g.Count(x => x.F.FoldToThreeBetOpportunity),
                FoldToThreeBet = g.Count(x => x.F.FoldToThreeBet),
                SawFlop = g.Count(x => x.F.SawFlop),
                CbetFlopOpportunities = g.Count(x => x.F.CbetFlopOpportunity),
                CbetFlop = g.Count(x => x.F.CbetFlop),
                WentToShowdown = g.Count(x => x.F.WentToShowdown),
                WonAtShowdown = g.Count(x => x.F.WonAtShowdown),
                NetBigBlinds = g.Sum(x => x.F.NetBigBlinds),
                FoldToCbetFlopOpportunities = g.Count(x => x.F.FoldToCbetFlopOpportunity),
                FoldToCbetFlop = g.Count(x => x.F.FoldToCbetFlop),
                RaiseCbetFlop = g.Count(x => x.F.RaiseCbetFlop),
                CbetTurnOpportunities = g.Count(x => x.F.CbetTurnOpportunity),
                CbetTurn = g.Count(x => x.F.CbetTurn),
                CheckRaiseFlopOpportunities = g.Count(x => x.F.CheckRaiseFlopOpportunity),
                CheckRaiseFlop = g.Count(x => x.F.CheckRaiseFlop),
                WonWhenSawFlop = g.Count(x => x.F.WonWhenSawFlop),
                PostflopAggressive = g.Sum(x => x.F.PostflopAggressive),
                PostflopDecisions = g.Sum(x => x.F.PostflopDecisions),
                FoldToCbetTurnOpportunities = g.Count(x => x.F.FoldToCbetTurnOpportunity),
                FoldToCbetTurn = g.Count(x => x.F.FoldToCbetTurn),
                DonkBetFlopOpportunities = g.Count(x => x.F.DonkBetFlopOpportunity),
                DonkBetFlop = g.Count(x => x.F.DonkBetFlop),
                ProbeBetTurnOpportunities = g.Count(x => x.F.ProbeBetTurnOpportunity),
                ProbeBetTurn = g.Count(x => x.F.ProbeBetTurn),
                SqueezeOpportunities = g.Count(x => x.F.SqueezeOpportunity),
                Squeeze = g.Count(x => x.F.Squeeze),
                CbetFlopSizingSum = g.Sum(x => x.F.CbetFlopPotFraction ?? 0m),
                CbetFlopSizingCount = g.Count(x => x.F.CbetFlopPotFraction != null),
                CbetTurnSizingSum = g.Sum(x => x.F.CbetTurnPotFraction ?? 0m),
                CbetTurnSizingCount = g.Count(x => x.F.CbetTurnPotFraction != null),
                AllInAdjustedNetBigBlinds = g.Sum(x => x.F.AllInExpectedNetChips != null && x.F.BigBlind > 0
                    ? (decimal)x.F.AllInExpectedNetChips.Value / x.F.BigBlind
                    : x.F.NetBigBlinds),
                CbetRiverOpportunities = g.Count(x => x.F.CbetRiverOpportunity),
                CbetRiver = g.Count(x => x.F.CbetRiver),
                FoldToCbetRiverOpportunities = g.Count(x => x.F.FoldToCbetRiverOpportunity),
                FoldToCbetRiver = g.Count(x => x.F.FoldToCbetRiver),
                CbetRiverSizingSum = g.Sum(x => x.F.CbetRiverPotFraction ?? 0m),
                CbetRiverSizingCount = g.Count(x => x.F.CbetRiverPotFraction != null),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => ((TournamentPhase)r.PhaseKey, new HeroStatCounts(
                r.Hands, r.PreflopDecisions, r.Vpip, r.Pfr,
                r.RfiOpportunities, r.Rfi, r.Limp,
                r.StealOpportunities, r.Steal,
                r.ThreeBetOpportunities, r.ThreeBet,
                r.FoldToThreeBetOpportunities, r.FoldToThreeBet,
                r.SawFlop, r.CbetFlopOpportunities, r.CbetFlop,
                r.WentToShowdown, r.WonAtShowdown, r.NetBigBlinds,
                r.FoldToCbetFlopOpportunities, r.FoldToCbetFlop, r.RaiseCbetFlop,
                r.CbetTurnOpportunities, r.CbetTurn,
                r.CheckRaiseFlopOpportunities, r.CheckRaiseFlop,
                r.WonWhenSawFlop, r.PostflopAggressive, r.PostflopDecisions,
                r.FoldToCbetTurnOpportunities, r.FoldToCbetTurn,
                r.DonkBetFlopOpportunities, r.DonkBetFlop,
                r.ProbeBetTurnOpportunities, r.ProbeBetTurn,
                r.SqueezeOpportunities, r.Squeeze,
                r.CbetFlopSizingSum, r.CbetFlopSizingCount,
                r.CbetTurnSizingSum, r.CbetTurnSizingCount,
                r.AllInAdjustedNetBigBlinds,
                r.CbetRiverOpportunities, r.CbetRiver,
                r.FoldToCbetRiverOpportunities, r.FoldToCbetRiver,
                r.CbetRiverSizingSum, r.CbetRiverSizingCount)))
            .ToList();
    }

    public Task<FormatCounts> CountByFormatAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken)
    {
        return Cached(nameof(CountByFormatAsync), userId, factsVersion, filter, async db =>
        {
            var counts = await Filtered(db, userId, filter with { Format = null }, factsVersion)
                .GroupBy(x => x.MaxSeats <= 2 ? 0 : x.MaxSeats <= 4 ? 1 : x.MaxSeats <= 6 ? 2 : 3)
                .Select(g => new { Bucket = g.Key, Hands = g.Count() })
                .ToListAsync(cancellationToken);
            return new FormatCounts(
                counts.Where(c => c.Bucket == 0).Sum(c => c.Hands),
                counts.Where(c => c.Bucket == 1).Sum(c => c.Hands),
                counts.Where(c => c.Bucket == 2).Sum(c => c.Hands),
                counts.Where(c => c.Bucket == 3).Sum(c => c.Hands));
        });
    }

    public Task<StatisticsSample> CountTournamentsAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountTournamentsAsync), userId, factsVersion, filter, async db =>
        {
            var tournaments = await Filtered(db, userId, filter, factsVersion, includeCoverage: true)
                .Where(x => x.TournamentId != null)
                .Select(x => new { TournamentId = x.TournamentId!.Value, x.Complete })
                .Distinct()
                .ToListAsync(cancellationToken);
            return new StatisticsSample(tournaments.Count, tournaments.Count(t => t.Complete));
        });
    }

    /// <summary>One query grouped by position, table size and exact holding: a few thousand rows at most.</summary>
    public Task<IReadOnlyList<OpeningHoldingCount>> CountOpeningsAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountOpeningsAsync), userId, factsVersion, filter, async db =>
        {
            var rows = await Filtered(db, userId, filter, factsVersion)
                .Where(x => x.F.RfiOpportunity && x.F.Position != null && x.HeroCards != null)
                .GroupBy(x => new { x.F.Position, x.MaxSeats, x.F.PlayersDealt, x.HeroCards })
                .Select(g => new
                {
                    g.Key.Position,
                    g.Key.MaxSeats,
                    g.Key.PlayersDealt,
                    g.Key.HeroCards,
                    Dealt = g.Count(),
                    Opens = g.Count(x => x.F.Rfi),
                    Limps = g.Count(x => x.F.Limp),
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<OpeningHoldingCount> result = rows
                .Select(r => new OpeningHoldingCount(r.Position!.Value, r.MaxSeats, r.PlayersDealt, r.HeroCards!, r.Dealt, r.Opens, r.Limps))
                .ToList();
            return result;
        });
    }

    public Task<IReadOnlyList<DefenceHoldingCount>> CountDefencesAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountDefencesAsync), userId, factsVersion, filter, async db =>
        {
            var rows = await Filtered(db, userId, filter, factsVersion)
                .Where(x => x.F.FacingOpenFrom != null && x.F.Position != null && x.HeroCards != null)
                .GroupBy(x => new { x.F.Position, x.F.FacingOpenFrom, x.MaxSeats, x.F.PlayersDealt, x.HeroCards })
                .Select(g => new
                {
                    g.Key.Position,
                    g.Key.FacingOpenFrom,
                    g.Key.MaxSeats,
                    g.Key.PlayersDealt,
                    g.Key.HeroCards,
                    Dealt = g.Count(),
                    Calls = g.Count(x => x.F.FacingOpenCall),
                    ThreeBets = g.Count(x => x.F.FacingOpenThreeBet),
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<DefenceHoldingCount> result = rows
                .Select(r => new DefenceHoldingCount(r.Position!.Value, r.FacingOpenFrom!.Value, r.MaxSeats, r.PlayersDealt, r.HeroCards!, r.Dealt, r.Calls, r.ThreeBets))
                .ToList();
            return result;
        });
    }

    public Task<IReadOnlyList<DefencePairCount>> CountDefencePairsAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountDefencePairsAsync), userId, factsVersion, filter, async db =>
        {
            var rows = await Filtered(db, userId, filter, factsVersion)
                .Where(x => x.F.FacingOpenFrom != null && x.F.Position != null)
                .GroupBy(x => new { x.F.Position, x.F.FacingOpenFrom, x.MaxSeats, x.F.PlayersDealt })
                .Select(g => new
                {
                    g.Key.Position,
                    g.Key.FacingOpenFrom,
                    g.Key.MaxSeats,
                    g.Key.PlayersDealt,
                    Dealt = g.Count(),
                    Calls = g.Count(x => x.F.FacingOpenCall),
                    ThreeBets = g.Count(x => x.F.FacingOpenThreeBet),
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<DefencePairCount> result = rows
                .Select(r => new DefencePairCount(r.Position!.Value, r.FacingOpenFrom!.Value, r.MaxSeats, r.PlayersDealt, r.Dealt, r.Calls, r.ThreeBets))
                .ToList();
            return result;
        });
    }

    public Task<IReadOnlyList<VsThreeBetHoldingCount>> CountVsThreeBetsAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountVsThreeBetsAsync), userId, factsVersion, filter, async db =>
        {
            var rows = await Filtered(db, userId, filter, factsVersion)
                .Where(x => x.F.FacingThreeBetFrom != null && x.F.Position != null && x.HeroCards != null)
                .GroupBy(x => new { x.F.Position, x.F.FacingThreeBetFrom, x.MaxSeats, x.F.PlayersDealt, x.HeroCards })
                .Select(g => new
                {
                    g.Key.Position,
                    g.Key.FacingThreeBetFrom,
                    g.Key.MaxSeats,
                    g.Key.PlayersDealt,
                    g.Key.HeroCards,
                    Dealt = g.Count(),
                    Calls = g.Count(x => x.F.CallThreeBet),
                    FourBets = g.Count(x => x.F.FourBet),
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<VsThreeBetHoldingCount> result = rows
                .Select(r => new VsThreeBetHoldingCount(r.Position!.Value, r.FacingThreeBetFrom!.Value, r.MaxSeats, r.PlayersDealt, r.HeroCards!, r.Dealt, r.Calls, r.FourBets))
                .ToList();
            return result;
        });
    }

    public Task<IReadOnlyList<VsThreeBetPairCount>> CountVsThreeBetPairsAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken)
    {
        return Cached(nameof(CountVsThreeBetPairsAsync), userId, factsVersion, filter, async db =>
        {
            var rows = await Filtered(db, userId, filter, factsVersion)
                .Where(x => x.F.FacingThreeBetFrom != null && x.F.Position != null)
                .GroupBy(x => new { x.F.Position, x.F.FacingThreeBetFrom, x.MaxSeats, x.F.PlayersDealt })
                .Select(g => new
                {
                    g.Key.Position,
                    g.Key.FacingThreeBetFrom,
                    g.Key.MaxSeats,
                    g.Key.PlayersDealt,
                    Dealt = g.Count(),
                    Calls = g.Count(x => x.F.CallThreeBet),
                    FourBets = g.Count(x => x.F.FourBet),
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<VsThreeBetPairCount> result = rows
                .Select(r => new VsThreeBetPairCount(r.Position!.Value, r.FacingThreeBetFrom!.Value, r.MaxSeats, r.PlayersDealt, r.Dealt, r.Calls, r.FourBets))
                .ToList();
            return result;
        });
    }

    /// <summary>The hero's opens and 3-bets against a single open: a few columns per raise, a sixth of the hands at most.</summary>
    public async Task<IReadOnlyList<PlayedRaiseRow>> ListRaisesAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        return await Filtered(db, userId, filter, factsVersion)
            .Where(x => x.F.Position != null && (x.F.OpenToBigBlinds != null || x.F.ThreeBetToBigBlinds != null))
            .Select(x => new PlayedRaiseRow(
                x.F.HandId,
                x.StartedAt,
                x.F.Position!.Value,
                x.F.PlayersDealt,
                x.F.StackInBigBlinds,
                x.F.OpenToBigBlinds,
                x.F.OpenAllIn,
                x.F.FacingOpenFrom,
                x.F.FacingOpenToBigBlinds,
                x.F.FacingOpenEffectiveStack,
                x.F.ThreeBetToBigBlinds,
                x.F.ThreeBetAllIn,
                x.HeroCards))
            .ToListAsync(cancellationToken);
    }

    /// <summary>The hero's raise-first-in spots with known cards: a fifth of the hands at most, read whole.</summary>
    public async Task<IReadOnlyList<RealOpeningRow>> ListOpeningSpotsAsync(Guid userId, TableFormat format, DateTimeOffset since, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        return await Filtered(db, userId, new StatisticsFilter(since, null, null, null, Format: format), factsVersion)
            .Where(x => x.F.RfiOpportunity && x.F.Position != null && x.HeroCards != null)
            .Select(x => new RealOpeningRow(
                x.F.HandId,
                x.StartedAt,
                x.F.Position!.Value,
                x.F.PlayersDealt,
                x.F.StackInBigBlinds,
                x.HeroCards!,
                x.F.Rfi,
                x.F.Limp))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Real c-bet spots: hero was the preflop raiser in a heads-up pot on the flop.
    /// Reads the hand details (JSONB) to extract board cards and caller position.
    /// </summary>
    public async Task<IReadOnlyList<RealCbetRow>> ListCbetSpotsAsync(
        Guid userId, TableFormat format, DateTimeOffset since, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var baseQuery = Filtered(db, userId, new StatisticsFilter(since, null, null, null, Format: format), factsVersion)
            .Where(x => x.F.CbetFlopOpportunity && x.F.Position != null && x.HeroCards != null);

        var rows = await (
            from fh in baseQuery
            join h in db.Set<HandRecord>().AsNoTracking() on fh.F.HandId equals h.Id
            select new
            {
                fh.F.HandId,
                fh.StartedAt,
                fh.F.Position,
                fh.F.StackInBigBlinds,
                fh.HeroCards,
                fh.F.CbetFlop,
                h.Details,
                h.ButtonSeat,
                h.BigBlind,
                fh.MaxSeats,
            }
        ).ToListAsync(cancellationToken);

        var result = new List<RealCbetRow>();
        foreach (var row in rows)
        {
            if (ExtractPostflopContext(row.Details, row.ButtonSeat, row.BigBlind, row.MaxSeats) is not var (callerPosition, board, tableFormat))
            {
                continue;
            }

            result.Add(new RealCbetRow(
                row.HandId,
                row.StartedAt,
                tableFormat,
                row.Position!.Value,
                callerPosition,
                row.StackInBigBlinds,
                row.HeroCards!,
                board,
                row.CbetFlop));
        }

        return result;
    }

    /// <summary>
    /// Real barrel spots: hero c-bet the flop and had a turn or river barrel opportunity.
    /// Returns one row per barrel opportunity (turn and river are separate rows for the same hand).
    /// </summary>
    public async Task<IReadOnlyList<RealBarrelRow>> ListBarrelSpotsAsync(
        Guid userId, TableFormat format, DateTimeOffset since, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var baseQuery = Filtered(db, userId, new StatisticsFilter(since, null, null, null, Format: format), factsVersion)
            .Where(x => (x.F.CbetTurnOpportunity || x.F.CbetRiverOpportunity) && x.F.Position != null && x.HeroCards != null);

        var rows = await (
            from fh in baseQuery
            join h in db.Set<HandRecord>().AsNoTracking() on fh.F.HandId equals h.Id
            select new
            {
                fh.F.HandId,
                fh.StartedAt,
                fh.F.Position,
                fh.F.StackInBigBlinds,
                fh.HeroCards,
                fh.F.CbetTurnOpportunity,
                fh.F.CbetTurn,
                fh.F.CbetRiverOpportunity,
                fh.F.CbetRiver,
                h.Details,
                h.ButtonSeat,
                h.BigBlind,
                fh.MaxSeats,
            }
        ).ToListAsync(cancellationToken);

        var result = new List<RealBarrelRow>();
        foreach (var row in rows)
        {
            if (ExtractPostflopContext(row.Details, row.ButtonSeat, row.BigBlind, row.MaxSeats) is not var (callerPosition, board, tableFormat))
            {
                continue;
            }

            if (row.CbetTurnOpportunity && board.Count >= 4)
            {
                result.Add(new RealBarrelRow(
                    row.HandId, row.StartedAt, tableFormat, row.Position!.Value, callerPosition,
                    row.StackInBigBlinds, row.HeroCards!, board, PostflopStreet.Turn, row.CbetTurn));
            }

            if (row.CbetRiverOpportunity && board.Count >= 5)
            {
                result.Add(new RealBarrelRow(
                    row.HandId, row.StartedAt, tableFormat, row.Position!.Value, callerPosition,
                    row.StackInBigBlinds, row.HeroCards!, board, PostflopStreet.River, row.CbetRiver));
            }
        }

        return result;
    }

    /// <summary>
    /// Parse the hand details JSONB, find the caller in a heads-up pot on the flop, resolve their position.
    /// Returns null when the hand is not a clean heads-up-on-flop c-bet scenario.
    /// </summary>
    private static (PokerPosition CallerPosition, IReadOnlyList<string> Board, TableFormat Format)? ExtractPostflopContext(
        string details, int buttonSeat, long bigBlind, int maxSeats)
    {
        var document = Import.HandDetailsDocument.FromJson(details);
        if (document is null || document.HeroName is null)
        {
            return null;
        }

        // Determine who saw the flop: dealt players minus preflop folds.
        var dealt = document.Actions.Select(a => a.Player).ToHashSet(StringComparer.Ordinal);
        var foldedPreflop = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in document.Actions)
        {
            if (action.Street != Street.Preflop)
            {
                break;
            }

            if (action.Type == HandHistories.ParsedActionType.Fold)
            {
                foldedPreflop.Add(action.Player);
            }
        }

        var sawFlop = dealt.Where(p => !foldedPreflop.Contains(p)).ToList();

        // Only heads-up on the flop: the drill reference is for single-caller scenarios.
        if (sawFlop.Count != 2)
        {
            return null;
        }

        var hero = document.HeroName;
        var caller = sawFlop.FirstOrDefault(p => !string.Equals(p, hero, StringComparison.Ordinal));
        if (caller is null)
        {
            return null;
        }

        // Resolve the caller's position using the same logic as HandAnalyzer.
        var analysis = HandFactsStore.ToAnalysis(buttonSeat, bigBlind, details);
        var positions = PositionResolver.Resolve(analysis);
        if (!positions.TryGetValue(caller, out var callerPosition))
        {
            return null;
        }

        return (callerPosition, document.Board, TableFormats.Of(maxSeats));
    }

    /// <summary>Only rows with an all-in figure: a few per hundred hands, read whole.</summary>
    public async Task<IReadOnlyList<AllInHand>> ListAllInsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        return await Filtered(db, userId, filter, factsVersion)
            .Where(x => x.F.AllInExpectedNetChips != null && x.F.AllInEquity != null)
            .OrderBy(x => x.StartedAt)
            .Select(x => new AllInHand(
                x.F.HandId,
                x.TournamentId,
                x.StartedAt,
                x.BigBlind,
                x.HeroCards,
                x.F.AllInEquity!.Value,
                x.F.AllInExpectedNetChips!.Value,
                x.F.NetChips))
            .ToListAsync(cancellationToken);
    }

    /// <summary>The user's analyzed hands within the filter, with whether their tournament's history is complete.</summary>
    private static IQueryable<FilteredHand> Filtered(PokerCoachDbContext db, Guid userId, StatisticsFilter filter, int factsVersion,
        bool includeCoverage = false)
    {
        var gameType = filter.GameType ?? GameType.Tournament;
        bool needsCoverage = includeCoverage || filter.CompleteHistoryOnly;

        IQueryable<FilteredHand> query;
        var accountIds = db.Set<PokerAccountRecord>()
            .Where(a => a.UserId == userId && a.ConfirmedAt != null)
            .Where(a => filter.Room == null || a.Room == filter.Room)
            .Select(a => a.Id);

        if (needsCoverage)
        {
            query =
                from f in db.Set<HandHeroFactsRecord>().AsNoTracking()
                join a in db.Set<PokerAccountRecord>() on f.PokerAccountId equals a.Id
                join c in db.Set<TournamentCoverageRecord>() on f.TournamentId equals c.TournamentId into coverage
                from c in coverage.DefaultIfEmpty()
                where accountIds.Contains(f.PokerAccountId) && f.FactsVersion == factsVersion
                      && f.GameType == gameType
                select new FilteredHand
                {
                    F = f,
                    StartedAt = f.StartedAt,
                    TournamentId = f.TournamentId,
                    HeroCards = f.HeroCards,
                    MaxSeats = f.MaxSeats,
                    BigBlind = f.BigBlind,
                    Level = f.Level,
                    Complete = c != null && c.CoverageVersion == TournamentCoverage.Version && c.Status == CoverageStatus.Complete,
                    Room = a.Room,
                };
        }
        else
        {
            query =
                from f in db.Set<HandHeroFactsRecord>().AsNoTracking()
                join a in db.Set<PokerAccountRecord>() on f.PokerAccountId equals a.Id
                where accountIds.Contains(f.PokerAccountId) && f.FactsVersion == factsVersion
                      && f.GameType == gameType
                select new FilteredHand
                {
                    F = f,
                    StartedAt = f.StartedAt,
                    TournamentId = f.TournamentId,
                    HeroCards = f.HeroCards,
                    MaxSeats = f.MaxSeats,
                    BigBlind = f.BigBlind,
                    Level = f.Level,
                    Complete = false,
                    Room = a.Room,
                };
        }

        if (filter.From is { } from)
        {
            query = query.Where(x => x.StartedAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(x => x.StartedAt < to);
        }

        if (filter.MinStackBigBlinds is { } min)
        {
            query = query.Where(x => x.F.StackInBigBlinds >= min);
        }

        if (filter.MaxStackBigBlinds is { } max)
        {
            query = query.Where(x => x.F.StackInBigBlinds < max);
        }

        if (filter.Phase is { } phase)
        {
            var (firstLevel, lastLevel) = TournamentPhases.Levels(phase);
            query = lastLevel is { } top
                ? query.Where(x => x.Level >= firstLevel && x.Level <= top)
                : query.Where(x => x.Level >= firstLevel);
        }

        if (filter.CompleteHistoryOnly)
        {
            query = query.Where(x => x.Complete);
        }

        // Same thresholds as TableFormats.Of, written out so they translate to SQL.
        query = filter.Format switch
        {
            TableFormat.HeadsUp => query.Where(x => x.MaxSeats <= 2),
            TableFormat.SuperShortHanded => query.Where(x => x.MaxSeats > 2 && x.MaxSeats <= 4),
            TableFormat.SixMax => query.Where(x => x.MaxSeats > 4 && x.MaxSeats <= 6),
            TableFormat.FullRing => query.Where(x => x.MaxSeats > 6),
            _ => query,
        };

        if (filter.SubFormat is { } subFormat)
        {
            query = query.Join(
                db.Set<TournamentRecord>().Where(t => t.SubFormat == subFormat),
                x => x.TournamentId,
                t => (Guid?)t.Id,
                (x, _) => x);
        }

        return query;
    }

    public async Task<IReadOnlyList<CashHandRow>> ListCashHandsAsync(
        Guid userId, DateTimeOffset? from, DateTimeOffset? to, int factsVersion, CancellationToken cancellationToken, PokerRoom? room = null)
    {
        await using var db = dbFactory.CreateDbContext();
        var filter = new StatisticsFilter(from, to, null, null, GameType: GameType.CashGame, Room: room);
        return await Filtered(db, userId, filter, factsVersion)
            .Select(x => new CashHandRow(x.StartedAt, x.BigBlind, x.F.NetBigBlinds, x.F.AllInExpectedNetChips, x.Room))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CashHandSummary>> ListCashHandSummariesAsync(
        Guid userId, DateTimeOffset from, DateTimeOffset to, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var filter = new StatisticsFilter(from, to, null, null, GameType: GameType.CashGame);
        return await Filtered(db, userId, filter, factsVersion)
            .Select(x => new CashHandSummary(x.F.HandId, x.StartedAt, x.BigBlind, x.MaxSeats, x.F.NetBigBlinds, x.F.StackInBigBlinds, x.F.Position, x.HeroCards, x.F.AllInExpectedNetChips, x.Room))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CashHandSummary>> ListSessionHandsAsync(
        Guid userId, DateTimeOffset? from, DateTimeOffset? to, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var filter = new StatisticsFilter(from, to, null, null, GameType: GameType.CashGame);
        return await Filtered(db, userId, filter, factsVersion)
            .OrderBy(x => x.StartedAt)
            .Select(x => new CashHandSummary(x.F.HandId, x.StartedAt, x.BigBlind, x.MaxSeats, x.F.NetBigBlinds, x.F.StackInBigBlinds, x.F.Position, x.HeroCards, x.F.AllInExpectedNetChips, x.Room))
            .ToListAsync(cancellationToken);
    }

    public async Task<HeroStatCounts> GetCashSessionStatsAsync(
        Guid userId, DateTimeOffset from, DateTimeOffset to, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var filter = new StatisticsFilter(from, to, null, null, GameType: GameType.CashGame);
        var row = await Filtered(db, userId, filter, factsVersion)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Hands = g.Count(),
                PreflopDecisions = g.Count(x => x.F.HadPreflopDecision),
                Vpip = g.Count(x => x.F.Vpip),
                Pfr = g.Count(x => x.F.Pfr),
                RfiOpportunities = g.Count(x => x.F.RfiOpportunity),
                Rfi = g.Count(x => x.F.Rfi),
                Limp = g.Count(x => x.F.Limp),
                StealOpportunities = g.Count(x => x.F.StealOpportunity),
                Steal = g.Count(x => x.F.Steal),
                ThreeBetOpportunities = g.Count(x => x.F.ThreeBetOpportunity),
                ThreeBet = g.Count(x => x.F.ThreeBet),
                FoldToThreeBetOpportunities = g.Count(x => x.F.FoldToThreeBetOpportunity),
                FoldToThreeBet = g.Count(x => x.F.FoldToThreeBet),
                SawFlop = g.Count(x => x.F.SawFlop),
                CbetFlopOpportunities = g.Count(x => x.F.CbetFlopOpportunity),
                CbetFlop = g.Count(x => x.F.CbetFlop),
                WentToShowdown = g.Count(x => x.F.WentToShowdown),
                WonAtShowdown = g.Count(x => x.F.WonAtShowdown),
                NetBigBlinds = g.Sum(x => x.F.NetBigBlinds),
                FoldToCbetFlopOpportunities = g.Count(x => x.F.FoldToCbetFlopOpportunity),
                FoldToCbetFlop = g.Count(x => x.F.FoldToCbetFlop),
                RaiseCbetFlop = g.Count(x => x.F.RaiseCbetFlop),
                CbetTurnOpportunities = g.Count(x => x.F.CbetTurnOpportunity),
                CbetTurn = g.Count(x => x.F.CbetTurn),
                CheckRaiseFlopOpportunities = g.Count(x => x.F.CheckRaiseFlopOpportunity),
                CheckRaiseFlop = g.Count(x => x.F.CheckRaiseFlop),
                WonWhenSawFlop = g.Count(x => x.F.WonWhenSawFlop),
                PostflopAggressive = g.Sum(x => x.F.PostflopAggressive),
                PostflopDecisions = g.Sum(x => x.F.PostflopDecisions),
                FoldToCbetTurnOpportunities = g.Count(x => x.F.FoldToCbetTurnOpportunity),
                FoldToCbetTurn = g.Count(x => x.F.FoldToCbetTurn),
                DonkBetFlopOpportunities = g.Count(x => x.F.DonkBetFlopOpportunity),
                DonkBetFlop = g.Count(x => x.F.DonkBetFlop),
                ProbeBetTurnOpportunities = g.Count(x => x.F.ProbeBetTurnOpportunity),
                ProbeBetTurn = g.Count(x => x.F.ProbeBetTurn),
                SqueezeOpportunities = g.Count(x => x.F.SqueezeOpportunity),
                Squeeze = g.Count(x => x.F.Squeeze),
                CbetFlopSizingSum = g.Sum(x => x.F.CbetFlopPotFraction ?? 0m),
                CbetFlopSizingCount = g.Count(x => x.F.CbetFlopPotFraction != null),
                CbetTurnSizingSum = g.Sum(x => x.F.CbetTurnPotFraction ?? 0m),
                CbetTurnSizingCount = g.Count(x => x.F.CbetTurnPotFraction != null),
                AllInAdjustedNetBigBlinds = g.Sum(x => x.F.AllInExpectedNetChips != null && x.F.BigBlind > 0
                    ? (decimal)x.F.AllInExpectedNetChips.Value / x.F.BigBlind
                    : x.F.NetBigBlinds),
                CbetRiverOpportunities = g.Count(x => x.F.CbetRiverOpportunity),
                CbetRiver = g.Count(x => x.F.CbetRiver),
                FoldToCbetRiverOpportunities = g.Count(x => x.F.FoldToCbetRiverOpportunity),
                FoldToCbetRiver = g.Count(x => x.F.FoldToCbetRiver),
                CbetRiverSizingSum = g.Sum(x => x.F.CbetRiverPotFraction ?? 0m),
                CbetRiverSizingCount = g.Count(x => x.F.CbetRiverPotFraction != null),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null) return HeroStatCounts.Zero;
        return new HeroStatCounts(
            row.Hands, row.PreflopDecisions, row.Vpip, row.Pfr,
            row.RfiOpportunities, row.Rfi, row.Limp,
            row.StealOpportunities, row.Steal,
            row.ThreeBetOpportunities, row.ThreeBet,
            row.FoldToThreeBetOpportunities, row.FoldToThreeBet,
            row.SawFlop, row.CbetFlopOpportunities, row.CbetFlop,
            row.WentToShowdown, row.WonAtShowdown, row.NetBigBlinds,
            row.FoldToCbetFlopOpportunities, row.FoldToCbetFlop, row.RaiseCbetFlop,
            row.CbetTurnOpportunities, row.CbetTurn,
            row.CheckRaiseFlopOpportunities, row.CheckRaiseFlop,
            row.WonWhenSawFlop, row.PostflopAggressive, row.PostflopDecisions,
            row.FoldToCbetTurnOpportunities, row.FoldToCbetTurn,
            row.DonkBetFlopOpportunities, row.DonkBetFlop,
            row.ProbeBetTurnOpportunities, row.ProbeBetTurn,
            row.SqueezeOpportunities, row.Squeeze,
            row.CbetFlopSizingSum, row.CbetFlopSizingCount,
            row.CbetTurnSizingSum, row.CbetTurnSizingCount,
            row.AllInAdjustedNetBigBlinds,
            row.CbetRiverOpportunities, row.CbetRiver,
            row.FoldToCbetRiverOpportunities, row.FoldToCbetRiver,
            row.CbetRiverSizingSum, row.CbetRiverSizingCount);
    }

    public async Task<int> CountPendingCashAsync(Guid userId, int factsVersion, CancellationToken cancellationToken)
    {
        SharedCache ??= cache;
        var gen = cache.TryGetValue($"stats:gen:{userId}", out long g) ? g : 0L;
        var key = $"stats:{userId}:{factsVersion}:{gen}:CountPendingCashAsync";
        if (cache.TryGetValue(key, out object? cached))
            return (int)cached!;

        await using var db = dbFactory.CreateDbContext();
        // NOT EXISTS generates an anti-semi-join: much faster than LEFT JOIN + IS NULL on large tables.
        var result = await db.Set<HandRecord>()
            .Where(h => db.Set<PokerAccountRecord>().Any(a => a.Id == h.PokerAccountId && a.UserId == userId && a.ConfirmedAt != null)
                         && h.GameType == GameType.CashGame
                         && !db.Set<HandHeroFactsRecord>().Any(f => f.HandId == h.Id && f.FactsVersion == factsVersion))
            .CountAsync(cancellationToken);
        cache.Set(key, (object)result, CacheDuration);
        return result;
    }

    public async Task<IReadOnlyList<HeroHandFacts>> GetSessionFactsAsync(
        Guid userId, DateTimeOffset from, DateTimeOffset to, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var filter = new StatisticsFilter(from, to, null, null, GameType: GameType.CashGame);
        var records = await Filtered(db, userId, filter, factsVersion)
            .OrderBy(x => x.StartedAt)
            .Select(x => x.F)
            .ToListAsync(cancellationToken);
        return records.Select(r => r.ToDomain()).ToList();
    }

    public async Task<HeroStatCounts> GetOverallCashStatsAsync(
        Guid userId, int factsVersion, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.CreateDbContext();
        var filter = new StatisticsFilter(null, null, null, null, GameType: GameType.CashGame);
        var row = await Filtered(db, userId, filter, factsVersion)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Hands = g.Count(),
                PreflopDecisions = g.Count(x => x.F.HadPreflopDecision),
                Vpip = g.Count(x => x.F.Vpip),
                Pfr = g.Count(x => x.F.Pfr),
                RfiOpportunities = g.Count(x => x.F.RfiOpportunity),
                Rfi = g.Count(x => x.F.Rfi),
                Limp = g.Count(x => x.F.Limp),
                StealOpportunities = g.Count(x => x.F.StealOpportunity),
                Steal = g.Count(x => x.F.Steal),
                ThreeBetOpportunities = g.Count(x => x.F.ThreeBetOpportunity),
                ThreeBet = g.Count(x => x.F.ThreeBet),
                FoldToThreeBetOpportunities = g.Count(x => x.F.FoldToThreeBetOpportunity),
                FoldToThreeBet = g.Count(x => x.F.FoldToThreeBet),
                SawFlop = g.Count(x => x.F.SawFlop),
                CbetFlopOpportunities = g.Count(x => x.F.CbetFlopOpportunity),
                CbetFlop = g.Count(x => x.F.CbetFlop),
                WentToShowdown = g.Count(x => x.F.WentToShowdown),
                WonAtShowdown = g.Count(x => x.F.WonAtShowdown),
                NetBigBlinds = g.Sum(x => x.F.NetBigBlinds),
                FoldToCbetFlopOpportunities = g.Count(x => x.F.FoldToCbetFlopOpportunity),
                FoldToCbetFlop = g.Count(x => x.F.FoldToCbetFlop),
                RaiseCbetFlop = g.Count(x => x.F.RaiseCbetFlop),
                CbetTurnOpportunities = g.Count(x => x.F.CbetTurnOpportunity),
                CbetTurn = g.Count(x => x.F.CbetTurn),
                CheckRaiseFlopOpportunities = g.Count(x => x.F.CheckRaiseFlopOpportunity),
                CheckRaiseFlop = g.Count(x => x.F.CheckRaiseFlop),
                WonWhenSawFlop = g.Count(x => x.F.WonWhenSawFlop),
                PostflopAggressive = g.Sum(x => x.F.PostflopAggressive),
                PostflopDecisions = g.Sum(x => x.F.PostflopDecisions),
                FoldToCbetTurnOpportunities = g.Count(x => x.F.FoldToCbetTurnOpportunity),
                FoldToCbetTurn = g.Count(x => x.F.FoldToCbetTurn),
                DonkBetFlopOpportunities = g.Count(x => x.F.DonkBetFlopOpportunity),
                DonkBetFlop = g.Count(x => x.F.DonkBetFlop),
                ProbeBetTurnOpportunities = g.Count(x => x.F.ProbeBetTurnOpportunity),
                ProbeBetTurn = g.Count(x => x.F.ProbeBetTurn),
                SqueezeOpportunities = g.Count(x => x.F.SqueezeOpportunity),
                Squeeze = g.Count(x => x.F.Squeeze),
                CbetFlopSizingSum = g.Sum(x => x.F.CbetFlopPotFraction ?? 0m),
                CbetFlopSizingCount = g.Count(x => x.F.CbetFlopPotFraction != null),
                CbetTurnSizingSum = g.Sum(x => x.F.CbetTurnPotFraction ?? 0m),
                CbetTurnSizingCount = g.Count(x => x.F.CbetTurnPotFraction != null),
                AllInAdjustedNetBigBlinds = g.Sum(x => x.F.AllInExpectedNetChips != null && x.F.BigBlind > 0
                    ? (decimal)x.F.AllInExpectedNetChips.Value / x.F.BigBlind
                    : x.F.NetBigBlinds),
                CbetRiverOpportunities = g.Count(x => x.F.CbetRiverOpportunity),
                CbetRiver = g.Count(x => x.F.CbetRiver),
                FoldToCbetRiverOpportunities = g.Count(x => x.F.FoldToCbetRiverOpportunity),
                FoldToCbetRiver = g.Count(x => x.F.FoldToCbetRiver),
                CbetRiverSizingSum = g.Sum(x => x.F.CbetRiverPotFraction ?? 0m),
                CbetRiverSizingCount = g.Count(x => x.F.CbetRiverPotFraction != null),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null) return HeroStatCounts.Zero;
        return new HeroStatCounts(
            row.Hands, row.PreflopDecisions, row.Vpip, row.Pfr,
            row.RfiOpportunities, row.Rfi, row.Limp,
            row.StealOpportunities, row.Steal,
            row.ThreeBetOpportunities, row.ThreeBet,
            row.FoldToThreeBetOpportunities, row.FoldToThreeBet,
            row.SawFlop, row.CbetFlopOpportunities, row.CbetFlop,
            row.WentToShowdown, row.WonAtShowdown, row.NetBigBlinds,
            row.FoldToCbetFlopOpportunities, row.FoldToCbetFlop, row.RaiseCbetFlop,
            row.CbetTurnOpportunities, row.CbetTurn,
            row.CheckRaiseFlopOpportunities, row.CheckRaiseFlop,
            row.WonWhenSawFlop, row.PostflopAggressive, row.PostflopDecisions,
            row.FoldToCbetTurnOpportunities, row.FoldToCbetTurn,
            row.DonkBetFlopOpportunities, row.DonkBetFlop,
            row.ProbeBetTurnOpportunities, row.ProbeBetTurn,
            row.SqueezeOpportunities, row.Squeeze,
            row.CbetFlopSizingSum, row.CbetFlopSizingCount,
            row.CbetTurnSizingSum, row.CbetTurnSizingCount,
            row.AllInAdjustedNetBigBlinds,
            row.CbetRiverOpportunities, row.CbetRiver,
            row.FoldToCbetRiverOpportunities, row.FoldToCbetRiver,
            row.CbetRiverSizingSum, row.CbetRiverSizingCount);
    }

    public async Task<int> CountPendingAsync(Guid userId, int factsVersion, CancellationToken cancellationToken)
    {
        SharedCache ??= cache;
        var gen = cache.TryGetValue($"stats:gen:{userId}", out long g) ? g : 0L;
        var key = $"stats:{userId}:{factsVersion}:{gen}:CountPendingAsync";
        if (cache.TryGetValue(key, out object? cached))
            return (int)cached!;

        await using var db = dbFactory.CreateDbContext();
        // NOT EXISTS generates an anti-semi-join: much faster than LEFT JOIN + IS NULL on large tables.
        var result = await db.Set<HandRecord>()
            .Where(h => db.Set<PokerAccountRecord>().Any(a => a.Id == h.PokerAccountId && a.UserId == userId && a.ConfirmedAt != null)
                         && !db.Set<HandHeroFactsRecord>().Any(f => f.HandId == h.Id && f.FactsVersion == factsVersion))
            .CountAsync(cancellationToken);
        cache.Set(key, (object)result, CacheDuration);
        return result;
    }

    public Task<IReadOnlyList<PokerRoom>> ListRoomsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken) =>
        Cached(nameof(ListRoomsAsync), userId, factsVersion, filter, async db =>
        {
            IReadOnlyList<PokerRoom> result = await Filtered(db, userId, filter with { Room = null }, factsVersion)
                .Select(x => x.Room)
                .Distinct()
                .OrderBy(r => r)
                .ToListAsync(cancellationToken);
            return result;
        });

    public async Task<IReadOnlyList<SpinHandSummary>> ListSpinHandSummariesAsync(
        Guid userId, IReadOnlyList<Guid> tournamentIds, int factsVersion, CancellationToken cancellationToken)
    {
        if (tournamentIds.Count == 0)
        {
            return [];
        }

        await using var db = dbFactory.CreateDbContext();
        var accountIds = db.Set<PokerAccountRecord>()
            .Where(a => a.UserId == userId && a.ConfirmedAt != null)
            .Select(a => a.Id);

        return await (
            from f in db.Set<HandHeroFactsRecord>().AsNoTracking()
            where accountIds.Contains(f.PokerAccountId)
                  && f.FactsVersion == factsVersion
                  && f.GameType == GameType.Tournament
                  && f.TournamentId != null
                  && tournamentIds.Contains(f.TournamentId!.Value)
            select new SpinHandSummary(f.HandId, f.TournamentId!.Value, f.StartedAt, f.Position, f.HeroCards, f.StackInBigBlinds, f.NetBigBlinds)
        ).ToListAsync(cancellationToken);
    }

    private sealed class FilteredHand
    {
        public required HandHeroFactsRecord F { get; init; }

        public DateTimeOffset StartedAt { get; init; }

        public Guid? TournamentId { get; init; }

        public string? HeroCards { get; init; }

        public int MaxSeats { get; init; }

        public long BigBlind { get; init; }

        public int Level { get; init; }

        public bool Complete { get; init; }

        public PokerRoom Room { get; init; }
    }
}
