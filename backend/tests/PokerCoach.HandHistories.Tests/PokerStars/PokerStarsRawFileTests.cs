using PokerCoach.HandHistories.PokerStars;

namespace PokerCoach.HandHistories.Tests.PokerStars;

/// <summary>
/// Tests the parser against the raw (non-anonymized) PokerStars sample file. Tests are skipped when the
/// sample is not available (CI, other machines).
/// </summary>
public sealed class PokerStarsRawFileTests
{
    private const string SamplePath = "/Users/charles.ikeng.ext/Desktop/pokerstars.txt";
    private readonly PokerStarsHandHistoryParser parser = new();

    [Fact]
    public void Parses_all_hands_from_real_sample()
    {
        if (!File.Exists(SamplePath))
        {
            return;
        }

        var content = File.ReadAllText(SamplePath);
        var result = parser.Parse(content);

        // The sample has 46 hands across three tournaments.
        Assert.Equal(46, result.Hands.Count);
        Assert.Empty(result.Errors);

        // Every hand balances.
        Assert.All(result.Hands, hand =>
        {
            Assert.Equal(hand.TotalPot, hand.Actions.Sum(a => a.Amount));
            Assert.Equal(hand.TotalPot, hand.Collections.Sum(c => c.Amount));
            Assert.Equal(2, hand.HeroCards.Count);
        });
    }

    [Fact]
    public void Covers_all_tournaments_in_sample()
    {
        if (!File.Exists(SamplePath))
        {
            return;
        }

        var hands = parser.Parse(File.ReadAllText(SamplePath)).Hands;
        var tournaments = hands.Select(h => h.ExternalTournamentId).Distinct().OrderBy(id => id).ToList();

        Assert.Equal(["4045247136", "4045247174", "4047606617"], tournaments);
    }

    [Fact]
    public void Detects_pokerstars_file_with_transcript_header()
    {
        if (!File.Exists(SamplePath))
        {
            return;
        }

        var provider = new PokerStarsHandHistoryProvider();
        Assert.Equal(HandHistoryFileKind.HandHistory, provider.Detect(File.ReadAllText(SamplePath)));
    }
}
