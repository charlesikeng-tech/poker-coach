using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using static PokerCoach.Domain.Poker.Analysis.ActionKind;

namespace PokerCoach.Application.Tests.Statistics;

public sealed class OpponentFactsExtractorTests
{
    private static readonly string[] SixMax = ["P1", "P2", "P3", "P4", "P5", "Hero"];

    [Fact]
    public void An_opponent_who_raises_first_in_has_vpip_and_pfr()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Fold), Pre("P1", Fold), Pre("P2", Fold));

        Assert.True(facts["P3"].Vpip);
        Assert.True(facts["P3"].Pfr);
        Assert.True(facts["P3"].HadDecision);
        Assert.False(facts["P3"].ThreeBetOpportunity);
    }

    [Fact]
    public void An_opponent_who_calls_has_vpip_but_not_pfr()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 300));

        Assert.True(facts["P2"].Vpip);
        Assert.False(facts["P2"].Pfr);
    }

    [Fact]
    public void An_opponent_who_3bets_hero_has_3bet_opportunity_and_3bet()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Raise, 1400), Pre("P2", Fold),
            Pre("Hero", Fold));

        Assert.True(facts["P1"].ThreeBetOpportunity);
        Assert.True(facts["P1"].ThreeBet);
        Assert.True(facts["P1"].Vpip);
        Assert.True(facts["P1"].Pfr);
    }

    [Fact]
    public void An_opponent_facing_one_raise_who_folds_has_3bet_opportunity_but_no_3bet()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Fold), Pre("P1", Fold), Pre("P2", Fold));

        Assert.True(facts["P4"].HadDecision);
        Assert.True(facts["P4"].ThreeBetOpportunity);
        Assert.False(facts["P4"].ThreeBet);
        Assert.False(facts["P4"].Vpip);
    }

    [Fact]
    public void An_opponent_who_folds_preflop_does_not_see_the_flop()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 300),
            new HandAction(Street.Flop, "P2", Check, 0, false),
            new HandAction(Street.Flop, "Hero", Bet, 400, false),
            new HandAction(Street.Flop, "P2", Fold, 0, false));

        Assert.False(facts["P3"].SawFlop);
        Assert.True(facts["P2"].SawFlop);
        Assert.False(facts["P2"].WentToShowdown);
    }

    [Fact]
    public void Postflop_aggression_counts_bets_and_raises()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 300),
            new HandAction(Street.Flop, "P2", Check, 0, false),
            new HandAction(Street.Flop, "Hero", Bet, 400, false),
            new HandAction(Street.Flop, "P2", Raise, 800, false),
            new HandAction(Street.Flop, "Hero", Call, 800, false),
            new HandAction(Street.Turn, "P2", Bet, 1000, false),
            new HandAction(Street.Turn, "Hero", Fold, 0, false));

        Assert.Equal(2, facts["P2"].PostflopAggressive);
        Assert.True(facts["P2"].PostflopDecisions >= 3);
    }

    [Fact]
    public void Showdown_is_counted_when_opponent_remains_until_the_end()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 300),
            new HandAction(Street.Flop, "P2", Check, 0, false),
            new HandAction(Street.Flop, "Hero", Bet, 400, false),
            new HandAction(Street.Flop, "P2", Call, 400, false),
            new HandAction(Street.Turn, "P2", Check, 0, false),
            new HandAction(Street.Turn, "Hero", Check, 0, false),
            new HandAction(Street.River, "P2", Check, 0, false),
            new HandAction(Street.River, "Hero", Check, 0, false));

        Assert.True(facts["P2"].SawFlop);
        Assert.True(facts["P2"].WentToShowdown);
    }

    [Fact]
    public void Hero_is_never_in_the_opponent_facts()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Call, 500), Pre("P1", Fold), Pre("P2", Fold));

        Assert.False(facts.ContainsKey("Hero"));
    }

    [Fact]
    public void An_opponent_who_squeezes_after_a_raise_and_a_call_has_squeeze_opportunity_and_squeeze()
    {
        // P3 raises, Hero calls, P4 re-raises (squeeze)
        var facts = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("Hero", Call, 500),
            Pre("P4", Raise, 1600), Pre("P5", Fold),
            Pre("P1", Fold), Pre("P2", Fold),
            Pre("P3", Fold), Pre("Hero", Fold));

        Assert.True(facts["P4"].SqueezeOpportunity);
        Assert.True(facts["P4"].Squeeze);

        // P3 raises, Hero calls, P5 just calls (no squeeze)
        var callOnly = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("Hero", Call, 500),
            Pre("P4", Fold), Pre("P5", Call, 500),
            Pre("P1", Fold), Pre("P2", Fold));

        Assert.True(callOnly["P5"].SqueezeOpportunity);
        Assert.False(callOnly["P5"].Squeeze);
    }

    [Fact]
    public void Players_who_only_post_blinds_and_get_walked_are_excluded()
    {
        var facts = Extract(
            [
                .. SixMax.Select(p => new HandAction(Street.Preflop, p, PostAnte, 25, false)),
                new HandAction(Street.Preflop, "P1", PostSmallBlind, 100, false),
                new HandAction(Street.Preflop, "P2", PostBigBlind, 200, false),
            ],
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Fold), Pre("P1", Fold));

        Assert.DoesNotContain("P2", facts.Keys);
    }

    [Fact]
    public void Opponent_who_cbets_flop_and_bets_turn_has_cbet_turn()
    {
        // P3 raises preflop, Hero calls. P3 bets flop (cbet), Hero calls. P3 bets turn (2nd barrel).
        var facts = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Call, 500), Pre("P1", Fold), Pre("P2", Fold),
            new HandAction(Street.Flop, "Hero", Check, 0, false),
            new HandAction(Street.Flop, "P3", Bet, 600, false),
            new HandAction(Street.Flop, "Hero", Call, 600, false),
            new HandAction(Street.Turn, "Hero", Check, 0, false),
            new HandAction(Street.Turn, "P3", Bet, 1200, false),
            new HandAction(Street.Turn, "Hero", Fold, 0, false));

        Assert.True(facts["P3"].CbetFlopOpportunity);
        Assert.True(facts["P3"].CbetFlop);
        Assert.True(facts["P3"].CbetTurnOpportunity);
        Assert.True(facts["P3"].CbetTurn);
    }

    [Fact]
    public void Opponent_who_cbets_flop_and_checks_turn_has_cbet_turn_opportunity_but_no_cbet_turn()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Call, 500), Pre("P1", Fold), Pre("P2", Fold),
            new HandAction(Street.Flop, "Hero", Check, 0, false),
            new HandAction(Street.Flop, "P3", Bet, 600, false),
            new HandAction(Street.Flop, "Hero", Call, 600, false),
            new HandAction(Street.Turn, "Hero", Check, 0, false),
            new HandAction(Street.Turn, "P3", Check, 0, false));

        Assert.True(facts["P3"].CbetTurnOpportunity);
        Assert.False(facts["P3"].CbetTurn);
    }

    [Fact]
    public void Opponent_folds_to_hero_turn_cbet_has_fold_to_cbet_turn()
    {
        // Hero raises preflop, P2 calls. Hero bets flop (cbet), P2 calls. Hero bets turn, P2 folds.
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 500),
            new HandAction(Street.Flop, "P2", Check, 0, false),
            new HandAction(Street.Flop, "Hero", Bet, 600, false),
            new HandAction(Street.Flop, "P2", Call, 600, false),
            new HandAction(Street.Turn, "P2", Check, 0, false),
            new HandAction(Street.Turn, "Hero", Bet, 1200, false),
            new HandAction(Street.Turn, "P2", Fold, 0, false));

        Assert.True(facts["P2"].FoldToCbetTurnOpportunity);
        Assert.True(facts["P2"].FoldToCbetTurn);
    }

    [Fact]
    public void Opponent_who_check_raises_flop_has_check_raise_flop()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 500),
            new HandAction(Street.Flop, "P2", Check, 0, false),
            new HandAction(Street.Flop, "Hero", Bet, 600, false),
            new HandAction(Street.Flop, "P2", Raise, 1500, false),
            new HandAction(Street.Flop, "Hero", Fold, 0, false));

        Assert.True(facts["P2"].CheckRaiseFlopOpportunity);
        Assert.True(facts["P2"].CheckRaiseFlop);
    }

    [Fact]
    public void Opponent_who_donk_bets_flop_into_pfr_has_donk_bet()
    {
        // Hero raises preflop, P2 calls. P2 leads into Hero on the flop (donk bet).
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 500),
            new HandAction(Street.Flop, "P2", Bet, 400, false),
            new HandAction(Street.Flop, "Hero", Call, 400, false));

        Assert.True(facts["P2"].DonkBetFlopOpportunity);
        Assert.True(facts["P2"].DonkBetFlop);
    }

    [Fact]
    public void Opponent_who_checks_flop_when_not_pfr_has_donk_opportunity_but_no_donk()
    {
        var facts = Extract(
            Blinds(),
            Pre("P3", Fold), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Raise, 500), Pre("P1", Fold), Pre("P2", Call, 500),
            new HandAction(Street.Flop, "P2", Check, 0, false),
            new HandAction(Street.Flop, "Hero", Bet, 400, false),
            new HandAction(Street.Flop, "P2", Call, 400, false));

        Assert.True(facts["P2"].DonkBetFlopOpportunity);
        Assert.False(facts["P2"].DonkBetFlop);
    }

    [Fact]
    public void Opponent_probe_bets_turn_after_pfr_checks_back_flop()
    {
        // P3 raises preflop, Hero calls, P2 calls. P2 checks flop, P3 (PFR) checks flop.
        // Turn: P2 bets (probe bet — PFR showed weakness).
        var facts = Extract(
            Blinds(),
            Pre("P3", Raise, 500), Pre("P4", Fold), Pre("P5", Fold),
            Pre("Hero", Call, 500), Pre("P1", Fold), Pre("P2", Call, 500),
            new HandAction(Street.Flop, "Hero", Check, 0, false),
            new HandAction(Street.Flop, "P2", Check, 0, false),
            new HandAction(Street.Flop, "P3", Check, 0, false),
            new HandAction(Street.Turn, "Hero", Check, 0, false),
            new HandAction(Street.Turn, "P2", Bet, 800, false),
            new HandAction(Street.Turn, "P3", Fold, 0, false),
            new HandAction(Street.Turn, "Hero", Fold, 0, false));

        Assert.True(facts["P2"].ProbeBetTurnOpportunity);
        Assert.True(facts["P2"].ProbeBetTurn);
        // P3 was the PFR, should not have probe opportunity
        Assert.False(facts["P3"].ProbeBetTurnOpportunity);
    }

    private static IReadOnlyDictionary<string, OpponentHandFacts> Extract(HandAction[] forced, params HandAction[] actions) =>
        OpponentFactsExtractor.Extract(new HandForAnalysis(
            6,
            200,
            "Hero",
            SixMax.Select((p, i) => new SeatState(i + 1, p, 20_000)).ToList(),
            [.. forced, .. actions],
            new Dictionary<string, long>()));

    private static HandAction Pre(string player, ActionKind kind, long amount = 0) =>
        new(Street.Preflop, player, kind, amount, false);

    private static HandAction[] Blinds() =>
    [
        .. SixMax.Select(p => new HandAction(Street.Preflop, p, PostAnte, 25, false)),
        new HandAction(Street.Preflop, "P1", PostSmallBlind, 100, false),
        new HandAction(Street.Preflop, "P2", PostBigBlind, 200, false),
    ];
}
