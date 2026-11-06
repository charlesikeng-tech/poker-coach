namespace PokerCoach.Domain.Poker.Ranges;

/// <summary>
/// The table a hand was played at, by its number of seats (not by how many were dealt in: a 9-max table
/// down to six players still plays full-ring positions). Values travel in the API and are persisted as
/// integers in training records — never renumber existing values.
/// </summary>
public enum TableFormat
{
    /// <summary>Five or six seats: UTG, HJ, CO, BTN, SB, BB.</summary>
    SixMax = 0,

    /// <summary>Seven seats or more: UTG, UTG+1, UTG+2, LJ, HJ, CO, BTN, SB, BB.</summary>
    FullRing = 1,

    /// <summary>Two seats (heads-up): BTN (= SB), BB.</summary>
    HeadsUp = 2,

    /// <summary>Three or four seats (super short-handed): BTN, SB, BB (+ CO at 4-max).</summary>
    SuperShortHanded = 3,
}

public static class TableFormats
{
    public static TableFormat Of(int maxSeats) => maxSeats switch
    {
        <= 2 => TableFormat.HeadsUp,
        <= 4 => TableFormat.SuperShortHanded,
        <= 6 => TableFormat.SixMax,
        _ => TableFormat.FullRing,
    };
}
