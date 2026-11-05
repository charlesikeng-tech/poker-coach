using PokerCoach.Domain.Poker;
using PokerCoach.HandHistories.Unibet;

namespace PokerCoach.HandHistories.Tests.Unibet;

public sealed class UnibetHandHistoryParserGoldenTests
{
    private readonly UnibetHandHistoryParser parser = new();

    // --- Hand parsing ---

    [Fact]
    public void Every_hand_is_accepted()
    {
        var result = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max));

        Assert.Empty(result.Errors);
        Assert.Equal(6, result.Hands.Count);
    }

    [Fact]
    public void Every_hand_balances_and_identifies_hero()
    {
        var hands = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands;

        Assert.All(hands, hand =>
        {
            Assert.Equal(hand.Actions.Sum(a => a.Amount), hand.TotalPot);
            Assert.Equal(hand.TotalPot, hand.Collections.Sum(c => c.Amount));
            Assert.NotNull(hand.HeroName);
            Assert.Contains("[Unibet_", hand.HeroName);
            Assert.Equal(2, hand.HeroCards.Count);
            Assert.Equal(GameType.Tournament, hand.GameType);
            Assert.NotNull(hand.BuyIn);
            Assert.Null(hand.Rake);
            Assert.Null(hand.Stakes);
            Assert.All(hand.Actions, action =>
                Assert.Contains(hand.Seats, seat => seat.PlayerName == action.PlayerName));
        });
    }

    [Fact]
    public void Reads_every_field_of_first_hand()
    {
        var hand = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands[0];

        Assert.Equal(PokerRoom.Unibet, hand.Room);
        Assert.Equal(GameType.Tournament, hand.GameType);
        Assert.Equal("1000000001", hand.ExternalHandId);
        Assert.Equal("90000001", hand.ExternalTournamentId);
        Assert.Equal(new HandBuyIn(4.65m, 0.35m, "EUR"), hand.BuyIn);
        Assert.Equal(3, hand.MaxSeats);
        Assert.True(hand.IsRealMoney);
        Assert.Equal(0, hand.Level);
        Assert.Null(hand.Ante);
        Assert.Equal(10, hand.SmallBlind);
        Assert.Equal(20, hand.BigBlind);
        Assert.Equal(new DateTimeOffset(2026, 3, 24, 8, 44, 12, TimeSpan.Zero), hand.StartedAt);
        Assert.Equal(5, hand.ButtonSeat); // Vilain2 seat 5
        Assert.Equal(3, hand.LineNumber); // After "=== HAND HISTORIES ===" header + blank line
        Assert.Null(hand.Rake);
        Assert.Null(hand.Stakes);
        Assert.Equal(15m, hand.TournamentPrizePool);

        Assert.Equal(3, hand.Seats.Count);
        Assert.Equal(new ParsedSeat(1, "Hero[Unibet_0000000000000000]", 500, null), hand.Seats[0]);
        Assert.Equal(new ParsedSeat(3, "Vilain1", 500, null), hand.Seats[1]);
        Assert.Equal(new ParsedSeat(5, "Vilain2", 500, null), hand.Seats[2]);

        Assert.Equal("Hero[Unibet_0000000000000000]", hand.HeroName);
        Assert.Equal([new Card(Rank.Five, Suit.Clubs), new Card(Rank.Queen, Suit.Spades)], hand.HeroCards);

        Assert.Equal(170, hand.TotalPot);
        Assert.Equal(5, hand.Board.Count);
        Assert.Equal(new Card(Rank.Four, Suit.Diamonds), hand.Board[0]);
    }

    [Fact]
    public void Showdown_hand_has_shown_cards()
    {
        var hand = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands[0];

        Assert.Equal(2, hand.ShownCards.Count);
        Assert.Equal("Vilain1", hand.ShownCards[0].PlayerName);
        Assert.Equal("A Pair of Deuces", hand.ShownCards[0].HandDescription);
        Assert.Equal([new Card(Rank.Two, Suit.Clubs), new Card(Rank.Jack, Suit.Hearts)], hand.ShownCards[0].Cards);
        Assert.Equal("Vilain2", hand.ShownCards[1].PlayerName);
        Assert.Equal("Two pairs, Aces up", hand.ShownCards[1].HandDescription);
    }

    [Fact]
    public void Fold_preflop_with_disconnected_noise()
    {
        // Hand 2: Hero folds, Vilain3 disconnects/reconnects, Vilain4 shoves & wins.
        var hand = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands[1];

        Assert.Equal("90000002", hand.ExternalTournamentId);
        Assert.Empty(hand.Board);
        Assert.Empty(hand.ShownCards);
        Assert.Equal(520, hand.TotalPot);
        Assert.Contains(hand.Actions, a => a.PlayerName == "Hero[Unibet_0000000000000000]" && a.Type == ParsedActionType.Fold);
    }

    [Fact]
    public void All_in_split_pot_with_uncalled_bet()
    {
        // Hand 3: Hero raises all-in, Vilain6 calls all-in (short), uncalled bet returned, split pot.
        var hand = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands[2];

        Assert.Equal("90000003", hand.ExternalTournamentId);
        Assert.Equal(5, hand.Board.Count); // Flop + turn + river shown after showdown
        // TotalPot = sum of all actions (665), not declared pot (210). Uncalled bet (455) is in collections.
        Assert.Equal(665, hand.TotalPot);

        // 3 collections: uncalled bet return (455) + 2 main pot split wins (105 each).
        Assert.Equal(3, hand.Collections.Count);
        Assert.Contains(hand.Collections, c => c.PlayerName == "Hero[Unibet_0000000000000000]" && c.Amount == 455);
        Assert.Contains(hand.Collections, c => c.PlayerName == "Hero[Unibet_0000000000000000]" && c.Amount == 105 && c.Kind == PotKind.Main);
        Assert.Contains(hand.Collections, c => c.PlayerName == "Vilain6" && c.Amount == 105 && c.Kind == PotKind.Main);
    }

    [Fact]
    public void Side_pot_with_eliminations_and_prize()
    {
        // Hand 4: 3-way all-in, main pot + side pot #1, 3 eliminations.
        var hand = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands[3];

        Assert.Equal("90000004", hand.ExternalTournamentId);
        Assert.Equal(20m, hand.TournamentPrizePool);
        Assert.Equal(1357, hand.TotalPot);

        Assert.Equal(2, hand.Collections.Count);
        Assert.Contains(hand.Collections, c => c.Kind == PotKind.Main && c.Amount == 321);
        Assert.Contains(hand.Collections, c => c.Kind == PotKind.Side && c.SidePotNumber == 1 && c.Amount == 1036);

        Assert.Equal(3, hand.Eliminations.Count);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain9" && e.FinishPosition == 3 && e.PrizeWinnings == null);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Hero[Unibet_0000000000000000]" && e.FinishPosition == 2 && e.PrizeWinnings == null);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain8" && e.FinishPosition == 1 && e.PrizeWinnings == 20m);
    }

    [Fact]
    public void Heads_up_shove_fold()
    {
        // Hand 5: HU, Hero shoves, Vilain7 folds.
        var hand = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands[4];

        Assert.Equal("90000005", hand.ExternalTournamentId);
        Assert.Equal(2, hand.Seats.Count);
        Assert.Equal(500, hand.TotalPot);
        Assert.Empty(hand.Board);
        Assert.Empty(hand.ShownCards);
        Assert.Contains(hand.Actions, a => a.PlayerName == "Hero[Unibet_0000000000000000]" && a.Type == ParsedActionType.Raise && a.IsAllIn);
        Assert.Contains(hand.Actions, a => a.PlayerName == "Vilain7" && a.Type == ParsedActionType.Fold);
    }

    [Fact]
    public void Hero_wins_tournament_with_elimination_and_prize()
    {
        // Hand 6: Hero wins, Vilain10 eliminated 2nd, Hero 1st with €30.
        var hand = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max)).Hands[5];

        Assert.Equal("90000006", hand.ExternalTournamentId);
        Assert.Equal(30m, hand.TournamentPrizePool);
        // TotalPot = sum of all actions (1500). Uncalled bet (130) is in collections.
        Assert.Equal(1500, hand.TotalPot);
        Assert.Equal(5, hand.Board.Count);

        Assert.Equal(2, hand.Eliminations.Count);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Vilain10" && e.FinishPosition == 2 && e.PrizeWinnings == null);
        Assert.Contains(hand.Eliminations, e => e.PlayerName == "Hero[Unibet_0000000000000000]" && e.FinishPosition == 1 && e.PrizeWinnings == 30m);

        // 2 collections: uncalled bet return (130) + main pot win (1370).
        Assert.Equal(2, hand.Collections.Count);
        Assert.Contains(hand.Collections, c => c.PlayerName == "Hero[Unibet_0000000000000000]" && c.Amount == 130);
        Assert.Contains(hand.Collections, c => c.PlayerName == "Hero[Unibet_0000000000000000]" && c.Amount == 1370);
    }

    // --- Tournament summary parser ---

    [Fact]
    public void Parses_all_tournament_summaries()
    {
        var summaryParser = new UnibetTournamentSummaryParser();
        var summaries = summaryParser.ParseAll(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3MaxSummaries));

        Assert.Equal(3, summaries.Count);
    }

    [Fact]
    public void Summary_has_correct_fields()
    {
        var summaryParser = new UnibetTournamentSummaryParser();
        var summaries = summaryParser.ParseAll(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3MaxSummaries));

        // First summary: hero 3rd, tournament 90000001.
        var s = summaries[0];
        Assert.Equal(PokerRoom.Unibet, s.Room);
        Assert.Equal("90000001", s.ExternalTournamentId);
        Assert.Equal(4.65m, s.PrizePoolBuyIn);
        Assert.Equal(0.35m, s.Fee);
        Assert.Equal("EUR", s.Currency);
        Assert.Equal(3, s.RegisteredPlayers);
        Assert.Equal(15.00m, s.PrizePool);
        Assert.Equal(new DateTimeOffset(2026, 3, 24, 8, 44, 12, TimeSpan.Zero), s.StartedAt);
        Assert.Equal("Unibet_0000000000000000", s.PlayerName);
        Assert.Single(s.Entries);
        Assert.Equal(3, s.Entries[0].FinishPosition);
        Assert.Null(s.Entries[0].PrizeWinnings);
    }

    [Fact]
    public void Summary_hero_wins_with_prize()
    {
        var summaryParser = new UnibetTournamentSummaryParser();
        var summaries = summaryParser.ParseAll(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3MaxSummaries));

        // Third summary: hero 1st with €30, tournament 90000006.
        var s = summaries[2];
        Assert.Equal("90000006", s.ExternalTournamentId);
        Assert.Equal(1, s.Entries[0].FinishPosition);
        Assert.Equal(30.00m, s.Entries[0].PrizeWinnings);
    }

    [Fact]
    public void Single_summary_parse_returns_first()
    {
        var summaryParser = new UnibetTournamentSummaryParser();
        var result = summaryParser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3MaxSummaries));

        Assert.NotNull(result.Summary);
        Assert.Empty(result.Errors);
        Assert.Equal("90000001", result.Summary.ExternalTournamentId);
    }

    // --- Inferred tournament summaries ---

    [Fact]
    public void Infers_tournament_summaries()
    {
        var result = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        // 6 hands across 6 tournaments; 3 have hero eliminations (hands 4, 5 has no elimination, hand 6).
        // Hand 1 (90000001): no elimination → skipped.
        // Hand 2 (90000002): no elimination → skipped.
        // Hand 3 (90000003): no elimination → skipped.
        // Hand 4 (90000004): Hero 2nd → inferred.
        // Hand 5 (90000005): no elimination → skipped.
        // Hand 6 (90000006): Hero 1st → inferred.
        Assert.Equal(2, summaries.Count);
    }

    [Fact]
    public void Inferred_summary_has_correct_fields()
    {
        var result = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        var s = summaries.First(s => s.ExternalTournamentId == "90000006");
        Assert.Equal(PokerRoom.Unibet, s.Room);
        Assert.Equal("Hero[Unibet_0000000000000000]", s.PlayerName);
        Assert.Equal(9.30m, s.PrizePoolBuyIn);
        Assert.Equal(0.70m, s.Fee);
        Assert.Equal("EUR", s.Currency);
        Assert.Equal(30m, s.PrizePool);
        Assert.Equal("sng", s.Mode);
        Assert.Equal("hyper", s.Speed);
        Assert.Single(s.Entries);
        Assert.Equal(1, s.Entries[0].FinishPosition);
        Assert.Equal(30m, s.Entries[0].PrizeWinnings);
    }

    [Fact]
    public void Inferred_summary_hero_loses()
    {
        var result = parser.Parse(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max));
        var summaries = parser.InferTournamentSummaries(result.Hands);

        var s = summaries.First(s => s.ExternalTournamentId == "90000004");
        Assert.Equal(2, s.Entries[0].FinishPosition);
        Assert.Null(s.Entries[0].PrizeWinnings);
        Assert.Equal(20m, s.PrizePool);
    }

    // --- Provider detection ---

    [Fact]
    public void Provider_detects_hand_history_file()
    {
        var provider = new UnibetHandHistoryProvider();
        var kind = provider.Detect(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3Max));
        Assert.Equal(HandHistoryFileKind.HandHistory, kind);
    }

    [Fact]
    public void Provider_detects_tournament_summary_file()
    {
        var provider = new UnibetHandHistoryProvider();
        var kind = provider.Detect(GoldenFiles.ReadUnibet(GoldenFiles.UnibetSpin3MaxSummaries));
        Assert.Equal(HandHistoryFileKind.TournamentSummary, kind);
    }

    [Fact]
    public void Provider_reads_table_sequence()
    {
        var provider = new UnibetHandHistoryProvider();
        Assert.True(provider.TryReadTableSequence("1000000001", out var seq));
        Assert.Equal("1000000001", seq!.TableKey);
        Assert.Equal(1000000001L, seq!.HandNumber);
    }
}
