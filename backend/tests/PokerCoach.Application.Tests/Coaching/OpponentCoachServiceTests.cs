using PokerCoach.Application.Coaching;
using PokerCoach.Application.Opponents;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Coaching;

public sealed class OpponentCoachServiceTests
{
    [Fact]
    public void BuildFacts_includes_extended_postflop_stats()
    {
        var stats = new OpponentStats(
            Hands: 200, Vpip: 50, Pfr: 40,
            RfiOpportunity: 60, Rfi: 15,
            StealOpportunity: 30, Steal: 10,
            ThreeBetOpportunity: 40, ThreeBet: 8,
            FoldToThreeBetOpportunity: 20, FoldToThreeBet: 12,
            SawFlop: 80,
            CbetFlopOpportunity: 30, CbetFlop: 20,
            FoldToCbetFlopOpportunity: 25, FoldToCbetFlop: 10,
            WentToShowdown: 40, WonAtShowdown: 22,
            PostflopAggressive: 25, PostflopDecisions: 50,
            SqueezeOpportunity: 10, Squeeze: 3,
            CbetTurnOpportunity: 15, CbetTurn: 9,
            FoldToCbetTurnOpportunity: 12, FoldToCbetTurn: 6,
            CheckRaiseFlopOpportunity: 20, CheckRaiseFlop: 4,
            DonkBetFlopOpportunity: 18, DonkBetFlop: 5,
            ProbeBetTurnOpportunity: 8, ProbeBetTurn: 2);

        var detail = new OpponentDetail(
            Id: Guid.NewGuid(),
            OpponentName: "TestPlayer",
            Room: PokerRoom.Winamax,
            ScreenName: "hero",
            Stats: stats,
            Type: stats.Classify(TableFormat.SixMax),
            Note: null,
            Tags: [],
            FirstSeenAt: DateTimeOffset.UtcNow,
            LastSeenAt: DateTimeOffset.UtcNow,
            DistinctTournaments: 5,
            PredominantFormat: TableFormat.SixMax);

        var facts = OpponentCoachService.BuildFacts(detail);

        Assert.Contains("C-bet turn:", facts);
        Assert.Contains("Fold to c-bet turn:", facts);
        Assert.Contains("Check-raise flop:", facts);
        Assert.Contains("Donk bet flop:", facts);
        Assert.Contains("Probe bet turn:", facts);
        Assert.Contains("Squeeze:", facts);
    }

    [Fact]
    public void BuildFacts_shows_NA_for_stats_without_opportunities()
    {
        var stats = new OpponentStats(
            Hands: 50, Vpip: 15, Pfr: 10,
            RfiOpportunity: 20, Rfi: 5,
            StealOpportunity: 10, Steal: 3,
            ThreeBetOpportunity: 8, ThreeBet: 2,
            FoldToThreeBetOpportunity: 5, FoldToThreeBet: 3,
            SawFlop: 20,
            CbetFlopOpportunity: 8, CbetFlop: 5,
            FoldToCbetFlopOpportunity: 6, FoldToCbetFlop: 3,
            WentToShowdown: 10, WonAtShowdown: 5,
            PostflopAggressive: 8, PostflopDecisions: 15);
        // Extended stats default to 0 — all rates should be N/A.

        var detail = new OpponentDetail(
            Id: Guid.NewGuid(),
            OpponentName: "NitPlayer",
            Room: PokerRoom.Winamax,
            ScreenName: "hero",
            Stats: stats,
            Type: stats.Classify(TableFormat.SixMax),
            Note: null,
            Tags: [],
            FirstSeenAt: DateTimeOffset.UtcNow,
            LastSeenAt: DateTimeOffset.UtcNow,
            DistinctTournaments: 2);

        var facts = OpponentCoachService.BuildFacts(detail);

        // When opportunity is 0 the rate is null, Pct() should return "N/A".
        Assert.Contains("C-bet turn: N/A", facts);
        Assert.Contains("Squeeze: N/A", facts);
    }
}
