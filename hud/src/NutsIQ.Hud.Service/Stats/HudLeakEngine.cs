using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;

namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Record emitted when the hero's session stats fall outside reference ranges.
/// </summary>
public sealed record HudLeakAlert(
    LeakStat Stat,
    LeakDirection Direction,
    decimal Rate,
    decimal RangeMin,
    decimal RangeMax);

/// <summary>
/// Compares hero session stats to <see cref="ReferenceRanges"/> after each hand and raises
/// an event when a new confirmed leak is detected. Resets on session end.
/// Only non-positional (overall) ranges are checked — session data has no positional breakdown.
/// </summary>
public sealed class HudLeakEngine
{
    /// <summary>Don't run detection until the session has enough hands for meaningful rates.</summary>
    private const int MinHands = 30;

    /// <summary>Non-positional reference ranges for low-stakes MTT (default).</summary>
    private static readonly IReadOnlyList<ReferenceRange> Ranges =
        ReferenceRanges.LowStakesMtt.Where(r => r.Position is null).ToList();

    private readonly SessionTracker _session;
    private readonly HashSet<LeakStat> _alerted = [];
    private readonly List<HudLeakAlert> _sessionLeaks = [];

    /// <summary>Raised when a new confirmed leak is detected during the session.</summary>
    public event Action<HudLeakAlert>? LeakAlertRaised;

    public HudLeakEngine(SessionTracker session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        session.SessionUpdated += OnSessionUpdated;
        session.SessionEnded += OnSessionEnded;
    }

    private void OnSessionUpdated(SessionInfo info)
    {
        if (info.Hands < MinHands) return;

        var snapshot = _session.HeroSnapshot();
        if (snapshot is null) return;

        var heroCounts = ToHeroCounts(snapshot);
        var report = LeakDetector.Detect(
            heroCounts,
            new Dictionary<PokerPosition, HeroStatCounts>(),
            Ranges);

        foreach (var leak in report.Leaks)
        {
            if (leak.Confidence != LeakConfidence.Confirmed) continue;
            if (!_alerted.Add(leak.Stat)) continue;

            var alert = new HudLeakAlert(
                leak.Stat, leak.Direction, leak.Rate, leak.Range.Min, leak.Range.Max);
            _sessionLeaks.Add(alert);
            LeakAlertRaised?.Invoke(alert);
        }
    }

    /// <summary>Returns all leaks detected during the current (or just-ended) session.</summary>
    public IReadOnlyList<HudLeakAlert> GetSessionLeaks() => [.. _sessionLeaks];

    /// <summary>Raised when a session ends, carrying the final list of detected leaks.</summary>
    public event Action<SessionInfo, IReadOnlyList<HudLeakAlert>>? SessionRecapReady;

    private void OnSessionEnded(SessionInfo info)
    {
        // Emit recap before clearing — subscribers get the full leak list.
        var leaks = GetSessionLeaks();
        SessionRecapReady?.Invoke(info, leaks);

        _alerted.Clear();
        _sessionLeaks.Clear();
    }

    /// <summary>
    /// Maps the sidecar's <see cref="PlayerStatCounts"/> (opponent-style accumulation) to the
    /// domain's <see cref="HeroStatCounts"/> so that <see cref="LeakDetector"/> can evaluate them.
    /// Fields not tracked by the sidecar (Limp, WonWhenSawFlop, RaiseCbetFlop, CbetRiver,
    /// FoldToCbetRiver, net BB, sizing) are zeroed — those leak stats simply won't fire.
    /// </summary>
    private static HeroStatCounts ToHeroCounts(PlayerStatCounts c) => new(
        c.Hands,
        c.Hands, // PreflopDecisions ≈ Hands (every hand in PlayerStatCounts had a decision)
        c.Vpip,
        c.Pfr,
        c.RfiOpportunity,
        c.Rfi,
        0, // Limp: not tracked
        c.StealOpportunity,
        c.Steal,
        c.ThreeBetOpportunity,
        c.ThreeBet,
        c.FoldToThreeBetOpportunity,
        c.FoldToThreeBet,
        c.SawFlop,
        c.CbetFlopOpportunity,
        c.CbetFlop,
        c.WentToShowdown,
        c.WonAtShowdown,
        0m, // NetBigBlinds: not tracked
        c.FoldToCbetFlopOpportunity,
        c.FoldToCbetFlop,
        0, // RaiseCbetFlop: not tracked
        c.CbetTurnOpportunity,
        c.CbetTurn,
        c.CheckRaiseFlopOpportunity,
        c.CheckRaiseFlop,
        0, // WonWhenSawFlop: not tracked
        c.PostflopAggressive,
        c.PostflopDecisions,
        c.FoldToCbetTurnOpportunity,
        c.FoldToCbetTurn,
        c.DonkBetFlopOpportunity,
        c.DonkBetFlop,
        c.ProbeBetTurnOpportunity,
        c.ProbeBetTurn,
        c.SqueezeOpportunity,
        c.Squeeze);
}
