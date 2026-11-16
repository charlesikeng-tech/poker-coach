namespace PokerCoach.Domain.Poker.Analysis;

/// <summary>Opponent archetype derived from aggregate stats. Values are persisted: never renumber.</summary>
public enum PlayerType
{
    Unknown = 0,
    Nit = 1,
    Tag = 2,
    Lag = 3,
    CallingStation = 4,
    Maniac = 5,
    Shark = 6,
}

/// <summary>
/// How reliable the classification is given the sample size.
/// Under 50 hands the VPIP 95% CI spans ~±14pp — classification can easily flip.
/// </summary>
public enum ClassificationConfidence
{
    /// <summary>Fewer than 20 hands — no classification attempted.</summary>
    None = 0,
    /// <summary>20–49 hands — classification is tentative, expect it to change.</summary>
    Low = 1,
    /// <summary>50–199 hands — reasonable but not definitive.</summary>
    Medium = 2,
    /// <summary>200+ hands — stable classification.</summary>
    High = 3,
}

/// <summary>Aggregate stats for one opponent, suitable for classification.</summary>
public sealed record OpponentStats(
    int Hands,
    int Vpip,
    int Pfr,
    int RfiOpportunity,
    int Rfi,
    int StealOpportunity,
    int Steal,
    int ThreeBetOpportunity,
    int ThreeBet,
    int FoldToThreeBetOpportunity,
    int FoldToThreeBet,
    int SawFlop,
    int CbetFlopOpportunity,
    int CbetFlop,
    int FoldToCbetFlopOpportunity,
    int FoldToCbetFlop,
    int WentToShowdown,
    int WonAtShowdown,
    int PostflopAggressive,
    int PostflopDecisions,
    int SqueezeOpportunity = 0,
    int Squeeze = 0,
    int CbetTurnOpportunity = 0,
    int CbetTurn = 0,
    int FoldToCbetTurnOpportunity = 0,
    int FoldToCbetTurn = 0,
    int CheckRaiseFlopOpportunity = 0,
    int CheckRaiseFlop = 0,
    int DonkBetFlopOpportunity = 0,
    int DonkBetFlop = 0,
    int ProbeBetTurnOpportunity = 0,
    int ProbeBetTurn = 0)
{
    public const int MinHandsForClassification = 20;

    public ClassificationConfidence Confidence => Hands switch
    {
        < MinHandsForClassification => ClassificationConfidence.None,
        < 50 => ClassificationConfidence.Low,
        < 200 => ClassificationConfidence.Medium,
        _ => ClassificationConfidence.High,
    };

    public decimal VpipRate => Hands > 0 ? (decimal)Vpip / Hands : 0;
    public decimal PfrRate => Hands > 0 ? (decimal)Pfr / Hands : 0;
    public decimal VpipPfrGap => VpipRate - PfrRate;
    public decimal? RfiRate => RfiOpportunity > 0 ? (decimal)Rfi / RfiOpportunity : null;
    public decimal? StealRate => StealOpportunity > 0 ? (decimal)Steal / StealOpportunity : null;
    public decimal ThreeBetRate => ThreeBetOpportunity > 0 ? (decimal)ThreeBet / ThreeBetOpportunity : 0;
    public decimal? FoldToThreeBetRate => FoldToThreeBetOpportunity > 0 ? (decimal)FoldToThreeBet / FoldToThreeBetOpportunity : null;
    public decimal? CbetFlopRate => CbetFlopOpportunity > 0 ? (decimal)CbetFlop / CbetFlopOpportunity : null;
    public decimal? FoldToCbetFlopRate => FoldToCbetFlopOpportunity > 0 ? (decimal)FoldToCbetFlop / FoldToCbetFlopOpportunity : null;
    public decimal AggressionFrequency => PostflopDecisions > 0 ? (decimal)PostflopAggressive / PostflopDecisions : 0;
    public decimal WtsdRate => SawFlop > 0 ? (decimal)WentToShowdown / SawFlop : 0;
    public decimal? WsdRate => WentToShowdown > 0 ? (decimal)WonAtShowdown / WentToShowdown : null;
    public decimal? SqueezeRate => SqueezeOpportunity > 0 ? (decimal)Squeeze / SqueezeOpportunity : null;
    public decimal? CbetTurnRate => CbetTurnOpportunity > 0 ? (decimal)CbetTurn / CbetTurnOpportunity : null;
    public decimal? FoldToCbetTurnRate => FoldToCbetTurnOpportunity > 0 ? (decimal)FoldToCbetTurn / FoldToCbetTurnOpportunity : null;
    public decimal? CheckRaiseFlopRate => CheckRaiseFlopOpportunity > 0 ? (decimal)CheckRaiseFlop / CheckRaiseFlopOpportunity : null;
    public decimal? DonkBetFlopRate => DonkBetFlopOpportunity > 0 ? (decimal)DonkBetFlop / DonkBetFlopOpportunity : null;
    public decimal? ProbeBetTurnRate => ProbeBetTurnOpportunity > 0 ? (decimal)ProbeBetTurn / ProbeBetTurnOpportunity : null;

    /// <summary>
    /// Deterministic classification by thresholds. Order matters: maniac before LAG (superset),
    /// calling station before nit (VPIP overlap ruled out by gap), shark last (tightest criteria).
    /// </summary>
    public PlayerType Classify() => Classify(format: null);

    /// <summary>
    /// Classify with format-specific thresholds. Spin/3-max and HU use wider ranges
    /// because 3-handed play produces naturally higher VPIP/PFR. Cash games shift
    /// thresholds up by ~3-5pp because deeper stacks and no ICM widen normal ranges.
    /// </summary>
    public PlayerType Classify(Ranges.TableFormat? format, GameType? gameType = null)
    {
        if (Hands < MinHandsForClassification) return PlayerType.Unknown;

        var t = Thresholds.For(format, gameType);
        var vpip = VpipRate;
        var gap = VpipPfrGap;
        var pfrR = PfrRate;
        var af = AggressionFrequency;

        if (vpip > t.ManiacVpip && pfrR >= t.ManiacPfr) return PlayerType.Maniac;
        if (vpip > t.CallingStationVpip && gap > t.CallingStationGap && pfrR < t.CallingStationPfrMax) return PlayerType.CallingStation;
        if (vpip < t.NitVpip) return PlayerType.Nit;
        // Shark before LAG: shark is a balanced LAG subset with high aggression.
        if (vpip >= t.SharkVpipMin && vpip <= t.SharkVpipMax && gap <= t.SharkGap && af > t.SharkAf) return PlayerType.Shark;
        if (vpip > t.LagVpip && gap <= t.LagGap) return PlayerType.Lag;
        if (vpip >= t.TagVpipMin && vpip <= t.TagVpipMax && gap <= t.TagGap) return PlayerType.Tag;

        // Fallback: a player above the nit threshold whose gap exceeds TAG limits is passive
        // (cold-calls more than raises). A narrow gap that simply missed a primary archetype
        // is closest to TAG.
        return gap > t.TagGap ? PlayerType.CallingStation : PlayerType.Tag;
    }

    /// <summary>Classification threshold sets per table format family.</summary>
    private sealed record Thresholds(
        decimal ManiacVpip, decimal ManiacPfr,
        decimal CallingStationVpip, decimal CallingStationGap, decimal CallingStationPfrMax,
        decimal LagVpip, decimal LagGap,
        decimal NitVpip,
        decimal SharkVpipMin, decimal SharkVpipMax, decimal SharkGap, decimal SharkAf,
        decimal TagVpipMin, decimal TagVpipMax, decimal TagGap)
    {
        /// <summary>6-max thresholds (also used for unknown format).</summary>
        public static readonly Thresholds SixMax = new(
            ManiacVpip: 0.40m, ManiacPfr: 0.25m,
            CallingStationVpip: 0.25m, CallingStationGap: 0.12m, CallingStationPfrMax: 0.25m,
            LagVpip: 0.25m, LagGap: 0.12m,
            NitVpip: 0.15m,
            SharkVpipMin: 0.18m, SharkVpipMax: 0.28m, SharkGap: 0.06m, SharkAf: 0.40m,
            TagVpipMin: 0.15m, TagVpipMax: 0.25m, TagGap: 0.08m);

        /// <summary>Full ring (9-max) — tighter ranges, more players at the table.</summary>
        public static readonly Thresholds FullRing = new(
            ManiacVpip: 0.35m, ManiacPfr: 0.20m,
            CallingStationVpip: 0.20m, CallingStationGap: 0.10m, CallingStationPfrMax: 0.20m,
            LagVpip: 0.20m, LagGap: 0.10m,
            NitVpip: 0.10m,
            SharkVpipMin: 0.14m, SharkVpipMax: 0.22m, SharkGap: 0.05m, SharkAf: 0.40m,
            TagVpipMin: 0.10m, TagVpipMax: 0.20m, TagGap: 0.06m);

        /// <summary>Short-handed thresholds for Spin/3-max and heads-up — wider ranges.</summary>
        public static readonly Thresholds ShortHanded = new(
            ManiacVpip: 0.55m, ManiacPfr: 0.40m,
            CallingStationVpip: 0.40m, CallingStationGap: 0.20m, CallingStationPfrMax: 0.40m,
            LagVpip: 0.35m, LagGap: 0.18m,
            NitVpip: 0.25m,
            SharkVpipMin: 0.30m, SharkVpipMax: 0.45m, SharkGap: 0.08m, SharkAf: 0.40m,
            TagVpipMin: 0.25m, TagVpipMax: 0.38m, TagGap: 0.08m);

        /// <summary>Cash short-handed (HU/3-max) — same +3-5pp shift applied to the short-handed base.</summary>
        public static readonly Thresholds CashShortHanded = new(
            ManiacVpip: 0.60m, ManiacPfr: 0.43m,
            CallingStationVpip: 0.45m, CallingStationGap: 0.20m, CallingStationPfrMax: 0.43m,
            LagVpip: 0.40m, LagGap: 0.18m,
            NitVpip: 0.28m,
            SharkVpipMin: 0.34m, SharkVpipMax: 0.49m, SharkGap: 0.08m, SharkAf: 0.40m,
            TagVpipMin: 0.28m, TagVpipMax: 0.43m, TagGap: 0.08m);

        /// <summary>Cash 6-max — deeper stacks and no ICM shift normal play wider (+3-5pp on VPIP-based thresholds).</summary>
        public static readonly Thresholds CashSixMax = new(
            ManiacVpip: 0.45m, ManiacPfr: 0.28m,
            CallingStationVpip: 0.30m, CallingStationGap: 0.12m, CallingStationPfrMax: 0.28m,
            LagVpip: 0.30m, LagGap: 0.12m,
            NitVpip: 0.18m,
            SharkVpipMin: 0.22m, SharkVpipMax: 0.32m, SharkGap: 0.06m, SharkAf: 0.40m,
            TagVpipMin: 0.18m, TagVpipMax: 0.30m, TagGap: 0.08m);

        /// <summary>Cash full ring — same shift applied to the full ring base.</summary>
        public static readonly Thresholds CashFullRing = new(
            ManiacVpip: 0.40m, ManiacPfr: 0.23m,
            CallingStationVpip: 0.25m, CallingStationGap: 0.10m, CallingStationPfrMax: 0.23m,
            LagVpip: 0.25m, LagGap: 0.10m,
            NitVpip: 0.13m,
            SharkVpipMin: 0.18m, SharkVpipMax: 0.26m, SharkGap: 0.05m, SharkAf: 0.40m,
            TagVpipMin: 0.13m, TagVpipMax: 0.25m, TagGap: 0.06m);

        public static Thresholds For(Ranges.TableFormat? format, GameType? gameType = null)
        {
            var isCash = gameType == GameType.CashGame;
            return format switch
            {
                Ranges.TableFormat.SuperShortHanded or Ranges.TableFormat.HeadsUp => isCash ? CashShortHanded : ShortHanded,
                Ranges.TableFormat.FullRing => isCash ? CashFullRing : FullRing,
                _ => isCash ? CashSixMax : SixMax,
            };
        }
    }
}
