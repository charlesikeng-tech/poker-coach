using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Tests.Training;

public sealed class PostflopDrillTests
{
    private readonly Random _random = new(42);

    // ── TurnCardClassifier ──────────────────────────────────────────────

    [Fact]
    public void Blank_turn_on_dry_flop()
    {
        // Flop: K♠ 7♦ 2♣ (dry), Turn: 9♥ (gap 2 from 7 but different suit, gap 4 from K, far from 2).
        // Actually 9 is gap=2 from 7 → BringsDraws. Use a truly isolated card.
        // Flop: A♠ 8♦ 3♣ (dry), Turn: 5♥ (gap=3 from 8, gap=2 from 3 → BringsDraws). Need wider gaps.
        // Flop: A♠ 9♦ 2♣, Turn: 6♥ (gap=3 from 9, gap=4 from 2, gap=8 from A, diff suit).
        Card[] flop = [new(Rank.Ace, Suit.Spades), new(Rank.Nine, Suit.Diamonds), new(Rank.Two, Suit.Clubs)];
        var turn = new Card(Rank.Six, Suit.Hearts);

        var effect = TurnCardClassifier.Classify(flop, turn);

        Assert.Equal(TurnCardEffect.Blank, effect);
    }

    [Fact]
    public void Overcard_turn()
    {
        // Flop: 8♠ 5♦ 3♣, Turn: A♥ (overcard to all flop cards).
        Card[] flop = [new(Rank.Eight, Suit.Spades), new(Rank.Five, Suit.Diamonds), new(Rank.Three, Suit.Clubs)];
        var turn = new Card(Rank.Ace, Suit.Hearts);

        var effect = TurnCardClassifier.Classify(flop, turn);

        Assert.Equal(TurnCardEffect.Overcard, effect);
    }

    [Fact]
    public void Flush_completes_on_monotone_flop()
    {
        // Flop: J♠ T♠ 4♠ (monotone), Turn: 7♠ (4th spade).
        Card[] flop = [new(Rank.Jack, Suit.Spades), new(Rank.Ten, Suit.Spades), new(Rank.Four, Suit.Spades)];
        var turn = new Card(Rank.Seven, Suit.Spades);

        var effect = TurnCardClassifier.Classify(flop, turn);

        Assert.Equal(TurnCardEffect.DrawCompletes, effect);
    }

    [Fact]
    public void Straight_completes_on_connected_board()
    {
        // Flop: 9♠ 8♦ 6♣, Turn: 7♥ (completes the straight 6-7-8-9).
        Card[] flop = [new(Rank.Nine, Suit.Spades), new(Rank.Eight, Suit.Diamonds), new(Rank.Six, Suit.Clubs)];
        var turn = new Card(Rank.Seven, Suit.Hearts);

        var effect = TurnCardClassifier.Classify(flop, turn);

        Assert.Equal(TurnCardEffect.DrawCompletes, effect);
    }

    [Fact]
    public void Pairs_board()
    {
        // Flop: Q♠ T♦ 5♣, Turn: T♥ (pairs the ten).
        Card[] flop = [new(Rank.Queen, Suit.Spades), new(Rank.Ten, Suit.Diamonds), new(Rank.Five, Suit.Clubs)];
        var turn = new Card(Rank.Ten, Suit.Hearts);

        var effect = TurnCardClassifier.Classify(flop, turn);

        Assert.Equal(TurnCardEffect.PairsBoard, effect);
    }

    [Fact]
    public void Brings_draws_suit_match()
    {
        // Flop: K♠ 9♦ 3♥ (rainbow), Turn: J♠ (matches spade → two-tone, plus close rank).
        Card[] flop = [new(Rank.King, Suit.Spades), new(Rank.Nine, Suit.Diamonds), new(Rank.Three, Suit.Hearts)];
        var turn = new Card(Rank.Jack, Suit.Spades);

        var effect = TurnCardClassifier.Classify(flop, turn);

        Assert.Equal(TurnCardEffect.BringsDraws, effect);
    }

    // ── ReferenceBarrelRanges ───────────────────────────────────────────

    [Theory]
    [InlineData(BoardTexture.Dry, TurnCardEffect.Blank, true)]
    [InlineData(BoardTexture.Wet, TurnCardEffect.DrawCompletes, false)]
    public void Turn_frequency_is_within_bounds(BoardTexture texture, TurnCardEffect effect, bool ip)
    {
        var (frequency, _) = ReferenceBarrelRanges.ForTurn(texture, effect, ip);

        Assert.InRange(frequency, 0m, 1m);
    }

    [Fact]
    public void Dry_blank_ip_has_high_turn_barrel_frequency()
    {
        var (frequency, _) = ReferenceBarrelRanges.ForTurn(BoardTexture.Dry, TurnCardEffect.Blank, isInPosition: true);

        // Dry flop + blank turn + IP = should barrel often (≥ 65%).
        Assert.True(frequency >= 0.65m, $"Expected ≥ 65%, got {frequency:P1}");
    }

    [Fact]
    public void Wet_draw_completes_oop_has_low_turn_barrel_frequency()
    {
        var (frequency, _) = ReferenceBarrelRanges.ForTurn(BoardTexture.Wet, TurnCardEffect.DrawCompletes, isInPosition: false);

        // Wet flop + draw completes + OOP = should rarely barrel (≤ 15%).
        Assert.True(frequency <= 0.15m, $"Expected ≤ 15%, got {frequency:P1}");
    }

    [Theory]
    [InlineData(BoardTexture.Dry, TurnCardEffect.Blank, true)]
    [InlineData(BoardTexture.SemiWet, TurnCardEffect.Overcard, false)]
    public void River_frequency_is_lower_than_turn(BoardTexture texture, TurnCardEffect effect, bool ip)
    {
        var (turnFreq, _) = ReferenceBarrelRanges.ForTurn(texture, effect, ip);
        // Blank river = best case for river barrel.
        var (riverFreq, _) = ReferenceBarrelRanges.ForRiver(texture, effect, TurnCardEffect.Blank, ip);

        Assert.True(riverFreq <= turnFreq, $"River {riverFreq:P1} should be ≤ turn {turnFreq:P1}");
    }

    [Fact]
    public void River_draw_completes_slashes_frequency()
    {
        // Dry + Blank turn + DrawCompletes river OOP should be very low.
        var (frequency, _) = ReferenceBarrelRanges.ForRiver(BoardTexture.Dry, TurnCardEffect.Blank, TurnCardEffect.DrawCompletes, isInPosition: false);

        Assert.True(frequency <= 0.20m, $"Expected ≤ 20%, got {frequency:P1}");
    }

    [Fact]
    public void River_blank_on_good_runout_is_reasonable()
    {
        // Dry + Blank turn + Blank river IP should be a reasonable barrel frequency.
        var (frequency, _) = ReferenceBarrelRanges.ForRiver(BoardTexture.Dry, TurnCardEffect.Blank, TurnCardEffect.Blank, isInPosition: true);

        Assert.True(frequency >= 0.30m, $"Expected ≥ 30% on best runout IP, got {frequency:P1}");
    }

    [Fact]
    public void Decide_returns_bet_above_threshold()
    {
        Assert.Equal(BarrelDecision.Bet, ReferenceBarrelRanges.Decide(0.50m));
        Assert.Equal(BarrelDecision.Check, ReferenceBarrelRanges.Decide(0.30m));
        Assert.Equal(BarrelDecision.Bet, ReferenceBarrelRanges.Decide(0.45m));
        Assert.Equal(BarrelDecision.Check, ReferenceBarrelRanges.Decide(0.44m));
    }

    // ── PostflopDrill ───────────────────────────────────────────────────

    [Theory]
    [InlineData(TableFormat.HeadsUp)]
    [InlineData(TableFormat.SuperShortHanded)]
    [InlineData(TableFormat.SixMax)]
    [InlineData(TableFormat.FullRing)]
    public void DealTurn_produces_valid_spot(TableFormat format)
    {
        var spot = PostflopDrill.DealTurn(_random, format);

        Assert.Equal(PostflopStreet.Turn, spot.Street);
        Assert.Equal(format, spot.Format);
        Assert.Equal(3, spot.Flop.Count);
        Assert.Null(spot.River);
        Assert.Null(spot.RiverEffect);
        Assert.True(spot.ReferenceFrequency is >= 0m and <= 1m);

        // All cards are distinct.
        var allCards = new HashSet<Card> { spot.HeroFirst, spot.HeroSecond, spot.Turn };
        foreach (var card in spot.Flop) allCards.Add(card);
        Assert.Equal(6, allCards.Count); // 2 hero + 3 flop + 1 turn
    }

    [Theory]
    [InlineData(TableFormat.HeadsUp)]
    [InlineData(TableFormat.SixMax)]
    public void DealRiver_produces_valid_spot(TableFormat format)
    {
        var spot = PostflopDrill.DealRiver(_random, format);

        Assert.Equal(PostflopStreet.River, spot.Street);
        Assert.NotNull(spot.River);
        Assert.NotNull(spot.RiverEffect);

        var allCards = new HashSet<Card> { spot.HeroFirst, spot.HeroSecond, spot.Turn, spot.River.Value };
        foreach (var card in spot.Flop) allCards.Add(card);
        Assert.Equal(7, allCards.Count); // 2 hero + 3 flop + 1 turn + 1 river
    }

    [Fact]
    public void DealAny_produces_turn_or_river()
    {
        var streets = new HashSet<PostflopStreet>();
        for (var i = 0; i < 50; i++)
        {
            var spot = PostflopDrill.DealAny(new Random(i), TableFormat.SixMax);
            streets.Add(spot.Street);
        }

        Assert.Contains(PostflopStreet.Turn, streets);
        Assert.Contains(PostflopStreet.River, streets);
    }

    [Fact]
    public void IsCorrect_checks_against_expected()
    {
        var spot = PostflopDrill.DealTurn(_random, TableFormat.SixMax);

        Assert.True(PostflopDrill.IsCorrect(spot, spot.Expected));
        Assert.False(PostflopDrill.IsCorrect(spot, spot.Expected == BarrelDecision.Bet ? BarrelDecision.Check : BarrelDecision.Bet));
    }

    // ── River card classification ───────────────────────────────────────

    [Fact]
    public void River_pairs_board()
    {
        Card[] flop = [new(Rank.King, Suit.Spades), new(Rank.Seven, Suit.Diamonds), new(Rank.Two, Suit.Clubs)];
        var turn = new Card(Rank.Ten, Suit.Hearts);
        var river = new Card(Rank.Seven, Suit.Hearts); // Pairs the 7.

        var effect = PostflopDrill.ClassifyRiverEffect(flop, turn, river);

        Assert.Equal(TurnCardEffect.PairsBoard, effect);
    }

    [Fact]
    public void River_completes_flush()
    {
        // Flop: J♠ 4♠ 8♦, Turn: 9♠ (3 spades), River: 2♠ (4th spade → flush possible).
        Card[] flop = [new(Rank.Jack, Suit.Spades), new(Rank.Four, Suit.Spades), new(Rank.Eight, Suit.Diamonds)];
        var turn = new Card(Rank.Nine, Suit.Spades);
        var river = new Card(Rank.Two, Suit.Spades);

        var effect = PostflopDrill.ClassifyRiverEffect(flop, turn, river);

        Assert.Equal(TurnCardEffect.DrawCompletes, effect);
    }

    [Fact]
    public void River_overcard()
    {
        // Flop: Q♠ 8♦ 2♣, Turn: 6♥, River: A♣ (overcard, no straight: 2-6-8-Q-A too spread).
        Card[] flop = [new(Rank.Queen, Suit.Spades), new(Rank.Eight, Suit.Diamonds), new(Rank.Two, Suit.Clubs)];
        var turn = new Card(Rank.Six, Suit.Hearts);
        var river = new Card(Rank.Ace, Suit.Hearts);

        var effect = PostflopDrill.ClassifyRiverEffect(flop, turn, river);

        Assert.Equal(TurnCardEffect.Overcard, effect);
    }

    // ── HU IP fix ──────────────────────────────────────────────────────

    [Fact]
    public void HU_hero_is_always_in_position()
    {
        // In HU, the only opener is SB (= BTN), who acts last postflop → always IP.
        for (var i = 0; i < 20; i++)
        {
            var spot = PostflopDrill.DealTurn(new Random(i), TableFormat.HeadsUp);
            Assert.True(spot.IsInPosition, $"HU hero should be IP (seed {i})");
        }
    }

    // ── Two-tone flop + suited turn ─────────────────────────────────────

    [Fact]
    public void Two_tone_flop_plus_suited_turn_brings_draws()
    {
        // Flop: K♠ 8♠ 2♦ (two-tone spades), Turn: 5♠ (3rd spade → flush draw strong).
        Card[] flop = [new(Rank.King, Suit.Spades), new(Rank.Eight, Suit.Spades), new(Rank.Two, Suit.Diamonds)];
        var turn = new Card(Rank.Five, Suit.Spades);

        var effect = TurnCardClassifier.Classify(flop, turn);

        Assert.Equal(TurnCardEffect.BringsDraws, effect);
    }
}
