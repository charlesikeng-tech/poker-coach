using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Statistics;

/// <param name="To">Exclusive upper bound on the hand start time.</param>
/// <param name="MinStackBigBlinds">Inclusive lower bound on the hero's stack at the start of the hand.</param>
/// <param name="MaxStackBigBlinds">Exclusive upper bound.</param>
/// <param name="CompleteHistoryOnly">Only hands of tournaments whose hand history is complete (no gap).</param>
/// <param name="Format">Only hands of that table format, positions then named within it (a 6-max UTG is not a
/// full-ring UTG); null: every format, raw position names.</param>
/// <param name="Phase">Only hands of that tournament phase (by blind level); null: all.</param>
/// <param name="GameType">Tournament or CashGame; null defaults to Tournament.</param>
/// <param name="Room">Only hands from accounts of this room; null: all rooms.</param>
/// <param name="SubFormat">Only hands of tournaments with this sub-format; null: all sub-formats.</param>
public sealed record StatisticsFilter(
    DateTimeOffset? From,
    DateTimeOffset? To,
    decimal? MinStackBigBlinds,
    decimal? MaxStackBigBlinds,
    bool CompleteHistoryOnly = false,
    TableFormat? Format = null,
    TournamentPhase? Phase = null,
    GameType? GameType = null,
    PokerRoom? Room = null,
    TournamentSubFormat? SubFormat = null);

/// <summary>Analysed hands per table format, within a filter (its own format ignored).</summary>
public sealed record FormatCounts(int HeadsUp, int SuperShortHanded, int SixMax, int FullRing)
{
    /// <summary>The format the player plays most; 6-max on a tie or without hands.</summary>
    public TableFormat Busiest
    {
        get
        {
            var max = Math.Max(Math.Max(HeadsUp, SuperShortHanded), Math.Max(SixMax, FullRing));
            if (max == 0) return TableFormat.SixMax;
            if (FullRing == max) return TableFormat.FullRing;
            if (SixMax == max) return TableFormat.SixMax;
            if (SuperShortHanded == max) return TableFormat.SuperShortHanded;
            return TableFormat.HeadsUp;
        }
    }
}

/// <summary>What the figures rest on: tournaments behind the filtered hands, and how many have a complete history.</summary>
public sealed record StatisticsSample(int Tournaments, int CompleteTournaments);

public interface IStatisticsReadStore
{
    /// <summary>Counts per position (null = unnamed) over hands of the user's confirmed accounts with current facts.</summary>
    Task<IReadOnlyList<(PokerPosition? Position, HeroStatCounts Counts)>> CountByPositionAsync(
        Guid userId,
        StatisticsFilter filter,
        int factsVersion,
        CancellationToken cancellationToken);

    Task<StatisticsSample> CountTournamentsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken);

    /// <summary>Analysed hands per table format within the filter, ignoring its format.</summary>
    Task<FormatCounts> CountByFormatAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken);

    /// <summary>Counts per calendar month (UTC) within the filter, oldest first.</summary>
    Task<IReadOnlyList<(DateOnly Month, HeroStatCounts Counts)>> CountByMonthAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken);

    /// <summary>Hands of the user's confirmed accounts whose facts are missing or outdated (still being computed).</summary>
    Task<int> CountPendingAsync(Guid userId, int factsVersion, CancellationToken cancellationToken);

    /// <summary>Counts per ISO week (Monday) and position within the filter, for batch progress measurement.</summary>
    Task<IReadOnlyList<(DateOnly WeekStart, PokerPosition? Position, HeroStatCounts Counts)>> CountByWeekAndPositionAsync(
        Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<(DateOnly, PokerPosition?, HeroStatCounts)>>([]);

    /// <summary>Distinct rooms that have hands matching the filter (Room field ignored).</summary>
    Task<IReadOnlyList<PokerRoom>> ListRoomsAsync(Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PokerRoom>>([]);

    /// <summary>Counts per tournament phase (early/middle/late), aggregated across positions, in a single query.
    /// The filter's Phase is ignored (all three are returned).</summary>
    Task<IReadOnlyList<(TournamentPhase Phase, HeroStatCounts Counts)>> CountByPhaseAsync(
        Guid userId, StatisticsFilter filter, int factsVersion, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<(TournamentPhase, HeroStatCounts)>>([]);
}

/// <param name="Rate">Made / opportunities; null without opportunity. Never a guess.</param>
public sealed record StatRate(int Made, int Opportunities, decimal? Rate)
{
    public static StatRate Of(int made, int opportunities) =>
        new(made, opportunities, opportunities == 0 ? null : Math.Round((decimal)made / opportunities, 4));
}

public sealed record StatLine(
    int Hands,
    StatRate Vpip,
    StatRate Pfr,
    StatRate Rfi,
    StatRate Limp,
    StatRate Steal,
    StatRate ThreeBet,
    StatRate FoldToThreeBet,
    StatRate CbetFlop,
    StatRate WentToShowdown,
    StatRate WonAtShowdown,
    decimal? BigBlindsPer100,
    StatRate FoldToCbetFlop,
    StatRate RaiseCbetFlop,
    StatRate CbetTurn,
    StatRate CheckRaiseFlop,
    StatRate WonWhenSawFlop,
    StatRate PostflopAggression,
    StatRate FoldToCbetTurn,
    StatRate DonkBetFlop,
    StatRate ProbeBetTurn,
    StatRate Squeeze,
    decimal? AverageCbetFlopSize,
    decimal? AverageCbetTurnSize,
    decimal? AllInAdjustedBb100,
    StatRate CbetRiver,
    StatRate FoldToCbetRiver,
    decimal? AverageCbetRiverSize)
{
    public static StatLine From(HeroStatCounts c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new StatLine(
            c.Hands,
            StatRate.Of(c.Vpip, c.PreflopDecisions),
            StatRate.Of(c.Pfr, c.PreflopDecisions),
            StatRate.Of(c.Rfi, c.RfiOpportunities),
            StatRate.Of(c.Limp, c.RfiOpportunities),
            StatRate.Of(c.Steal, c.StealOpportunities),
            StatRate.Of(c.ThreeBet, c.ThreeBetOpportunities),
            StatRate.Of(c.FoldToThreeBet, c.FoldToThreeBetOpportunities),
            StatRate.Of(c.CbetFlop, c.CbetFlopOpportunities),
            StatRate.Of(c.WentToShowdown, c.SawFlop),
            StatRate.Of(c.WonAtShowdown, c.WentToShowdown),
            c.Hands == 0 ? null : Math.Round(c.NetBigBlinds / c.Hands * 100m, 2),
            StatRate.Of(c.FoldToCbetFlop, c.FoldToCbetFlopOpportunities),
            StatRate.Of(c.RaiseCbetFlop, c.FoldToCbetFlopOpportunities),
            StatRate.Of(c.CbetTurn, c.CbetTurnOpportunities),
            StatRate.Of(c.CheckRaiseFlop, c.CheckRaiseFlopOpportunities),
            StatRate.Of(c.WonWhenSawFlop, c.SawFlop),
            StatRate.Of(c.PostflopAggressive, c.PostflopDecisions),
            StatRate.Of(c.FoldToCbetTurn, c.FoldToCbetTurnOpportunities),
            StatRate.Of(c.DonkBetFlop, c.DonkBetFlopOpportunities),
            StatRate.Of(c.ProbeBetTurn, c.ProbeBetTurnOpportunities),
            StatRate.Of(c.Squeeze, c.SqueezeOpportunities),
            c.CbetFlopSizingCount > 0 ? Math.Round(c.CbetFlopSizingSum / c.CbetFlopSizingCount, 4) : null,
            c.CbetTurnSizingCount > 0 ? Math.Round(c.CbetTurnSizingSum / c.CbetTurnSizingCount, 4) : null,
            c.Hands == 0 ? null : Math.Round(c.AllInAdjustedNetBigBlinds / c.Hands * 100m, 2),
            StatRate.Of(c.CbetRiver, c.CbetRiverOpportunities),
            StatRate.Of(c.FoldToCbetRiver, c.FoldToCbetRiverOpportunities),
            c.CbetRiverSizingCount > 0 ? Math.Round(c.CbetRiverSizingSum / c.CbetRiverSizingCount, 4) : null);
    }
}

/// <param name="Format">The table format the figures are for.</param>
/// <param name="HandsByFormat">Hands per format with the other filters: lets the page offer both.</param>
/// <param name="PendingHands">Hands whose facts are still being computed: figures are partial until 0.</param>
/// <param name="References">Reference ranges (overall + per position) for the current game type.</param>
public sealed record StatisticsReport(
    StatLine Overall,
    IReadOnlyList<PositionStatLine> ByPosition,
    int PendingHands,
    StatisticsSample Sample,
    TableFormat Format,
    FormatCounts HandsByFormat,
    IReadOnlyList<PokerRoom> Rooms,
    IReadOnlyList<ReferenceRange> References);

/// <param name="Position">Null when the position could not be named.</param>
public sealed record PositionStatLine(PokerPosition? Position, StatLine Line);

public sealed record PhaseStatLine(TournamentPhase Phase, StatLine Line);

/// <param name="Month">First day of the month (UTC).</param>
public sealed record MonthStatLine(DateOnly Month, StatLine Line);

/// <summary>The same statistics split by tournament phase and by month, within one filter.</summary>
/// <param name="References">Overall reference ranges (ADR-0007) by statistic: the band drawn under a trend.</param>
public sealed record StatisticsBreakdowns(
    TableFormat Format,
    IReadOnlyList<PhaseStatLine> ByPhase,
    IReadOnlyList<MonthStatLine> ByMonth,
    IReadOnlyList<ReferenceRange> References);

public sealed class StatisticsService(IStatisticsReadStore store, ReferenceService references)
{
    private static readonly PokerPosition[] Order =
    [
        PokerPosition.Utg, PokerPosition.Utg1, PokerPosition.Utg2, PokerPosition.Lojack, PokerPosition.Hijack,
        PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind, PokerPosition.BigBlind,
    ];

    /// <param name="filter">Without a format, the one the player plays most is used.</param>
    public async Task<StatisticsReport> GetAsync(Guid userId, StatisticsFilter filter, StakesLevel stakesLevel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var formats = await store.CountByFormatAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var format = filter.Format ?? formats.Busiest;
        filter = filter with { Format = format };

        // Independent queries: run in parallel (each uses its own DbContext).
        var isCash = (filter.GameType ?? GameType.Tournament) == GameType.CashGame;
        var groupsTask = store.CountByPositionAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var pendingTask = store.CountPendingAsync(userId, HeroHandFacts.Version, cancellationToken);
        var sampleTask = store.CountTournamentsAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var roomsTask = store.ListRoomsAsync(userId, filter with { Room = null }, HeroHandFacts.Version, cancellationToken);
        var refsTask = references.GetAsync(userId, stakesLevel, isCash ? GameType.CashGame : GameType.Tournament, cancellationToken, format);

        await Task.WhenAll(groupsTask, pendingTask, sampleTask, roomsTask, refsTask);

        var groups = await groupsTask;
        var overall = groups.Aggregate(HeroStatCounts.Zero, (total, g) => total.Add(g.Counts));
        var byPosition = groups
            .OrderBy(g => g.Position is { } p ? Array.IndexOf(Order, p) : int.MaxValue)
            .Select(g => new PositionStatLine(g.Position, StatLine.From(g.Counts)))
            .ToList();
        return new StatisticsReport(StatLine.From(overall), byPosition, await pendingTask, await sampleTask, format, formats, await roomsTask, (await refsTask).Ranges);
    }

    /// <summary>Months shown when the filter has no start: a year is enough to see a trend.</summary>
    public const int TrendMonths = 12;

    /// <param name="filter">Its phase is ignored for the phases (all three are given); without a start, the
    /// trend covers the last <see cref="TrendMonths"/> months.</param>
    public async Task<StatisticsBreakdowns> GetBreakdownsAsync(Guid userId, StatisticsFilter filter, StakesLevel stakesLevel, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var format = filter.Format ?? (await store.CountByFormatAsync(userId, filter, HeroHandFacts.Version, cancellationToken)).Busiest;
        filter = filter with { Format = format };

        var isCash = (filter.GameType ?? GameType.Tournament) == GameType.CashGame;
        var firstMonth = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(-(TrendMonths - 1));

        // Independent queries: run in parallel.
        var monthsTask = store.CountByMonthAsync(userId, filter with { From = filter.From ?? firstMonth }, HeroHandFacts.Version, cancellationToken);
        var phasesTask = isCash
            ? Task.FromResult<IReadOnlyList<(TournamentPhase Phase, HeroStatCounts Counts)>>([])
            : store.CountByPhaseAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var refsTask = isCash
            ? Task.FromResult<IReadOnlyList<ReferenceRange>>([])
            : references.GetAsync(userId, stakesLevel, GameType.Tournament, cancellationToken, format)
                .ContinueWith(t => (IReadOnlyList<ReferenceRange>)t.Result.Ranges.Where(r => r.Position is null).ToList(), cancellationToken, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        await Task.WhenAll(monthsTask, phasesTask, refsTask);

        var phases = (await phasesTask)
            .Select(p => new PhaseStatLine(p.Phase, StatLine.From(p.Counts)))
            .ToList();

        return new StatisticsBreakdowns(
            format,
            phases,
            (await monthsTask).Select(m => new MonthStatLine(m.Month, StatLine.From(m.Counts))).ToList(),
            await refsTask);
    }
}
