using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using static PokerCoach.Domain.Poker.Analysis.ActionKind;

namespace PokerCoach.Application.Tests.Statistics;

public sealed class PotCalculatorTests
{
    [Fact]
    public void Pot_at_flop_start_is_the_sum_of_preflop_actions()
    {
        var actions = Actions(
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200),
            Pre("Hero", Raise, 500),
            Pre("BB", Call, 300));

        Assert.Equal(1100, PotCalculator.PotAtStreetStart(actions, Street.Flop));
    }

    [Fact]
    public void Pot_at_flop_start_includes_antes()
    {
        var actions = Actions(
            Pre("P1", PostAnte, 25),
            Pre("P2", PostAnte, 25),
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200),
            Pre("P1", Raise, 500),
            Pre("P2", Fold),
            Pre("SB", Fold),
            Pre("BB", Call, 300));

        // 25 + 25 + 100 + 200 + 500 + 300 = 1150
        Assert.Equal(1150, PotCalculator.PotAtStreetStart(actions, Street.Flop));
    }

    [Fact]
    public void FirstBetFraction_of_a_cbet_is_bet_divided_by_pot()
    {
        // Pot = SB 100 + BB 200 + Hero raise 500 + BB call 300 = 1100
        // Hero bets 550 on the flop → 550 / 1100 = 0.5
        var actions = Actions(
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200),
            Pre("Hero", Raise, 500),
            Pre("SB", Fold),
            Pre("BB", Call, 300),
            Flop("BB", Check),
            Flop("Hero", Bet, 550));

        Assert.Equal(0.5m, PotCalculator.FirstBetFraction(actions, "Hero", Street.Flop));
    }

    [Fact]
    public void Small_cbet_is_a_third_of_pot()
    {
        // Pot preflop = 100 + 200 + 500 + 300 = 1100
        // Hero bets 366 ≈ 1100/3 → 0.3327
        var actions = Actions(
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200),
            Pre("Hero", Raise, 500),
            Pre("SB", Fold),
            Pre("BB", Call, 300),
            Flop("BB", Check),
            Flop("Hero", Bet, 366));

        var fraction = PotCalculator.FirstBetFraction(actions, "Hero", Street.Flop);
        Assert.NotNull(fraction);
        Assert.InRange(fraction.Value, 0.33m, 0.34m);
    }

    [Fact]
    public void Turn_bet_fraction_includes_flop_action_amounts()
    {
        // Pot preflop = 100 + 200 + 500 + 300 = 1100
        // Flop: check + bet 550 + call 550 = +1100 → pot before turn = 2200
        // Turn: check + hero bet 1500 → 1500/2200 ≈ 0.6818
        var actions = Actions(
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200),
            Pre("Hero", Raise, 500),
            Pre("SB", Fold),
            Pre("BB", Call, 300),
            Flop("BB", Check),
            Flop("Hero", Bet, 550),
            Flop("BB", Call, 550),
            Turn("BB", Check),
            Turn("Hero", Bet, 1500));

        var fraction = PotCalculator.FirstBetFraction(actions, "Hero", Street.Turn);
        Assert.NotNull(fraction);
        Assert.Equal(0.6818m, fraction.Value);
    }

    [Fact]
    public void Returns_null_when_player_did_not_bet_that_street()
    {
        var actions = Actions(
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200),
            Pre("Hero", Raise, 500),
            Pre("SB", Fold),
            Pre("BB", Call, 300),
            Flop("BB", Check),
            Flop("Hero", Check));

        Assert.Null(PotCalculator.FirstBetFraction(actions, "Hero", Street.Flop));
    }

    [Fact]
    public void Returns_null_when_no_actions_on_that_street()
    {
        var actions = Actions(
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200),
            Pre("Hero", Raise, 500),
            Pre("BB", Fold));

        Assert.Null(PotCalculator.FirstBetFraction(actions, "Hero", Street.Flop));
    }

    [Fact]
    public void Pot_at_street_start_for_preflop_is_zero()
    {
        var actions = Actions(
            Pre("SB", PostSmallBlind, 100),
            Pre("BB", PostBigBlind, 200));

        Assert.Equal(0, PotCalculator.PotAtStreetStart(actions, Street.Preflop));
    }

    private static HandAction Pre(string player, ActionKind kind, long amount = 0) => new(Street.Preflop, player, kind, amount, false);

    private static HandAction Flop(string player, ActionKind kind, long amount = 0) => new(Street.Flop, player, kind, amount, false);

    private static HandAction Turn(string player, ActionKind kind, long amount = 0) => new(Street.Turn, player, kind, amount, false);

    private static IReadOnlyList<HandAction> Actions(params HandAction[] actions) => actions;
}
