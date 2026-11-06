namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Mutable counters accumulated hand-by-hand for one player. Each field mirrors a boolean from
/// <see cref="PokerCoach.Domain.Poker.Analysis.OpponentHandFacts"/>; the accumulator increments
/// the counter when the boolean is true. Thread-safety is the caller's responsibility.
/// </summary>
public sealed class PlayerStatCounts
{
    public int Hands { get; set; }
    public int Vpip { get; set; }
    public int Pfr { get; set; }
    public int RfiOpportunity { get; set; }
    public int Rfi { get; set; }
    public int StealOpportunity { get; set; }
    public int Steal { get; set; }
    public int ThreeBetOpportunity { get; set; }
    public int ThreeBet { get; set; }
    public int FoldToThreeBetOpportunity { get; set; }
    public int FoldToThreeBet { get; set; }
    public int SawFlop { get; set; }
    public int CbetFlopOpportunity { get; set; }
    public int CbetFlop { get; set; }
    public int FoldToCbetFlopOpportunity { get; set; }
    public int FoldToCbetFlop { get; set; }
    public int WentToShowdown { get; set; }
    public int WonAtShowdown { get; set; }
    public int PostflopAggressive { get; set; }
    public int PostflopDecisions { get; set; }
    public int SqueezeOpportunity { get; set; }
    public int Squeeze { get; set; }
    public int CbetTurnOpportunity { get; set; }
    public int CbetTurn { get; set; }
    public int FoldToCbetTurnOpportunity { get; set; }
    public int FoldToCbetTurn { get; set; }
    public int CheckRaiseFlopOpportunity { get; set; }
    public int CheckRaiseFlop { get; set; }
    public int DonkBetFlopOpportunity { get; set; }
    public int DonkBetFlop { get; set; }
    public int ProbeBetTurnOpportunity { get; set; }
    public int ProbeBetTurn { get; set; }

    /// <summary>MaxSeats of the format where this player has been seen the most.</summary>
    public int PredominantMaxSeats { get; set; } = 6;
}
