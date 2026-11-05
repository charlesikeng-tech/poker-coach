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

    public static TableSnapshot ToSnapshot(ActiveTable table, IReadOnlyList<PlayerStats> stats) =>
        new(table.TableName, stats);

    public sealed record TableUpdateMessage(string Type, string Table, IReadOnlyList<PlayerStats> Players);
    public sealed record SessionUpdateMessage(string Type, SessionInfo Session);
    public sealed record InitialStateMessage(string Type, string? Hero, IReadOnlyList<TableSnapshot> Tables, SessionInfo? Session);
    public sealed record TableSnapshot(string Table, IReadOnlyList<PlayerStats> Players);
}
