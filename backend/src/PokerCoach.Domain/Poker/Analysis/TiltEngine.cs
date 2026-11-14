namespace PokerCoach.Domain.Poker.Analysis;

// ──────────────────────────────────────────────────────────────────────────────
// Types
// ──────────────────────────────────────────────────────────────────────────────

/// <summary>Tilt intensity zone, from normal play to full steam.</summary>
public enum TiltZone
{
    /// <summary>0–15: normal play, no signal.</summary>
    AGame,

    /// <summary>15–35: pressure present, watch your game.</summary>
    Alert,

    /// <summary>35–55: behavioural deviation detected.</summary>
    Tilting,

    /// <summary>55–75: significant departure from optimal play.</summary>
    RedZone,

    /// <summary>75–100: full tilt, loss of control.</summary>
    Steam,
}

/// <summary>Kind of pressure event that raises the tilt score.</summary>
public enum TiltTriggerKind
{
    /// <summary>Lost &gt; 15 BB in one hand.</summary>
    ModerateLoss,

    /// <summary>Lost &gt; 30 BB in one hand.</summary>
    BigLoss,

    /// <summary>Lost &gt; 50 BB in one hand.</summary>
    MassiveLoss,

    /// <summary>Lost an all-in with ≥ 60 % equity.</summary>
    BadBeat,

    /// <summary>Lost an all-in with ≥ 80 % equity.</summary>
    SevereBadBeat,

    /// <summary>3+ consecutive played hands lost.</summary>
    Bleeding,

    /// <summary>5+ consecutive played hands lost.</summary>
    ExtendedBleeding,

    /// <summary>Stack dropped ≥ 40 BB from session peak.</summary>
    Drawdown,

    /// <summary>Stack dropped ≥ 80 BB from session peak.</summary>
    SevereDrawdown,
}

/// <summary>A single pressure trigger detected on one hand.</summary>
public sealed record TiltTrigger(TiltTriggerKind Kind, decimal PressurePoints);

/// <summary>Per-hand tilt state.</summary>
public sealed record TiltSnapshot(
    int HandIndex,
    decimal PressureScore,
    decimal BehaviorScore,
    decimal TotalScore,
    TiltZone Zone,
    IReadOnlyList<TiltTrigger> Triggers);

/// <summary>Session-level tilt summary.</summary>
public sealed record TiltSummary(
    decimal AverageScore,
    decimal PeakScore,
    int PeakHandIndex,
    TiltTriggerKind? PeakTrigger,
    IReadOnlyDictionary<TiltZone, int> HandsByZone,
    decimal EstimatedTiltCostBb);

/// <summary>Complete tilt analysis: per-hand snapshots + session summary.</summary>
public sealed record TiltAnalysis(
    IReadOnlyList<TiltSnapshot> Snapshots,
    TiltSummary Summary);

// ──────────────────────────────────────────────────────────────────────────────
// Engine
// ──────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Detects and scores tilt during a poker session by combining two components:
/// <list type="bullet">
///   <item><b>Pressure</b> (0–50): emotional stimuli — bad beats, big losses, bleeding, drawdowns.
///     Exponential decay per hand (half-life ≈ 5.5 hands).</item>
///   <item><b>Behavior</b> (0–50): deviation from the player's own baseline over a 20-hand sliding
///     window — VPIP, PFR, VPIP-PFR gap, limp rate, postflop aggression.</item>
/// </list>
/// Pure domain logic, no framework dependencies.
/// </summary>
public static class TiltEngine
{
    /// <summary>Minimum hands in a session to produce a meaningful tilt analysis.</summary>
    public const int MinSessionHands = 30;

    /// <summary>Sliding window size for behavior deviation detection.</summary>
    public const int WindowSize = 20;

    /// <summary>Minimum stack in BB to include a hand in behavior analysis (push/fold excluded).</summary>
    public const decimal MinBehaviorStack = 15m;

    // ── Pressure parameters ──────────────────────────────────────────────

    /// <summary>Exponential decay factor per hand (half-life ≈ 5.5 hands).</summary>
    internal const decimal PressureDecay = 0.88m;

    internal const decimal PressureScaling = 3.0m;
    internal const decimal MaxPressureScore = 50m;

    // ── Behavior parameters ──────────────────────────────────────────────

    internal const decimal BehaviorScaling = 4.5m;
    internal const decimal MaxBehaviorScore = 50m;

    /// <summary>Minimum baseline hands for full-confidence behavior scoring; below this, score is halved.</summary>
    internal const int MinBaselineHands = 100;

    /// <summary>Minimum preflop decisions in window to compute behavior rates.</summary>
    internal const int MinWindowDecisions = 10;

    // ── Drawdown recovery hysteresis ─────────────────────────────────────

    /// <summary>When drawdown drops below this threshold, reset drawdown triggers so they can fire again.</summary>
    internal const decimal DrawdownRecoveryThreshold = 20m;

    // ──────────────────────────────────────────────────────────────────────
    // Behavior indicators: (threshold_pp, max_pp, weight)
    // Signal = clamp((deviation - threshold) / (max - threshold), 0, 1)
    // ──────────────────────────────────────────────────────────────────────

    private static readonly (decimal Threshold, decimal Max, decimal Weight)[] BehaviorIndicators =
    [
        (0.07m, 0.18m, 4.0m),   // VPIP Up
        (0.04m, 0.12m, 3.0m),   // VPIP-PFR Gap Up
        (0.03m, 0.10m, 2.5m),   // Limp Up
        (0.06m, 0.15m, 2.0m),   // PFR Up
        (0.08m, 0.20m, 2.0m),   // Aggression Up
        (0.08m, 0.20m, 2.0m),   // Aggression Down (freeze)
    ];

    // ──────────────────────────────────────────────────────────────────────
    // Public API
    // ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Analyses tilt over a chronologically ordered session of hands. Returns per-hand snapshots and a session summary.
    /// Returns an empty analysis when the session has fewer than <see cref="MinSessionHands"/> hands.
    /// </summary>
    /// <param name="hands">Session hands in chronological order.</param>
    /// <param name="baseline">The player's overall statistics, used as the reference for behavior deviation.</param>
    public static TiltAnalysis Analyze(
        IReadOnlyList<HeroHandFacts> hands,
        HeroStatCounts baseline)
    {
        ArgumentNullException.ThrowIfNull(hands);
        ArgumentNullException.ThrowIfNull(baseline);

        if (hands.Count < MinSessionHands)
            return new TiltAnalysis([], new TiltSummary(0m, 0m, 0, null, EmptyZones(), 0m));

        var baselineRates = BaselineRates.From(baseline);
        var state = new AnalysisState(hands[0].StackInBigBlinds, baseline);

        var snapshots = new TiltSnapshot[hands.Count];

        for (var i = 0; i < hands.Count; i++)
        {
            snapshots[i] = state.ProcessHand(hands, i, baselineRates);
        }

        return new TiltAnalysis(snapshots, state.BuildSummary(snapshots));
    }

    // ──────────────────────────────────────────────────────────────────────
    // Analysis state (mutable, tracks pressure decay, streaks, drawdown)
    // ──────────────────────────────────────────────────────────────────────

    private sealed class AnalysisState(decimal initialStack, HeroStatCounts baseline)
    {
        private decimal _rawPressure;
        private decimal _peakStack = initialStack;
        private int _lossStreak;
        private bool _triggered40;
        private bool _triggered80;

        // Summary accumulators
        private decimal _peakScore;
        private int _peakIndex;
        private TiltTriggerKind? _peakTrigger;
        private readonly Dictionary<TiltZone, int> _zoneCount = InitZones();
        private decimal _tiltNetBb;
        private int _tiltHandCount;

        public TiltSnapshot ProcessHand(IReadOnlyList<HeroHandFacts> hands, int i, BaselineRates rates)
        {
            var hand = hands[i];

            // Track session peak stack.
            if (hand.StackInBigBlinds > _peakStack)
                _peakStack = hand.StackInBigBlinds;

            // ── Pressure ─────────────────────────────────────────────
            var triggers = DetectTriggers(hand);
            var newPoints = 0m;
            foreach (var t in triggers)
                newPoints += t.PressurePoints;

            _rawPressure = _rawPressure * PressureDecay + newPoints;
            var pressureScore = Math.Min(MaxPressureScore, _rawPressure * PressureScaling);

            // ── Behavior (only after first full window) ──────────────
            var behaviorScore = i >= WindowSize - 1
                ? ComputeBehavior(hands, i, rates)
                : 0m;

            // ── Combine ──────────────────────────────────────────────
            var totalScore = Math.Min(100m, pressureScore + behaviorScore);
            var zone = ClassifyZone(totalScore, pressureScore, behaviorScore);

            var snapshot = new TiltSnapshot(
                i,
                Round1(pressureScore),
                Round1(behaviorScore),
                Round1(totalScore),
                zone,
                triggers);

            // ── Accumulate summary ───────────────────────────────────
            _zoneCount[zone]++;

            if (totalScore > _peakScore)
            {
                _peakScore = totalScore;
                _peakIndex = i;
                _peakTrigger = HighestTrigger(triggers);
            }

            if (zone >= TiltZone.Tilting)
            {
                _tiltNetBb += hand.NetBigBlinds;
                _tiltHandCount++;
            }

            return snapshot;
        }

        public TiltSummary BuildSummary(TiltSnapshot[] snapshots)
        {
            var avgScore = snapshots.Length > 0
                ? Round1(snapshots.Average(s => s.TotalScore))
                : 0m;

            // Tilt cost = actual BB during tilt hands minus expected BB (baseline winrate × count).
            var bbPerHand = baseline.Hands > 0 ? baseline.NetBigBlinds / baseline.Hands : 0m;
            var expectedBb = _tiltHandCount * bbPerHand;
            var costBb = _tiltNetBb - expectedBb;

            // Show as a positive cost when the player lost more than expected.
            var estimatedCost = costBb < 0m ? Round1(-costBb) : 0m;

            return new TiltSummary(
                avgScore,
                Round1(_peakScore),
                _peakIndex,
                _peakTrigger,
                _zoneCount,
                estimatedCost);
        }

        // ── Trigger detection ────────────────────────────────────────

        private List<TiltTrigger> DetectTriggers(HeroHandFacts hand)
        {
            var triggers = new List<TiltTrigger>();

            // Loss magnitude (only the most severe level fires).
            if (hand.NetBigBlinds < -50m)
                triggers.Add(new(TiltTriggerKind.MassiveLoss, 5.0m));
            else if (hand.NetBigBlinds < -30m)
                triggers.Add(new(TiltTriggerKind.BigLoss, 3.0m));
            else if (hand.NetBigBlinds < -15m)
                triggers.Add(new(TiltTriggerKind.ModerateLoss, 1.5m));

            // Bad beat: lost an all-in as favorite (cumulative with loss).
            if (hand.AllInEquity is { } equity && hand.NetBigBlinds < 0m)
            {
                if (equity >= 0.80m)
                    triggers.Add(new(TiltTriggerKind.SevereBadBeat, 6.0m));
                else if (equity >= 0.60m)
                    triggers.Add(new(TiltTriggerKind.BadBeat, 3.0m));
            }

            // Bleeding: consecutive hands where the player entered the pot and lost.
            if (hand.Vpip && hand.NetBigBlinds < 0m)
            {
                _lossStreak++;
                if (_lossStreak >= 5)
                    triggers.Add(new(TiltTriggerKind.ExtendedBleeding, 2.0m));
                else if (_lossStreak >= 3)
                    triggers.Add(new(TiltTriggerKind.Bleeding, 1.0m));
            }
            else
            {
                _lossStreak = 0;
            }

            // Drawdown from session peak (fire once per threshold, reset on recovery).
            var drawdown = _peakStack - hand.StackInBigBlinds;

            if (drawdown >= 80m && !_triggered80)
            {
                triggers.Add(new(TiltTriggerKind.SevereDrawdown, 4.0m));
                _triggered80 = true;
                _triggered40 = true;
            }
            else if (drawdown >= 40m && !_triggered40)
            {
                triggers.Add(new(TiltTriggerKind.Drawdown, 2.0m));
                _triggered40 = true;
            }

            // Reset drawdown triggers when stack recovers near the peak.
            if (drawdown < DrawdownRecoveryThreshold)
            {
                _triggered40 = false;
                _triggered80 = false;
            }

            return triggers;
        }
    }

    // ──────────────────────────────────────────────────────────────────────
    // Behavior scoring
    // ──────────────────────────────────────────────────────────────────────

    private static decimal ComputeBehavior(
        IReadOnlyList<HeroHandFacts> hands, int current, BaselineRates rates)
    {
        var windowStart = current - WindowSize + 1;

        int decisions = 0, vpip = 0, pfr = 0, limp = 0, rfiOpp = 0;
        int postflopAgg = 0, postflopDec = 0;

        for (var j = windowStart; j <= current; j++)
        {
            var h = hands[j];
            if (h.StackInBigBlinds < MinBehaviorStack)
                continue;

            if (h.HadPreflopDecision)
            {
                decisions++;
                if (h.Vpip) vpip++;
                if (h.Pfr) pfr++;
            }

            if (h.Limp) limp++;
            if (h.RfiOpportunity) rfiOpp++;
            postflopAgg += h.PostflopAggressive;
            postflopDec += h.PostflopDecisions;
        }

        if (decisions < MinWindowDecisions)
            return 0m;

        var wVpip = (decimal)vpip / decisions;
        var wPfr = (decimal)pfr / decisions;
        var wGap = wVpip - wPfr;
        var wLimp = rfiOpp > 0 ? (decimal)limp / rfiOpp : 0m;
        var wAgg = postflopDec > 0 ? (decimal)postflopAgg / postflopDec : 0m;

        // Deviations from baseline.
        var deviations = new decimal[]
        {
            wVpip - rates.Vpip,              // VPIP Up
            wGap - rates.Gap,                // Gap Up
            wLimp - rates.Limp,              // Limp Up
            wPfr - rates.Pfr,                // PFR Up
            wAgg - rates.Aggression,         // Aggression Up
            rates.Aggression - wAgg,         // Aggression Down (freeze tilt)
        };

        var weightedSum = 0m;
        for (var k = 0; k < deviations.Length; k++)
        {
            var (threshold, max, weight) = BehaviorIndicators[k];
            weightedSum += Signal(deviations[k], threshold, max) * weight;
        }

        var score = Math.Min(MaxBehaviorScore, weightedSum * BehaviorScaling);

        if (rates.BaselineHands < MinBaselineHands)
            score *= 0.5m;

        return score;
    }

    /// <summary>Ramp from 0 (at or below threshold) to 1 (at max).</summary>
    private static decimal Signal(decimal deviation, decimal threshold, decimal max) =>
        deviation <= threshold ? 0m : Math.Min(1m, (deviation - threshold) / (max - threshold));

    // ──────────────────────────────────────────────────────────────────────
    // Zone classification
    // ──────────────────────────────────────────────────────────────────────

    private static TiltZone ClassifyZone(decimal total, decimal pressure, decimal behavior)
    {
        var raw = total switch
        {
            >= 75m => TiltZone.Steam,
            >= 55m => TiltZone.RedZone,
            >= 35m => TiltZone.Tilting,
            >= 15m => TiltZone.Alert,
            _ => TiltZone.AGame,
        };

        // Confirmation rule: orange+ needs evidence from both components or a dominant one.
        if (raw >= TiltZone.Tilting)
        {
            var confirmed = (pressure >= 15m && behavior >= 10m)
                         || behavior >= 25m
                         || pressure >= 35m;
            if (!confirmed)
                raw = TiltZone.Alert;
        }

        return raw;
    }

    // ──────────────────────────────────────────────────────────────────────
    // Helpers
    // ──────────────────────────────────────────────────────────────────────

    private static TiltTriggerKind? HighestTrigger(List<TiltTrigger> triggers) =>
        triggers.Count > 0
            ? triggers.MaxBy(t => t.PressurePoints)!.Kind
            : null;

    private static decimal Round1(decimal value) =>
        Math.Round(value, 1, MidpointRounding.AwayFromZero);

    private static Dictionary<TiltZone, int> InitZones()
    {
        var d = new Dictionary<TiltZone, int>();
        foreach (var z in Enum.GetValues<TiltZone>())
            d[z] = 0;
        return d;
    }

    private static IReadOnlyDictionary<TiltZone, int> EmptyZones() => InitZones();

    /// <summary>Precomputed rates from the player's overall <see cref="HeroStatCounts"/>.</summary>
    internal sealed record BaselineRates(
        decimal Vpip, decimal Pfr, decimal Gap, decimal Limp, decimal Aggression, int BaselineHands)
    {
        public static BaselineRates From(HeroStatCounts c)
        {
            var vpip = c.PreflopDecisions > 0 ? (decimal)c.Vpip / c.PreflopDecisions : 0m;
            var pfr = c.PreflopDecisions > 0 ? (decimal)c.Pfr / c.PreflopDecisions : 0m;
            var limp = c.RfiOpportunities > 0 ? (decimal)c.Limp / c.RfiOpportunities : 0m;
            var agg = c.PostflopDecisions > 0 ? (decimal)c.PostflopAggressive / c.PostflopDecisions : 0m;
            return new BaselineRates(vpip, pfr, vpip - pfr, limp, agg, c.Hands);
        }
    }
}
