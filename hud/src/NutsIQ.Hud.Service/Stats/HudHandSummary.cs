namespace NutsIQ.Hud.Service.Stats;

/// <summary>Compact representation of a completed hand for the mini-replayer.</summary>
public sealed record HudHandSummary(
    string HandId,
    string Table,
    long SmallBlind,
    long BigBlind,
    int ButtonSeat,
    string? Hero,
    IReadOnlyList<string> HeroCards,
    IReadOnlyList<string> Board,
    IReadOnlyList<HudHandPlayer> Players,
    IReadOnlyList<HudHandAction> Actions,
    IReadOnlyList<HudHandResult> Results);

public sealed record HudHandPlayer(string Name, int Seat, long Stack);

public sealed record HudHandAction(string Street, string Player, string Type, long Amount, bool AllIn);

public sealed record HudHandResult(string Player, long Amount);
