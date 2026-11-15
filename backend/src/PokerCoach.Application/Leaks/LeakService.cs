using PokerCoach.Application.Statistics;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Leaks;

/// <param name="Format">The table format analysed: references by position differ between 6-max and full ring.</param>
/// <param name="HandsByFormat">Hands per format (15+ BB): lets the page offer the other one.</param>
/// <param name="Hands">Hands the detection looked at (15+ big blinds, that format).</param>
/// <param name="PendingHands">Hands still being analyzed: the result may change once they are.</param>
/// <param name="IcmContext">ICM pressure context for the analysed format; null when ICM is not applicable.</param>
/// <param name="Trends">Parallel list matching <see cref="Report"/>.Leaks: trend for each leak, null when insufficient data.</param>
public sealed record LeakAnalysis(
    LeakReport Report,
    int Hands,
    StatisticsSample Sample,
    int PendingHands,
    int ReferenceVersion,
    TableFormat Format,
    FormatCounts HandsByFormat,
    IcmContext? IcmContext = null,
    IReadOnlyList<LeakTrend?>? Trends = null);

/// <summary>
/// Leak detection (ADR-0007): the hero's statistics against reference ranges, with a sample guard, one
/// table format at a time. Position references are written for full-ring seats: a 6-max seat is judged
/// against the full-ring seat at the same distance from the button, and reported under its 6-max name.
/// </summary>
/// <summary>The hero's counts over a period, by reference seat, ready to measure any statistic.</summary>
/// <param name="ByPosition">Keyed by the full-ring reference seat (see <see cref="OpeningSeat.FullRingEquivalent"/>).</param>
public sealed record LeakCounts(TableFormat Format, HeroStatCounts Overall, IReadOnlyDictionary<PokerPosition, HeroStatCounts> ByPosition)
{
    /// <param name="position">The seat as named at <see cref="Format"/>; null for the overall rate.</param>
    public (int Made, int Opportunities) Measure(LeakStat stat, PokerPosition? position)
    {
        var counts = position is { } p
            ? ByPosition.GetValueOrDefault(OpeningSeat.FullRingEquivalent(p, Format), HeroStatCounts.Zero)
            : Overall;
        return LeakDetector.Measure(stat, counts);
    }
}

public interface ILeakService
{
    Task<LeakAnalysis> GetAsync(Guid userId, TableFormat? format, DateTimeOffset? from, DateTimeOffset? to, StakesLevel stakesLevel, CancellationToken cancellationToken, GameType? gameType = null, TournamentSubFormat? subFormat = null, TournamentPhase? phase = null);
    Task<LeakCounts> CountAsync(Guid userId, TableFormat format, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken, GameType? gameType = null, TournamentSubFormat? subFormat = null, TournamentPhase? phase = null);

    /// <summary>Counts grouped by ISO week (Monday), for batch progress measurement over several weeks.</summary>
    Task<IReadOnlyDictionary<DateOnly, LeakCounts>> CountByWeekAsync(Guid userId, TableFormat format, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken, GameType? gameType = null, TournamentSubFormat? subFormat = null);
}

public sealed class LeakService(IStatisticsReadStore store, ReferenceService references) : ILeakService
{
    /// <summary>Counts of one format over a period (15+ BB hands), for measuring statistics outside a full analysis.</summary>
    /// <param name="to">Exclusive upper bound.</param>
    public async Task<LeakCounts> CountAsync(Guid userId, TableFormat format, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken, GameType? gameType = null, TournamentSubFormat? subFormat = null, TournamentPhase? phase = null)
    {
        var filter = new StatisticsFilter(from, to, ReferenceRanges.MinStackBigBlinds, null, Format: format, GameType: gameType, SubFormat: subFormat, Phase: phase);
        var groups = await store.CountByPositionAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var (overall, byPosition) = Aggregate(groups, format);
        return new LeakCounts(format, overall, byPosition);
    }

    /// <param name="format">Null: the format the player plays most.</param>
    /// <param name="to">Exclusive upper bound.</param>
    public async Task<LeakAnalysis> GetAsync(
        Guid userId,
        TableFormat? format,
        DateTimeOffset? from,
        DateTimeOffset? to,
        StakesLevel stakesLevel,
        CancellationToken cancellationToken,
        GameType? gameType = null,
        TournamentSubFormat? subFormat = null,
        TournamentPhase? phase = null)
    {
        var filter = new StatisticsFilter(from, to, ReferenceRanges.MinStackBigBlinds, null, GameType: gameType, SubFormat: subFormat, Phase: phase);
        var formats = await store.CountByFormatAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var shown = format ?? formats.Busiest;
        filter = filter with { Format = shown };

        // Independent queries: run in parallel (each uses its own DbContext).
        var isCash = (gameType ?? GameType.Tournament) == GameType.CashGame;
        var effectiveGameType = isCash ? GameType.CashGame : GameType.Tournament;
        var groupsTask = store.CountByPositionAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var sampleTask = store.CountTournamentsAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var pendingTask = store.CountPendingAsync(userId, HeroHandFacts.Version, cancellationToken);
        var refsTask = references.GetAsync(userId, stakesLevel, effectiveGameType, cancellationToken, shown);

        // Trend: compare recent 30 days vs the rest. Runs in parallel — no extra round-trip.
        var now = to ?? DateTimeOffset.UtcNow;
        var periodStart = from ?? DateTimeOffset.MinValue;
        var periodDays = (now - periodStart).TotalDays;
        var computeTrend = periodDays >= 14;
        Task<IReadOnlyList<(PokerPosition? Position, HeroStatCounts Counts)>> recentTask;
        if (computeTrend)
        {
            var trendCutoff = now.AddDays(-30);
            if (trendCutoff < periodStart)
                trendCutoff = periodStart + (now - periodStart) / 2;
            recentTask = store.CountByPositionAsync(userId, filter with { From = trendCutoff }, HeroHandFacts.Version, cancellationToken);
        }
        else
        {
            recentTask = Task.FromResult<IReadOnlyList<(PokerPosition? Position, HeroStatCounts Counts)>>([]);
        }

        await Task.WhenAll(groupsTask, sampleTask, pendingTask, refsTask, recentTask);

        var groups = await groupsTask;
        var (overall, byPosition) = Aggregate(groups, shown);

        var merged = await refsTask;
        var relevantRanges = merged.Ranges
            .Where(r => r.Position is null || byPosition.ContainsKey(r.Position.Value))
            .ToList();

        // Split ranges: rate-based (Wilson CI) vs sizing (continuous average).
        var rateRanges = relevantRanges.Where(r => !r.Stat.IsSizing()).ToList();
        var sizingRanges = relevantRanges.Where(r => r.Stat.IsSizing()).ToList();
        var rateReport = LeakDetector.Detect(overall, byPosition, rateRanges);
        var sizingReport = LeakDetector.DetectSizing(overall, sizingRanges);

        // Merge: rate-based first, then sizing.
        var report = new LeakReport(
            [.. rateReport.Leaks, .. sizingReport.Leaks],
            [.. rateReport.UnderSampled, .. sizingReport.UnderSampled]);

        // ICM context for short-handed tournament formats.
        var icm = IcmContext.Resolve(shown, effectiveGameType, subFormat);
        var icmContext = icm.Pressure != IcmPressure.None ? icm : null;

        // Trend: compare each leak's rate in the recent window vs the prior window.
        IReadOnlyList<LeakTrend?>? leakTrends = null;
        if (computeTrend && report.Leaks.Count > 0)
        {
            var recentGroups = await recentTask;
            var (recentOverall, recentByPosition) = Aggregate(recentGroups, shown);

            leakTrends = report.Leaks.Select(leak =>
            {
                var overallCounts = leak.Position is { } pos
                    ? byPosition.GetValueOrDefault(pos, HeroStatCounts.Zero)
                    : overall;
                var recentCounts = leak.Position is { } pos2
                    ? recentByPosition.GetValueOrDefault(pos2, HeroStatCounts.Zero)
                    : recentOverall;
                return LeakDetector.ComputeTrend(leak.Stat, leak.Direction, overallCounts, recentCounts);
            }).ToList();
        }

        return new LeakAnalysis(
            new LeakReport(
                report.Leaks.Select(l => l with { Position = Named(l.Position, shown) }).ToList(),
                report.UnderSampled.Select(u => u with { Position = Named(u.Position, shown) }).ToList()),
            overall.Hands,
            await sampleTask,
            await pendingTask,
            merged.Version,
            shown,
            formats,
            icmContext,
            leakTrends);
    }

    public async Task<IReadOnlyDictionary<DateOnly, LeakCounts>> CountByWeekAsync(
        Guid userId, TableFormat format, DateTimeOffset from, DateTimeOffset to,
        CancellationToken cancellationToken, GameType? gameType = null, TournamentSubFormat? subFormat = null)
    {
        var filter = new StatisticsFilter(from, to, ReferenceRanges.MinStackBigBlinds, null, Format: format, GameType: gameType, SubFormat: subFormat);
        var rows = await store.CountByWeekAndPositionAsync(userId, filter, HeroHandFacts.Version, cancellationToken);

        return rows
            .GroupBy(r => r.WeekStart)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var weekRows = g.Select(r => (r.Position, r.Counts)).ToList();
                    var (overall, byPosition) = Aggregate(weekRows, format);
                    return new LeakCounts(format, overall, byPosition);
                });
    }

    private static (HeroStatCounts Overall, Dictionary<PokerPosition, HeroStatCounts> ByPosition) Aggregate(
        IReadOnlyList<(PokerPosition? Position, HeroStatCounts Counts)> groups,
        TableFormat format)
    {
        var overall = groups.Aggregate(HeroStatCounts.Zero, (total, g) => total.Add(g.Counts));
        var byPosition = groups
            .Where(g => g.Position is not null)
            .GroupBy(g => OpeningSeat.FullRingEquivalent(g.Position!.Value, format))
            .ToDictionary(g => g.Key, g => g.Aggregate(HeroStatCounts.Zero, (total, x) => total.Add(x.Counts)));
        return (overall, byPosition);
    }

    /// <summary>Back from the full-ring reference seat to the seat's name at this format.</summary>
    private static PokerPosition? Named(PokerPosition? position, TableFormat format) =>
        format == TableFormat.SixMax && position == PokerPosition.Lojack ? PokerPosition.Utg : position;
}
