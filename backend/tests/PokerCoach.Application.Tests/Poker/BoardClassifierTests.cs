using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;

namespace PokerCoach.Application.Tests.Poker;

public sealed class BoardClassifierTests
{
    private static Card C(string text) => Card.TryParse(text, out var c) ? c : throw new ArgumentException(text);

    [Fact]
    public void K72_rainbow_is_dry()
    {
        Card[] flop = [C("Kh"), C("7d"), C("2c")];
        Assert.Equal(BoardTexture.Dry, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void A93_rainbow_is_dry()
    {
        Card[] flop = [C("As"), C("9d"), C("3c")];
        Assert.Equal(BoardTexture.Dry, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void QT5_two_tone_is_semi_wet()
    {
        // Two-tone + moderate connectivity.
        Card[] flop = [C("Qh"), C("Th"), C("5c")];
        Assert.Equal(BoardTexture.SemiWet, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void J87_rainbow_is_semi_wet()
    {
        // Rainbow but highly connected: gaps = 3+1 = 4 → connected.
        Card[] flop = [C("Jh"), C("8d"), C("7c")];
        Assert.Equal(BoardTexture.SemiWet, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void JT9_two_tone_is_wet()
    {
        // Very connected (gaps = 1+1 = 2) AND two-tone → wet.
        Card[] flop = [C("Jh"), C("Ts"), C("9h")];
        Assert.Equal(BoardTexture.Wet, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void Monotone_flop_is_wet()
    {
        Card[] flop = [C("8s"), C("5s"), C("2s")];
        Assert.Equal(BoardTexture.Wet, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void Paired_board_is_paired()
    {
        Card[] flop = [C("Kh"), C("Ks"), C("4d")];
        Assert.Equal(BoardTexture.Paired, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void Trips_board_is_trips()
    {
        Card[] flop = [C("8h"), C("8d"), C("8c")];
        Assert.Equal(BoardTexture.Trips, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void A23_rainbow_is_semi_wet_due_to_ace_low_straight()
    {
        // Ace-low straight draw: A-2-3, even rainbow, is connected.
        Card[] flop = [C("As"), C("2d"), C("3c")];
        Assert.Equal(BoardTexture.SemiWet, BoardClassifier.Classify(flop));
    }

    [Fact]
    public void Throws_on_wrong_card_count()
    {
        Card[] twoCards = [C("Ah"), C("Kh")];
        Assert.Throws<ArgumentException>(() => BoardClassifier.Classify(twoCards));
    }

    [Fact]
    public void Every_texture_is_reachable()
    {
        // Generate many random flops and confirm all textures appear.
        var rng = new Random(42);
        var seen = new HashSet<BoardTexture>();
        var deck = Enum.GetValues<Rank>()
            .SelectMany(r => Enum.GetValues<Suit>(), (r, s) => new Card(r, s))
            .ToArray();

        for (var i = 0; i < 5000 && seen.Count < 5; i++)
        {
            var cards = deck.OrderBy(_ => rng.Next()).Take(3).ToArray();
            seen.Add(BoardClassifier.Classify(cards));
        }

        Assert.Equal(5, seen.Count);
    }
}
