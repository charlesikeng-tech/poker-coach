using System.Text.Json;
using System.Text.Json.Serialization;
using NutsIQ.Hud.Service.Stats;
using NutsIQ.Hud.Service.Tables;

namespace NutsIQ.Hud.Service.Server;

/// <summary>JSON messages sent from the HUD service to connected clients.</summary>
public static class HudProtocol
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Serializes a table update to JSON for WebSocket broadcast.</summary>
    public static string TableUpdate(ActiveTable table, IReadOnlyList<PlayerStats> stats) =>
        JsonSerializer.Serialize(new TableUpdateMessage("tableUpdate", table.TableName, stats), JsonOptions);

    /// <summary>Serializes the initial state (all active tables) on client connection.</summary>
    public static string InitialState(string? heroName, IReadOnlyList<TableSnapshot> tables, SessionInfo? session) =>
        JsonSerializer.Serialize(new InitialStateMessage("init", heroName, tables, session), JsonOptions);

    /// <summary>Serializes a session update to JSON for WebSocket broadcast.</summary>
    public static string SessionUpdate(SessionInfo session) =>
        JsonSerializer.Serialize(new SessionUpdateMessage("sessionUpdate", session), JsonOptions);

    /// <summary>Serializes a completed hand summary for the mini-replayer.</summary>
    public static string HandComplete(HudHandSummary summary) =>
        JsonSerializer.Serialize(new HandCompleteMessage("handComplete", summary), JsonOptions);

    public static TableSnapshot ToSnapshot(ActiveTable table, IReadOnlyList<PlayerStats> stats) =>
        new(table.TableName, stats);

    /// <summary>Serializes all raw player stat counts for the sync endpoint.</summary>
    public static string StatsDump(IReadOnlyDictionary<string, PlayerStatCounts> snapshots) =>
        JsonSerializer.Serialize(
            snapshots.Select(kv => new PlayerStatCountsDto(kv.Key, kv.Value)).ToList(),
            JsonOptions);

    /// <summary>Serializes completed sessions as JSON for the /sessions endpoint.</summary>
    public static string SessionsDump(IReadOnlyList<SessionInfo> sessions) =>
        JsonSerializer.Serialize(sessions, JsonOptions);

    /// <summary>Serializes a leak alert to JSON for WebSocket broadcast.</summary>
    public static string LeakAlert(HudLeakAlert alert) =>
        JsonSerializer.Serialize(new LeakAlertMessage("leakAlert", alert.Stat.ToString(), alert.Direction.ToString(),
            Math.Round(alert.Rate * 100, 1), Math.Round(alert.RangeMin * 100, 1), Math.Round(alert.RangeMax * 100, 1)), JsonOptions);

    /// <summary>Serializes a session end recap for the companion panel.</summary>
    public static string SessionEnd(SessionInfo session, IReadOnlyList<HudLeakAlert> leaks) =>
        JsonSerializer.Serialize(new SessionEndMessage("sessionEnd", session,
            leaks.Select(a => new LeakAlertMessage("leakAlert", a.Stat.ToString(), a.Direction.ToString(),
                Math.Round(a.Rate * 100, 1), Math.Round(a.RangeMin * 100, 1), Math.Round(a.RangeMax * 100, 1))).ToList()), JsonOptions);

    public sealed record LeakAlertMessage(string Type, string Stat, string Direction, decimal Rate, decimal RangeMin, decimal RangeMax);
    public sealed record SessionEndMessage(string Type, SessionInfo Session, IReadOnlyList<LeakAlertMessage> Leaks);
    public sealed record HandCompleteMessage(string Type, HudHandSummary Hand);
    public sealed record TableUpdateMessage(string Type, string Table, IReadOnlyList<PlayerStats> Players);
    public sealed record SessionUpdateMessage(string Type, SessionInfo Session);
    public sealed record InitialStateMessage(string Type, string? Hero, IReadOnlyList<TableSnapshot> Tables, SessionInfo? Session);
    public sealed record TableSnapshot(string Table, IReadOnlyList<PlayerStats> Players);

    /// <summary>DTO for raw stat counts used by the HUD→Backend sync.</summary>
    public sealed record PlayerStatCountsDto(
        string Name,
        int Hands, int Vpip, int Pfr,
        int RfiOpportunity, int Rfi, int StealOpportunity, int Steal,
        int ThreeBetOpportunity, int ThreeBet, int FoldToThreeBetOpportunity, int FoldToThreeBet,
        int SawFlop, int CbetFlopOpportunity, int CbetFlop, int FoldToCbetFlopOpportunity, int FoldToCbetFlop,
        int WentToShowdown, int WonAtShowdown, int PostflopAggressive, int PostflopDecisions,
        int SqueezeOpportunity, int Squeeze,
        int CbetTurnOpportunity, int CbetTurn, int FoldToCbetTurnOpportunity, int FoldToCbetTurn,
        int CheckRaiseFlopOpportunity, int CheckRaiseFlop,
        int DonkBetFlopOpportunity, int DonkBetFlop,
        int ProbeBetTurnOpportunity, int ProbeBetTurn,
        int PredominantMaxSeats = 6)
    {
        public PlayerStatCountsDto(string name, PlayerStatCounts c) : this(
            name, c.Hands, c.Vpip, c.Pfr,
            c.RfiOpportunity, c.Rfi, c.StealOpportunity, c.Steal,
            c.ThreeBetOpportunity, c.ThreeBet, c.FoldToThreeBetOpportunity, c.FoldToThreeBet,
            c.SawFlop, c.CbetFlopOpportunity, c.CbetFlop, c.FoldToCbetFlopOpportunity, c.FoldToCbetFlop,
            c.WentToShowdown, c.WonAtShowdown, c.PostflopAggressive, c.PostflopDecisions,
            c.SqueezeOpportunity, c.Squeeze,
            c.CbetTurnOpportunity, c.CbetTurn, c.FoldToCbetTurnOpportunity, c.FoldToCbetTurn,
            c.CheckRaiseFlopOpportunity, c.CheckRaiseFlop,
            c.DonkBetFlopOpportunity, c.DonkBetFlop,
            c.ProbeBetTurnOpportunity, c.ProbeBetTurn,
            c.PredominantMaxSeats)
        { }
    }
}
