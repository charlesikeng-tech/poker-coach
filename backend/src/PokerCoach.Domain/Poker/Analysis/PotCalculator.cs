namespace PokerCoach.Domain.Poker.Analysis;

/// <summary>
/// Computes the pot at any point in a hand from the action list. Each <see cref="HandAction.Amount"/>
/// is the chips that action adds to the pot (a raise's increment, not its total). The pot before
/// any action is the running sum of all preceding amounts.
/// </summary>
public static class PotCalculator
{
    /// <summary>
    /// Find the pot fraction of the first <see cref="ActionKind.Bet"/> by <paramref name="player"/>
    /// on <paramref name="street"/>: the bet amount divided by the pot at that moment.
    /// Returns null when no such bet exists or the pot before it is zero.
    /// </summary>
    public static decimal? FirstBetFraction(IReadOnlyList<HandAction> actions, string player, Street street)
    {
        long pot = 0;
        foreach (var action in actions)
        {
            if (action.Street == street && action.Player == player && action.Kind == ActionKind.Bet)
            {
                // Clamped to 9.9999 to fit numeric(5,4); fractions above 10× pot are extreme overbets
                // with no analytical value beyond "very large".
                return pot > 0 ? Math.Min(Math.Round((decimal)action.Amount / pot, 4), 9.9999m) : null;
            }

            pot += action.Amount;
        }

        return null;
    }

    /// <summary>Sum of all amounts from the start up to (but not including) the first action on <paramref name="street"/>.</summary>
    public static long PotAtStreetStart(IReadOnlyList<HandAction> actions, Street street)
    {
        long pot = 0;
        foreach (var action in actions)
        {
            if (action.Street == street)
                break;
            pot += action.Amount;
        }

        return pot;
    }
}
