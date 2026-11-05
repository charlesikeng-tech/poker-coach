using PokerCoach.Domain.Poker.Analysis;

namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Accumulates <see cref="OpponentHandFacts"/> hand-by-hand and computes <see cref="PlayerStats"/>
/// on demand. One instance per player. Not thread-safe — callers must synchronize.
/// </summary>
public sealed class PlayerStatsAccumulator
{
    private readonly string _playerName;
    private readonly PlayerStatCounts _counts = new();

    public PlayerStatsAccumulator(string playerName)
    {
        ArgumentException.ThrowIfNullOrEmpty(playerName);
        _playerName = playerName;
    }

    public string PlayerName => _playerName;
    public int Hands => _counts.Hands;

    /// <summary>Adds one hand's facts to the running totals.</summary>
    public void Add(OpponentHandFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!facts.HadDecision) return;

        _counts.Hands++;
        if (facts.Vpip) _counts.Vpip++;
        if (facts.Pfr) _counts.Pfr++;
        if (facts.RfiOpportunity) _counts.RfiOpportunity++;
        if (facts.Rfi) _counts.Rfi++;
        if (facts.StealOpportunity) _counts.StealOpportunity++;
        if (facts.Steal) _counts.Steal++;
        if (facts.ThreeBetOpportunity) _counts.ThreeBetOpportunity++;
        if (facts.ThreeBet) _counts.ThreeBet++;
        if (facts.FoldToThreeBetOpportunity) _counts.FoldToThreeBetOpportunity++;
        if (facts.FoldToThreeBet) _counts.FoldToThreeBet++;
        if (facts.SawFlop) _counts.SawFlop++;
        if (facts.CbetFlopOpportunity) _counts.CbetFlopOpportunity++;
        if (facts.CbetFlop) _counts.CbetFlop++;
        if (facts.FoldToCbetFlopOpportunity) _counts.FoldToCbetFlopOpportunity++;
        if (facts.FoldToCbetFlop) _counts.FoldToCbetFlop++;
        if (facts.WentToShowdown) _counts.WentToShowdown++;
        if (facts.WonAtShowdown) _counts.WonAtShowdown++;
        _counts.PostflopAggressive += facts.PostflopAggressive;
        _counts.PostflopDecisions += facts.PostflopDecisions;
        if (facts.SqueezeOpportunity) _counts.SqueezeOpportunity++;
        if (facts.Squeeze) _counts.Squeeze++;
        if (facts.CbetTurnOpportunity) _counts.CbetTurnOpportunity++;
        if (facts.CbetTurn) _counts.CbetTurn++;
        if (facts.FoldToCbetTurnOpportunity) _counts.FoldToCbetTurnOpportunity++;
        if (facts.FoldToCbetTurn) _counts.FoldToCbetTurn++;
        if (facts.CheckRaiseFlopOpportunity) _counts.CheckRaiseFlopOpportunity++;
        if (facts.CheckRaiseFlop) _counts.CheckRaiseFlop++;
        if (facts.DonkBetFlopOpportunity) _counts.DonkBetFlopOpportunity++;
        if (facts.DonkBetFlop) _counts.DonkBetFlop++;
        if (facts.ProbeBetTurnOpportunity) _counts.ProbeBetTurnOpportunity++;
        if (facts.ProbeBetTurn) _counts.ProbeBetTurn++;
    }

    /// <summary>Restores counts from a persisted snapshot (e.g. SQLite) instead of replaying hands.</summary>
    public void Restore(PlayerStatCounts counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        _counts.Hands = counts.Hands;
        _counts.Vpip = counts.Vpip;
        _counts.Pfr = counts.Pfr;
        _counts.RfiOpportunity = counts.RfiOpportunity;
        _counts.Rfi = counts.Rfi;
        _counts.StealOpportunity = counts.StealOpportunity;
        _counts.Steal = counts.Steal;
        _counts.ThreeBetOpportunity = counts.ThreeBetOpportunity;
        _counts.ThreeBet = counts.ThreeBet;
        _counts.FoldToThreeBetOpportunity = counts.FoldToThreeBetOpportunity;
        _counts.FoldToThreeBet = counts.FoldToThreeBet;
        _counts.SawFlop = counts.SawFlop;
        _counts.CbetFlopOpportunity = counts.CbetFlopOpportunity;
        _counts.CbetFlop = counts.CbetFlop;
        _counts.FoldToCbetFlopOpportunity = counts.FoldToCbetFlopOpportunity;
        _counts.FoldToCbetFlop = counts.FoldToCbetFlop;
        _counts.WentToShowdown = counts.WentToShowdown;
        _counts.WonAtShowdown = counts.WonAtShowdown;
        _counts.PostflopAggressive = counts.PostflopAggressive;
        _counts.PostflopDecisions = counts.PostflopDecisions;
        _counts.SqueezeOpportunity = counts.SqueezeOpportunity;
        _counts.Squeeze = counts.Squeeze;
        _counts.CbetTurnOpportunity = counts.CbetTurnOpportunity;
        _counts.CbetTurn = counts.CbetTurn;
        _counts.FoldToCbetTurnOpportunity = counts.FoldToCbetTurnOpportunity;
        _counts.FoldToCbetTurn = counts.FoldToCbetTurn;
        _counts.CheckRaiseFlopOpportunity = counts.CheckRaiseFlopOpportunity;
        _counts.CheckRaiseFlop = counts.CheckRaiseFlop;
        _counts.DonkBetFlopOpportunity = counts.DonkBetFlopOpportunity;
        _counts.DonkBetFlop = counts.DonkBetFlop;
        _counts.ProbeBetTurnOpportunity = counts.ProbeBetTurnOpportunity;
        _counts.ProbeBetTurn = counts.ProbeBetTurn;
    }

    /// <summary>Returns a snapshot of the raw counts, suitable for persistence.</summary>
    public PlayerStatCounts Snapshot() => new()
    {
        Hands = _counts.Hands,
        Vpip = _counts.Vpip,
        Pfr = _counts.Pfr,
        RfiOpportunity = _counts.RfiOpportunity,
        Rfi = _counts.Rfi,
        StealOpportunity = _counts.StealOpportunity,
        Steal = _counts.Steal,
        ThreeBetOpportunity = _counts.ThreeBetOpportunity,
        ThreeBet = _counts.ThreeBet,
        FoldToThreeBetOpportunity = _counts.FoldToThreeBetOpportunity,
        FoldToThreeBet = _counts.FoldToThreeBet,
        SawFlop = _counts.SawFlop,
        CbetFlopOpportunity = _counts.CbetFlopOpportunity,
        CbetFlop = _counts.CbetFlop,
        FoldToCbetFlopOpportunity = _counts.FoldToCbetFlopOpportunity,
        FoldToCbetFlop = _counts.FoldToCbetFlop,
        WentToShowdown = _counts.WentToShowdown,
        WonAtShowdown = _counts.WonAtShowdown,
        PostflopAggressive = _counts.PostflopAggressive,
        PostflopDecisions = _counts.PostflopDecisions,
        SqueezeOpportunity = _counts.SqueezeOpportunity,
        Squeeze = _counts.Squeeze,
        CbetTurnOpportunity = _counts.CbetTurnOpportunity,
        CbetTurn = _counts.CbetTurn,
        FoldToCbetTurnOpportunity = _counts.FoldToCbetTurnOpportunity,
        FoldToCbetTurn = _counts.FoldToCbetTurn,
        CheckRaiseFlopOpportunity = _counts.CheckRaiseFlopOpportunity,
        CheckRaiseFlop = _counts.CheckRaiseFlop,
        DonkBetFlopOpportunity = _counts.DonkBetFlopOpportunity,
        DonkBetFlop = _counts.DonkBetFlop,
        ProbeBetTurnOpportunity = _counts.ProbeBetTurnOpportunity,
        ProbeBetTurn = _counts.ProbeBetTurn,
    };

    /// <summary>Computes display-ready stats from the accumulated counts.</summary>
    public PlayerStats ToStats() => new(
        _playerName,
        _counts.Hands,
        Rate(_counts.Vpip, _counts.Hands),
        Rate(_counts.Pfr, _counts.Hands),
        Rate(_counts.Rfi, _counts.RfiOpportunity),
        Rate(_counts.Steal, _counts.StealOpportunity),
        Rate(_counts.ThreeBet, _counts.ThreeBetOpportunity),
        Rate(_counts.FoldToThreeBet, _counts.FoldToThreeBetOpportunity),
        Rate(_counts.CbetFlop, _counts.CbetFlopOpportunity),
        Rate(_counts.FoldToCbetFlop, _counts.FoldToCbetFlopOpportunity),
        Rate(_counts.WentToShowdown, _counts.SawFlop),
        Rate(_counts.WonAtShowdown, _counts.WentToShowdown),
        AggressionFactor(_counts.PostflopAggressive, _counts.PostflopDecisions),
        Rate(_counts.Squeeze, _counts.SqueezeOpportunity),
        Rate(_counts.CbetTurn, _counts.CbetTurnOpportunity),
        Rate(_counts.FoldToCbetTurn, _counts.FoldToCbetTurnOpportunity),
        Rate(_counts.CheckRaiseFlop, _counts.CheckRaiseFlopOpportunity),
        Rate(_counts.DonkBetFlop, _counts.DonkBetFlopOpportunity),
        Rate(_counts.ProbeBetTurn, _counts.ProbeBetTurnOpportunity));

    private static double? Rate(int count, int total) =>
        total == 0 ? null : Math.Round(100.0 * count / total, 1);

    private static double? AggressionFactor(int aggressive, int decisions)
    {
        var passive = decisions - aggressive;
        return passive == 0 ? null : Math.Round((double)aggressive / passive, 2);
    }
}
