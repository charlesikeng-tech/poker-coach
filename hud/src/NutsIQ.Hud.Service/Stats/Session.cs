namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Snapshot of a playing session (current or completed). Stats are hero-only, session-scoped.
/// </summary>
public sealed record SessionInfo(
    string Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int Hands,
    IReadOnlyList<string> Tables,
    double? Vpip,
    double? Pfr,
    double? Af);
