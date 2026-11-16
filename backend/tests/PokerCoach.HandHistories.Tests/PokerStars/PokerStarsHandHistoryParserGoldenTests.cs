using PokerCoach.Domain.Poker;
using PokerCoach.HandHistories.PokerStars;

namespace PokerCoach.HandHistories.Tests.PokerStars;

/// <summary>
/// Golden tests for the PokerStars hand history parser. Expected values are derived independently from
/// manual analysis of the sample hands, not from the parser itself.
/// </summary>
public sealed class PokerStarsHandHistoryParserGoldenTests
{
    private readonly PokerStarsHandHistoryParser parser = new();

    [Theory]
    [InlineData(GoldenFiles.PokerStarsMtt8Max, 3)]
    [InlineData(GoldenFiles.PokerStarsSpin3Max, 4)]
    public void Every_hand_of_a_real_file_is_accepted(string fileName, int expectedHands)
    {
        var result = parser.Parse(GoldenFiles.ReadPokerStars(fileName));

        Assert.Empty(result.Errors);
        Assert.Equal(expectedHands, result.Hands.Count);
    }

    [Theory]
    [InlineData(GoldenFiles.PokerStarsMtt8Max)]
    [InlineData(GoldenFiles.PokerStarsSpin3Max)]
    public void Every_accepted_hand_balances_and_identifies_the_hero(string fileName)
    {
        var hands = parser.Parse(GoldenFiles.ReadPokerStars(fileName)).Hands;

        Assert.All(hands, hand =>
        {
            Assert.Equal(hand.TotalPot, hand.Actions.Sum(a => a.Amount));
            Assert.Equal(hand.TotalPot, hand.Collections.Sum(c => c.Amount));
            Assert.Equal("Hero", hand.HeroName);
            Assert.Equal(2, hand.HeroCards.Count);
            Assert.All(hand.Actions, action =>
                Assert.Contains(hand.Seats, seat => seat.PlayerName == action.PlayerName));
        });
    }

    // ── MTT 8-max hand #1: antes, side pot, hero elimination ──

    [Fact]
    public void Reads_every_field_of_a_hand_with_antes()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max)).Hands[0];

        Assert.Equal(PokerRoom.PokerStars, hand.Room);
        Assert.Equal(GameType.Tournament, hand.GameType);
        Assert.Equal("262723817623", hand.ExternalHandId);
        Assert.Equal("4045247136", hand.ExternalTournamentId);
        Assert.Equal(new HandBuyIn(45m, 5m, "EUR"), hand.BuyIn);
        Assert.Equal("4045247136 32", hand.TableName);
        Assert.Equal(8, hand.MaxSeats);
        Assert.True(hand.IsRealMoney);
        Assert.Equal(1, hand.Level); // Roman numeral I
        Assert.Equal(10, hand.Ante);
        Assert.Equal(50, hand.SmallBlind);
        Assert.Equal(100, hand.BigBlind);
        Assert.Equal(new DateTimeOffset(2026, 11, 15, 20, 18, 8, TimeSpan.FromHours(1)), hand.StartedAt);
        Assert.Equal(3, hand.ButtonSeat);
        Assert.Equal(8, hand.Seats.Count);
        Assert.Equal("Ad Jd", Cards(hand.HeroCards));
        Assert.Equal("7d 8c Qc 6h 6s", Cards(hand.Board));
    }

    [Fact]
    public void Reads_main_and_side_pot_collections()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max)).Hands[0];

        // Uncalled bet (1500) returned to Villain07 → collection.
        // Villain07 collected 2085 from side pot + 500 from main pot.
        // Total: 1500 + 2085 + 500 = 4085 chips (= invested).
        var villain07 = hand.Collections.Where(c => c.PlayerName == "Villain07").ToList();
        Assert.Equal(3, villain07.Count);
        Assert.Contains(villain07, c => c.Kind == PotKind.Side && c.Amount == 2085);
        Assert.Contains(villain07, c => c.Kind == PotKind.Main && c.Amount == 500);
        Assert.Contains(villain07, c => c.Amount == 1500); // Uncalled return.
    }

    [Fact]
    public void Records_hero_elimination()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max)).Hands[0];

        var elimination = Assert.Single(hand.Eliminations);
        Assert.Equal("Hero", elimination.PlayerName);
        Assert.Equal(491, elimination.FinishPosition);
    }

    [Fact]
    public void Reads_actions_with_correct_amounts()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max)).Hands[0];
        var actions = hand.Actions;

        // 8 antes of 10 + SB 50 + BB 100 + voluntary actions.
        Assert.Equal(new ParsedAction(1, Street.Preflop, "Villain01", ParsedActionType.PostAnte, 10, null, false), actions[0]);
        Assert.Equal(new ParsedAction(9, Street.Preflop, "Villain04", ParsedActionType.PostSmallBlind, 50, null, false), actions[8]);
        Assert.Equal(new ParsedAction(10, Street.Preflop, "Villain05", ParsedActionType.PostBigBlind, 100, null, false), actions[9]);

        // Hero: raises 5 to 105 and is all-in → already 0 in, adds 105.
        Assert.Equal(new ParsedAction(11, Street.Preflop, "Hero", ParsedActionType.Raise, 105, 105, true), actions[10]);

        // Villain07: raises 295 to 400 → already 0 in, adds 400.
        Assert.Equal(new ParsedAction(13, Street.Preflop, "Villain07", ParsedActionType.Raise, 400, 400, false), actions[12]);

        // Villain04: calls 350 → had 50 from SB, adds 350 more (total 400).
        Assert.Equal(new ParsedAction(17, Street.Preflop, "Villain04", ParsedActionType.Call, 350, null, false), actions[16]);
    }

    // ── MTT 8-max hand #2: deep play, river all-in ──

    [Fact]
    public void Reads_full_street_play_and_all_in_river()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max)).Hands[1];

        Assert.Equal("262723791004", hand.ExternalHandId);
        Assert.Equal("4c 5s As Ah 3s", Cards(hand.Board));
        Assert.Equal(20190, hand.TotalPot);

        // Villain07 all-in on river: "raises 4930 to 8240 and is all-in".
        var allIn = Assert.Single(hand.Actions, a => a is { Type: ParsedActionType.Raise, IsAllIn: true });
        Assert.Equal("Villain07", allIn.PlayerName);
        Assert.Equal(8240, allIn.RaiseTo);

        Assert.Equal(2, hand.ShownCards.Count);
        Assert.Equal("3h 3d", Cards(hand.ShownCards[0].Cards));
        Assert.Equal("a full house, Threes full of Aces", hand.ShownCards[0].HandDescription);
    }

    // ── MTT 8-max hand #3: split pot ──

    [Fact]
    public void Reads_split_pot()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max)).Hands[2];

        Assert.Equal("262723773758", hand.ExternalHandId);
        Assert.Equal(2, hand.Collections.Where(c => c.Amount == 335).Count());
        Assert.Equal(670, hand.TotalPot);
    }

    // ── Spin 3-max: HU all-in with elimination ──

    [Fact]
    public void Reads_spin_hand_with_elimination()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsSpin3Max)).Hands[0];

        Assert.Equal("262722995861", hand.ExternalHandId);
        Assert.Equal("4047606617", hand.ExternalTournamentId);
        Assert.Equal(new HandBuyIn(9.30m, 0.70m, "EUR"), hand.BuyIn);
        Assert.Equal(3, hand.MaxSeats);
        Assert.Equal(4, hand.Level); // Roman numeral IV
        Assert.Null(hand.Ante); // No antes in this hand.
        Assert.Equal(30, hand.SmallBlind);
        Assert.Equal(60, hand.BigBlind);

        var elimination = Assert.Single(hand.Eliminations);
        Assert.Equal("Hero", elimination.PlayerName);
        Assert.Equal(2, elimination.FinishPosition);
    }

    // ── Spin 3-max: fold preflop (no showdown, uncalled bet) ──

    [Fact]
    public void Reads_fold_preflop_without_showdown()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsSpin3Max)).Hands[1];

        Assert.Equal("262722992589", hand.ExternalHandId);
        Assert.Empty(hand.Board);
        Assert.Empty(hand.ShownCards);

        // SB 30 + BB 60 = 90 invested. Uncalled 30 returned to Hero + Hero collected 60.
        Assert.Equal(90, hand.TotalPot);
        Assert.Equal(2, hand.Collections.Count);
    }

    // ── Spin 3-max: 3-player hand with villain elimination ──

    [Fact]
    public void Reads_three_player_hand_with_villain_elimination()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsSpin3Max)).Hands[2];

        Assert.Equal("262722947036", hand.ExternalHandId);
        Assert.Equal(3, hand.Seats.Count);

        var elimination = Assert.Single(hand.Eliminations);
        Assert.Equal("Villain02", elimination.PlayerName);
        Assert.Equal(3, elimination.FinishPosition);
    }

    // ── Spin 3-max: no-showdown pot with raise/fold ──

    [Fact]
    public void Reads_no_showdown_pot_on_turn()
    {
        var hand = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsSpin3Max)).Hands[3];

        Assert.Equal("262722955918", hand.ExternalHandId);
        Assert.Equal("5s Js 5d Ad", Cards(hand.Board)); // Four cards (no river).
        Assert.Empty(hand.ShownCards);

        // Limp 10 + BB 20 + turn bet 20 + raise to 60 + fold → uncalled 40 + collected 80.
        Assert.Equal(120, hand.TotalPot);
    }

    // ── Provider detection ──

    [Fact]
    public void Detect_identifies_pokerstars_hand_history()
    {
        var provider = new PokerStarsHandHistoryProvider();
        var content = GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max);

        Assert.Equal(HandHistoryFileKind.HandHistory, provider.Detect(content));
    }

    [Fact]
    public void Detect_identifies_pokerstars_with_transcript_header()
    {
        var provider = new PokerStarsHandHistoryProvider();
        var content = "Transcript for last 1 week of play\n\n*********** # 1 **************\n"
            + GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max);

        Assert.Equal(HandHistoryFileKind.HandHistory, provider.Detect(content));
    }

    [Fact]
    public void Detect_returns_unknown_for_other_content()
    {
        var provider = new PokerStarsHandHistoryProvider();
        Assert.Equal(HandHistoryFileKind.Unknown, provider.Detect("some random content"));
    }

    // ── InferTournamentSummaries ──

    [Fact]
    public void Infers_tournament_summary_from_hands()
    {
        var hands = parser.Parse(GoldenFiles.ReadPokerStars(GoldenFiles.PokerStarsMtt8Max)).Hands;

        var summaries = parser.InferTournamentSummaries(hands);

        var summary = Assert.Single(summaries);
        Assert.Equal("4045247136", summary.ExternalTournamentId);
        Assert.Equal("Hero", summary.PlayerName);
        Assert.Equal(45m, summary.PrizePoolBuyIn);
        Assert.Equal(5m, summary.Fee);
        Assert.Equal(491, summary.Entries[0].FinishPosition);
    }

    private static string Cards(IEnumerable<Card> cards) => string.Join(' ', cards);
}
