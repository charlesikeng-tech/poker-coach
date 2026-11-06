using PokerCoach.Domain.Poker;
using PokerCoach.HandHistories.Betclic;

namespace PokerCoach.HandHistories.Tests.Betclic;

public sealed class BetclicHandHistoryParserGoldenTests
{
    private readonly BetclicHandHistoryParser parser = new();

    [Fact]
    public void Every_hand_of_the_golden_file_is_accepted()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max));

        Assert.Empty(result.Errors);
        Assert.Equal(9, result.Hands.Count);
    }

    [Fact]
    public void Every_accepted_hand_balances_and_identifies_the_hero()
    {
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands;

        Assert.All(hands, hand =>
        {
            Assert.Equal(hand.Actions.Sum(a => a.Amount), hand.TotalPot);
            Assert.Equal(hand.TotalPot, hand.Collections.Sum(c => c.Amount) + (hand.Rake ?? 0));
            Assert.Equal("Hero", hand.HeroName);
            Assert.Equal(2, hand.HeroCards.Count);
            Assert.Equal(GameType.CashGame, hand.GameType);
            Assert.Null(hand.TournamentName);
            Assert.Null(hand.BuyIn);
            Assert.Equal(0, hand.Level);
            Assert.NotNull(hand.Stakes);
            Assert.All(hand.Actions, action => Assert.Contains(hand.Seats, seat => seat.PlayerName == action.PlayerName));
        });
    }

    [Fact]
    public void Reads_every_field_of_a_simple_hand()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands[0];

        Assert.Equal(PokerRoom.Betclic, hand.Room);
        Assert.Equal(GameType.CashGame, hand.GameType);
        Assert.Equal("01M4VENZVZXSTKSZR9K4G364P1", hand.ExternalHandId);
        Assert.Null(hand.TournamentName);
        Assert.Null(hand.ExternalTournamentId);
        Assert.Null(hand.BuyIn);
        Assert.Equal(6, hand.MaxSeats);
        Assert.True(hand.IsRealMoney);
        Assert.Equal(0, hand.Level);
        Assert.Null(hand.Ante);
        Assert.Equal(25, hand.SmallBlind);
        Assert.Equal(50, hand.BigBlind);
        Assert.Equal(new DateTimeOffset(2026, 10, 13, 20, 18, 52, TimeSpan.Zero), hand.StartedAt);
        Assert.Equal(5, hand.ButtonSeat);
        Assert.Equal(1, hand.LineNumber);
        Assert.Equal("0.25/0.5", hand.Stakes);
        Assert.Equal(0, hand.Rake);

        Assert.Equal(6, hand.Seats.Count);
        Assert.Equal(new ParsedSeat(1, "Vilain1", 5812, null), hand.Seats[0]);
        Assert.Equal(new ParsedSeat(2, "Hero", 8321, null), hand.Seats[1]);

        Assert.Equal("Hero", hand.HeroName);
        Assert.Equal([new Card(Rank.Six, Suit.Clubs), new Card(Rank.Jack, Suit.Hearts)], hand.HeroCards);

        Assert.Equal(75, hand.TotalPot);
        Assert.Empty(hand.Board);
        Assert.Empty(hand.ShownCards);
    }

    [Fact]
    public void Parses_raise_call_flop_and_rake()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands[1];

        Assert.Equal(30, hand.Rake);
        Assert.Equal(1100, hand.TotalPot);
        Assert.Equal(3, hand.Board.Count);
        Assert.Equal(new Card(Rank.Four, Suit.Spades), hand.Board[0]);

        var raises = hand.Actions.Where(a => a.Type == ParsedActionType.Raise).ToList();
        Assert.Single(raises);
        Assert.Equal(250, raises[0].RaiseTo);
    }

    [Fact]
    public void Parses_five_max_table_with_seat_gap()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands[3];

        Assert.Equal(5, hand.Seats.Count);
        Assert.DoesNotContain(hand.Seats, s => s.SeatNumber == 6);
    }

    [Fact]
    public void Parses_showdown_with_shown_cards()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands[4];

        Assert.Equal(2, hand.ShownCards.Count);
        Assert.Equal("Vilain8", hand.ShownCards[0].PlayerName);
        Assert.Equal("Two Pair", hand.ShownCards[0].HandDescription);
        Assert.Equal([new Card(Rank.Five, Suit.Diamonds), new Card(Rank.Five, Suit.Spades)], hand.ShownCards[0].Cards);
    }

    [Fact]
    public void Parses_all_in_with_hero_winning()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands[5];

        var allIns = hand.Actions.Where(a => a.IsAllIn).ToList();
        Assert.Single(allIns);
        Assert.Equal("Vilain20", allIns[0].PlayerName);

        Assert.Single(hand.Collections);
        Assert.Equal("Hero", hand.Collections[0].PlayerName);
        Assert.Equal(10485, hand.Collections[0].Amount);
        Assert.Equal(300, hand.Rake);
    }

    [Fact]
    public void Parses_side_pot()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands[6];

        Assert.Equal(3, hand.Collections.Count);
        Assert.Equal(PotKind.Main, hand.Collections[0].Kind);
        Assert.Equal("Vilain12", hand.Collections[0].PlayerName);
        Assert.Equal(11187, hand.Collections[0].Amount);
        Assert.Equal(PotKind.Side, hand.Collections[1].Kind);
        Assert.Equal(1, hand.Collections[1].SidePotNumber);
        Assert.Equal(1208, hand.Collections[1].Amount);
        Assert.Equal(PotKind.Single, hand.Collections[2].Kind);
        Assert.Equal("Vilain12", hand.Collections[2].PlayerName);
        Assert.Equal(747, hand.Collections[2].Amount);

        Assert.Equal(3, hand.ShownCards.Count);
        Assert.Equal("Straight Flush", hand.ShownCards[1].HandDescription);
    }

    [Fact]
    public void Combined_btn_hero_tag_is_parsed()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands[2];

        Assert.Equal("Hero", hand.HeroName);
        Assert.Equal(2, hand.ButtonSeat);
    }

    // --- Tournament golden tests ---

    [Fact]
    public void Every_tournament_hand_is_accepted()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko));

        Assert.Empty(result.Errors);
        Assert.Equal(27, result.Hands.Count);
    }

    [Fact]
    public void Every_tournament_hand_balances_and_identifies_hero()
    {
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands;

        Assert.All(hands, hand =>
        {
            Assert.Equal(hand.Actions.Sum(a => a.Amount), hand.TotalPot);
            Assert.Equal(hand.TotalPot, hand.Collections.Sum(c => c.Amount));
            Assert.Equal("Hero", hand.HeroName);
            Assert.Equal(2, hand.HeroCards.Count);
            Assert.Equal(GameType.Tournament, hand.GameType);
            Assert.Equal("Hyper Blast", hand.TournamentName);
            Assert.Equal("01M67M3300V17WMNQ60F4TT70J", hand.ExternalTournamentId);
            Assert.NotNull(hand.BuyIn);
            Assert.Null(hand.Rake);
            Assert.Null(hand.Stakes);
            Assert.All(hand.Actions, action =>
                Assert.Contains(hand.Seats, seat => seat.PlayerName == action.PlayerName));
        });
    }

    [Fact]
    public void Reads_every_field_of_first_tournament_hand()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands[0];

        Assert.Equal(PokerRoom.Betclic, hand.Room);
        Assert.Equal(GameType.Tournament, hand.GameType);
        Assert.Equal("01M68TE24AHP2YVFS3B7YNE6NY", hand.ExternalHandId);
        Assert.Equal("Hyper Blast", hand.TournamentName);
        Assert.Equal("01M67M3300V17WMNQ60F4TT70J", hand.ExternalTournamentId);
        Assert.Equal(new HandBuyIn(5.00m, 0m, "EUR"), hand.BuyIn);
        Assert.True(hand.IsRealMoney);
        Assert.Equal(0, hand.Level);
        Assert.Null(hand.Ante);
        Assert.Equal(10, hand.SmallBlind);
        Assert.Equal(20, hand.BigBlind);
        Assert.Equal(new DateTimeOffset(2026, 10, 31, 11, 10, 5, TimeSpan.Zero), hand.StartedAt);
        Assert.Equal(1, hand.ButtonSeat);
        Assert.Equal(1, hand.LineNumber);
        Assert.Null(hand.Rake);
        Assert.Null(hand.Stakes);

        Assert.Equal(4, hand.Seats.Count);
        Assert.Equal(new ParsedSeat(1, "Vilain1", 230, 2.50m), hand.Seats[0]);
        Assert.Equal(new ParsedSeat(2, "Hero", 250, 2.50m), hand.Seats[1]);
        Assert.Equal(new ParsedSeat(4, "Vilain2", 300, 2.50m), hand.Seats[2]);
        Assert.Equal(new ParsedSeat(5, "Vilain3", 2727, 6.10m), hand.Seats[3]);

        Assert.Equal("Hero", hand.HeroName);
        Assert.Equal([new Card(Rank.Nine, Suit.Diamonds), new Card(Rank.Nine, Suit.Spades)], hand.HeroCards);

        // MaxSeats = highest seat number (5).
        Assert.Equal(5, hand.MaxSeats);
        Assert.Equal(520, hand.TotalPot);
    }

    [Fact]
    public void Parses_tournament_side_pot_and_multiple_eliminations()
    {
        // Hand 1: 3-way all-in, main pot + 1st side pot, two players eliminated.
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands[1];

        Assert.True(hand.Collections.Count >= 2);
        Assert.Equal(PotKind.Main, hand.Collections[0].Kind);
        Assert.Equal(PotKind.Side, hand.Collections[1].Kind);
        Assert.Equal(1, hand.Collections[1].SidePotNumber);
    }

    [Fact]
    public void Parses_tournament_bb_posting_all_in()
    {
        // Hand with BB posting all-in (stack < BB): "Posts BB 10 and is all-in" (line 874 area).
        // That hand has a main pot + side pot with elimination.
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands;

        // Find the hand where a BB posts all-in (stack 10 < BB 20).
        var hand = hands.First(h =>
            h.Actions.Any(a => a.Type == ParsedActionType.PostBigBlind && a.IsAllIn));

        Assert.Contains(hand.Collections, c => c.Kind == PotKind.Main);
        Assert.Contains(hand.Collections, c => c.Kind == PotKind.Side);
    }

    [Fact]
    public void Parses_tournament_heads_up_with_combined_btn_sb_tag()
    {
        // Last hands in the file are heads-up: "[BTN SB Hero]" or "[BTN SB]".
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands;

        // Find a hand with exactly 2 seats.
        var huHand = hands.First(h => h.Seats.Count == 2);

        Assert.Equal(2, huHand.MaxSeats);
        Assert.Equal("Hero", huHand.HeroName);
        // In heads-up, BTN = SB.
        Assert.Equal(huHand.ButtonSeat,
            huHand.Seats.First(s => huHand.Actions.Any(a =>
                a.PlayerName == s.PlayerName && a.Type == ParsedActionType.PostSmallBlind)).SeatNumber);
    }

    [Fact]
    public void Tournament_bounty_values_are_parsed()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands[0];

        Assert.All(hand.Seats, seat => Assert.NotNull(seat.Bounty));
        Assert.Equal(6.10m, hand.Seats.First(s => s.PlayerName == "Vilain3").Bounty);
    }

    [Fact]
    public void Parses_hero_elimination_and_bounty_award()
    {
        // Hand 0: Hero (9d9s) loses to Vilain3 (TsTh), eliminated 24th.
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands[0];

        Assert.Single(hand.Eliminations);
        Assert.Equal("Hero", hand.Eliminations[0].PlayerName);
        Assert.Equal(24, hand.Eliminations[0].FinishPosition);

        Assert.Single(hand.BountyAwards);
        Assert.Equal("Vilain3", hand.BountyAwards[0].Winner);
        Assert.Equal("Hero", hand.BountyAwards[0].EliminatedPlayer);
        Assert.Equal(0.50m, hand.BountyAwards[0].Amount);
        Assert.Equal("EUR", hand.BountyAwards[0].Currency);
    }

    [Fact]
    public void Parses_multiple_eliminations_in_single_hand()
    {
        // Hand 1: 3-way all-in, Vilain4 finished 26th + Vilain5 finished 27th, two bounty awards.
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands[1];

        Assert.Equal(2, hand.Eliminations.Count);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain4" && e.FinishPosition == 26);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain5" && e.FinishPosition == 27);

        Assert.Equal(2, hand.BountyAwards.Count);
        Assert.All(hand.BountyAwards, b => Assert.Equal("Vilain3", b.Winner));
    }

    [Fact]
    public void Hands_without_elimination_have_empty_lists()
    {
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko)).Hands;

        // Most hands have no elimination.
        var noElim = hands.Where(h => h.Eliminations.Count == 0).ToList();
        Assert.True(noElim.Count > hands.Count / 2);
        Assert.All(noElim, h =>
        {
            Assert.Empty(h.Eliminations);
            Assert.Empty(h.BountyAwards);
        });
    }

    [Fact]
    public void Cash_game_hands_have_empty_elimination_lists()
    {
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands;

        Assert.All(hands, hand =>
        {
            Assert.Empty(hand.Eliminations);
            Assert.Empty(hand.BountyAwards);
        });
    }

    // --- Tournament with ante golden tests ---

    [Fact]
    public void Every_ante_hand_is_accepted()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSkoAnte));

        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Hands.Count);
    }

    [Fact]
    public void Ante_hand_has_ante_value_and_post_ante_actions()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSkoAnte)).Hands[0];

        Assert.Equal(140, hand.Ante);
        var anteActions = hand.Actions.Where(a => a.Type == ParsedActionType.PostAnte).ToList();
        Assert.Equal(6, anteActions.Count);
        Assert.All(anteActions, a => Assert.Equal(140, a.Amount));
    }

    [Fact]
    public void Ante_hand_balances()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSkoAnte)).Hands[0];

        Assert.Equal(hand.Actions.Sum(a => a.Amount), hand.TotalPot);
        Assert.Equal(hand.TotalPot, hand.Collections.Sum(c => c.Amount));
    }

    [Fact]
    public void Zero_ante_header_is_parsed_as_null()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSkoAnte)).Hands[1];

        Assert.Null(hand.Ante);
        Assert.DoesNotContain(hand.Actions, a => a.Type == ParsedActionType.PostAnte);
    }

    // --- Spin & Rush golden tests ---

    [Fact]
    public void Every_spin_hand_is_accepted()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush));

        Assert.Empty(result.Errors);
        Assert.Equal(5, result.Hands.Count);
    }

    [Fact]
    public void Every_spin_hand_balances_and_identifies_hero()
    {
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush)).Hands;

        Assert.All(hands, hand =>
        {
            Assert.Equal(hand.Actions.Sum(a => a.Amount), hand.TotalPot);
            Assert.Equal(hand.TotalPot, hand.Collections.Sum(c => c.Amount));
            Assert.Equal("Hero", hand.HeroName);
            Assert.Equal(GameType.Tournament, hand.GameType);
            Assert.Equal("Spin & Rush 10€", hand.TournamentName);
            Assert.NotNull(hand.BuyIn);
            Assert.Equal(new HandBuyIn(10.00m, 0m, "EUR"), hand.BuyIn);
            Assert.Null(hand.Rake);
            Assert.Null(hand.Stakes);
            Assert.All(hand.Actions, action =>
                Assert.Contains(hand.Seats, seat => seat.PlayerName == action.PlayerName));
        });
    }

    [Fact]
    public void Spin_reads_first_hand_fields()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush)).Hands[0];

        Assert.Equal(PokerRoom.Betclic, hand.Room);
        Assert.Equal("01M6CJGNSJCXZK45W577B9M8VD", hand.ExternalHandId);
        Assert.Equal("01M6CJ2QMSSY3GVXPXVEF8P4J4", hand.ExternalTournamentId);
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 22, 8, 40, TimeSpan.Zero), hand.StartedAt);
        Assert.Equal(80, hand.SmallBlind);
        Assert.Equal(160, hand.BigBlind);
        Assert.Null(hand.Ante);
        // Declared 120; NormalizeUncalledBetReturn adds the 100 excess (BB 160 - hero all-in 60).
        Assert.Equal(220, hand.TotalPot);

        Assert.Equal(2, hand.Seats.Count);
        Assert.Equal(new ParsedSeat(2, "Hero", 60, null), hand.Seats[0]);
        Assert.Equal(new ParsedSeat(3, "Vilain1", 1440, null), hand.Seats[1]);
    }

    [Fact]
    public void Spin_parses_finished_with_prize()
    {
        // Hand 0: Vilain1 finished 1st and wins 30.00 EUR, Hero finished 2nd.
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush)).Hands[0];

        Assert.Equal(2, hand.Eliminations.Count);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain1" && e.FinishPosition == 1 && e.PrizeWinnings == 30.00m);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Hero" && e.FinishPosition == 2 && e.PrizeWinnings == null);
    }

    [Fact]
    public void Spin_hand_has_prize_pool()
    {
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush)).Hands[0];

        Assert.Equal(30.00m, hand.TournamentPrizePool);
    }

    [Fact]
    public void Spin_3_player_side_pot_and_eliminations()
    {
        // Hand 3: 3-way all-in, main pot + 1st side pot, three eliminations.
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush)).Hands[3];

        Assert.Equal(3, hand.Seats.Count);
        Assert.Equal(3, hand.MaxSeats);
        Assert.True(hand.Collections.Count >= 2);
        Assert.Equal(PotKind.Main, hand.Collections[0].Kind);
        Assert.Equal(PotKind.Side, hand.Collections[1].Kind);
        Assert.Equal(1, hand.Collections[1].SidePotNumber);

        Assert.Equal(3, hand.Eliminations.Count);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain3" && e.FinishPosition == 1);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Hero" && e.FinishPosition == 2);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain2" && e.FinishPosition == 3);
    }

    [Fact]
    public void Spin_fold_preflop_hand()
    {
        // Hand 2: Hero folds SB preflop.
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush)).Hands[2];

        Assert.Equal(180, hand.TotalPot);
        Assert.Empty(hand.Board);
        Assert.Empty(hand.ShownCards);
        Assert.Contains(hand.Actions, a => a.PlayerName == "Hero" && a.Type == ParsedActionType.Fold);
    }

    [Fact]
    public void Spin_limp_shove_hand()
    {
        // Hand 4: Vilain4 limps, Hero shoves, Vilain4 folds.
        var hand = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush)).Hands[4];

        Assert.Equal(996, hand.TotalPot);
        Assert.Empty(hand.Board);
        Assert.Contains(hand.Actions, a => a.PlayerName == "Vilain4" && a.Type == ParsedActionType.Call);
        Assert.Contains(hand.Actions, a => a.PlayerName == "Hero" && a.Type == ParsedActionType.Raise && a.IsAllIn);
        Assert.Contains(hand.Actions, a => a.PlayerName == "Vilain4" && a.Type == ParsedActionType.Fold);
    }

    // --- Inferred tournament summary tests ---

    [Fact]
    public void Spin_infers_tournament_summaries()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // 3 distinct tournament IDs in the golden file, but one (01M6CHNZ435X...) has no finish line.
        Assert.Equal(2, summaries.Count);
    }

    [Fact]
    public void Spin_inferred_summary_has_correct_fields()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // Tournament 01M6CJ2QMSSY3GVXPXVEF8P4J4: 3 hands, Hero finishes 2nd, prize pool 30€.
        var summary = summaries.First(s => s.ExternalTournamentId == "01M6CJ2QMSSY3GVXPXVEF8P4J4");

        Assert.Equal(PokerRoom.Betclic, summary.Room);
        Assert.Equal("Spin & Rush 10€", summary.TournamentName);
        Assert.Equal("Hero", summary.PlayerName);
        Assert.Equal(10.00m, summary.PrizePoolBuyIn);
        Assert.Null(summary.BountyBuyIn);
        Assert.Equal(0m, summary.Fee);
        Assert.Equal("EUR", summary.Currency);
        Assert.Equal(30.00m, summary.PrizePool);
        Assert.Equal("spin", summary.Mode);
        Assert.Equal("hyper", summary.Speed);
        Assert.Equal(2, summary.RegisteredPlayers); // Only 2 players seen in the hands (HU file excerpt).
    }

    [Fact]
    public void Spin_inferred_summary_entry_has_hero_finish()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        var summary = summaries.First(s => s.ExternalTournamentId == "01M6CJ2QMSSY3GVXPXVEF8P4J4");
        Assert.Single(summary.Entries);
        var entry = summary.Entries[0];
        Assert.Equal(1, entry.EntryNumber);
        Assert.False(entry.LateRegistration);
        Assert.Equal(2, entry.FinishPosition);
        Assert.Null(entry.PrizeWinnings); // Hero finished 2nd with no prize in this Spin.
        Assert.Null(entry.BountyWinnings);
    }

    [Fact]
    public void Spin_inferred_summary_3_player_tournament()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // Tournament 01M6CJ2X5VB8...: 1 hand with 3 players, Hero finishes 2nd, prize pool 30€.
        var summary = summaries.First(s => s.ExternalTournamentId == "01M6CJ2X5VB8BQNAPTS96FXVPJ");

        Assert.Equal(3, summary.RegisteredPlayers);
        Assert.Equal(30.00m, summary.PrizePool);
        Assert.Single(summary.Entries);
        Assert.Equal(2, summary.Entries[0].FinishPosition);
        Assert.Null(summary.Entries[0].PrizeWinnings);
    }

    [Fact]
    public void Spin_inference_skips_tournament_without_hero_finish()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicSpinRush));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // Tournament 01M6CHNZ435X...: only hand 4 (fold, no eliminations) — no summary inferred.
        Assert.DoesNotContain(summaries, s => s.ExternalTournamentId == "01M6CHNZ435X39DSJZG1RZF1JK");
    }

    [Fact]
    public void Tournament_without_prize_pool_header_still_infers_summary()
    {
        // The SKO golden file has Game Mode: Tournament (no Prize pool: header).
        // Hero finishes 24th → summary should be inferred with PrizePool = 0.
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTournamentSko));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        Assert.Single(summaries);
        var summary = summaries[0];
        Assert.Equal("01M67M3300V17WMNQ60F4TT70J", summary.ExternalTournamentId);
        Assert.Equal("Hyper Blast", summary.TournamentName);
        Assert.Equal(24, summary.Entries[0].FinishPosition);
        Assert.Equal(0m, summary.PrizePool);
    }

    [Fact]
    public void Triad_3max_parses_without_errors()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTriad3Max));

        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Hands.Count);
    }

    [Fact]
    public void Triad_3max_bounty_awards_are_parsed()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTriad3Max));

        // Both hands have a bounty line: one also has "finished", one does not.
        Assert.All(result.Hands, h => Assert.NotEmpty(h.BountyAwards));
        Assert.Contains(result.Hands, h => h.BountyAwards.Any(b => b.EliminatedPlayer == "Hero"));
    }

    [Fact]
    public void Triad_3max_infers_both_summaries()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTriad3Max));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // Two distinct tournaments: one with "finished 295th", one with bounty-only elimination.
        Assert.Equal(2, summaries.Count);
    }

    [Fact]
    public void Triad_3max_with_finished_line_uses_mtt_position_as_registered_players()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTriad3Max));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // Tournament with "finished 295th": 3 players at the table, but 295 in the MTT field.
        var summary = summaries.First(s => s.ExternalTournamentId == "TRIAD3EUR");
        Assert.Equal(295, summary.RegisteredPlayers);
        Assert.Equal(295, summary.Entries[0].FinishPosition);
    }

    [Fact]
    public void Triad_3max_bounty_only_elimination_infers_summary()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicTriad3Max));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // Tournament without "finished" line: bounty line proves the hero was eliminated.
        var summary = summaries.First(s => s.ExternalTournamentId == "TRIAD10EUR");
        Assert.Equal("TRIAD - SMASH KO", summary.TournamentName);
        Assert.Equal(3, summary.RegisteredPlayers); // Table-level count (MTT position unknown).
        Assert.Equal(3, summary.Entries[0].FinishPosition);
        Assert.Null(summary.Entries[0].PrizeWinnings);
    }

    [Fact]
    public void Cash_game_hands_produce_no_inferred_summaries()
    {
        var result = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        Assert.Empty(summaries);
    }

    [Fact]
    public void Cash_game_hands_have_no_prize_pool()
    {
        var hands = parser.Parse(GoldenFiles.ReadBetclic(GoldenFiles.BetclicCash6Max)).Hands;

        Assert.All(hands, hand => Assert.Null(hand.TournamentPrizePool));
    }
}
