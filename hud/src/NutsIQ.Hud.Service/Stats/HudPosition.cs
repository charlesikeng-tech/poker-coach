using PokerCoach.Domain.Poker.Analysis;

namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Simplified position grouping for HUD display. Maps the 9-value <see cref="PokerPosition"/>
/// to 6 practical groups suitable for 6-max and full-ring tables.
/// </summary>
public enum HudPosition
{
    Ep = 0,  // UTG, UTG+1, UTG+2
    Mp = 1,  // Lojack, Hijack
    Co = 2,
    Btn = 3,
    Sb = 4,
    Bb = 5,
}

public static class HudPositionMapper
{
    public static HudPosition FromPokerPosition(PokerPosition position) => position switch
    {
        PokerPosition.Utg or PokerPosition.Utg1 or PokerPosition.Utg2 => HudPosition.Ep,
        PokerPosition.Lojack or PokerPosition.Hijack => HudPosition.Mp,
        PokerPosition.Cutoff => HudPosition.Co,
        PokerPosition.Button => HudPosition.Btn,
        PokerPosition.SmallBlind => HudPosition.Sb,
        PokerPosition.BigBlind => HudPosition.Bb,
        _ => HudPosition.Ep,
    };

    public static string Label(HudPosition position) => position switch
    {
        HudPosition.Ep => "EP",
        HudPosition.Mp => "MP",
        HudPosition.Co => "CO",
        HudPosition.Btn => "BTN",
        HudPosition.Sb => "SB",
        HudPosition.Bb => "BB",
        _ => "?",
    };
}
