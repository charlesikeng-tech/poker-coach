namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Per-position counters for one player. Tracks a focused subset of stats where positional
/// context matters most: VPIP, PFR, RFI, and Steal.
/// </summary>
public sealed class PositionalStatCounts
{
    public int Hands { get; set; }
    public int Vpip { get; set; }
    public int Pfr { get; set; }
    public int RfiOpportunity { get; set; }
    public int Rfi { get; set; }
    public int StealOpportunity { get; set; }
    public int Steal { get; set; }
}
