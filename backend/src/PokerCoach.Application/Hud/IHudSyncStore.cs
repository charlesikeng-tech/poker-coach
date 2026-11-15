namespace PokerCoach.Application.Hud;

/// <summary>
/// Opponent stats collected by the HUD sidecar, stored separately from import-derived stats to avoid
/// double counting when the same hand history files are both watched by the HUD and imported via the web app.
/// </summary>
public sealed record HudPlayerSnapshot(
    string OpponentName,
    string Room,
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
    int SqueezeOpportunity,
    int Squeeze,
    int CbetTurnOpportunity,
    int CbetTurn,
    int FoldToCbetTurnOpportunity,
    int FoldToCbetTurn,
    int CheckRaiseFlopOpportunity,
    int CheckRaiseFlop,
    int DonkBetFlopOpportunity,
    int DonkBetFlop,
    int ProbeBetTurnOpportunity,
    int ProbeBetTurn,
    int PredominantMaxSeats = 6);

/// <summary>Persists HUD-collected opponent stats (snapshot replacement, not additive).</summary>
public interface IHudSyncStore
{
    /// <summary>
    /// Replaces the HUD stats for the given user. Each player is upserted by (user_id, opponent_name);
    /// existing counters are overwritten with the snapshot values (the HUD sends cumulative totals).
    /// </summary>
    Task SyncAsync(Guid userId, IReadOnlyList<HudPlayerSnapshot> players, CancellationToken cancellationToken);
}
