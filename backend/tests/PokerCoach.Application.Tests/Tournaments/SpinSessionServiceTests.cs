using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tests.Tournaments;

public sealed class SpinSessionServiceTests
{
    private static TournamentFacts Spin(
        DateTimeOffset startedAt,
        decimal buyIn = 5m,
        decimal fee = 0.50m,
        int registeredPlayers = 3,
        int handCount = 20,
        decimal prizeWinnings = 0m,
        PokerRoom room = PokerRoom.Betclic)
    {
        return new TournamentFacts(
            Guid.NewGuid(),
            $"Spin €{buyIn + fee}",
            startedAt,
            "EUR",
            PrizePoolBuyIn: buyIn,
            BountyBuyIn: null,
            BuyInExcludingFee: buyIn,
            Fee: fee,
            registeredPlayers,
            handCount,
            [new EntryOutcome(prizeWinnings > 0 ? 1 : registeredPlayers, prizeWinnings, null)],
            room,
            SubFormat: TournamentSubFormat.Spin);
    }

    private static readonly DateTimeOffset T0 = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Empty_input_returns_empty()
    {
        var result = SpinSessionService.GroupSessions([]);
        Assert.Empty(result);
    }

    [Fact]
    public void Single_spin_creates_single_session()
    {
        var spins = new[] { Spin(T0, prizeWinnings: 15m) };
        var result = SpinSessionService.GroupSessions(spins);

        Assert.Single(result);
        var session = result[0];
        Assert.Equal(1, session.SpinCount);
        Assert.Equal(20, session.TotalHands);
        Assert.Equal(5.50m, session.AvgBuyIn);
        Assert.Equal(9.50m, session.NetMoney); // 15 - 5.50
        Assert.Equal(3, session.TableSize);
    }

    [Fact]
    public void Spins_within_gap_are_grouped()
    {
        var spins = new[]
        {
            Spin(T0, prizeWinnings: 0),
            Spin(T0.AddMinutes(5), prizeWinnings: 15m),
            Spin(T0.AddMinutes(10), prizeWinnings: 0),
        };

        var result = SpinSessionService.GroupSessions(spins);
        Assert.Single(result);
        Assert.Equal(3, result[0].SpinCount);
    }

    [Fact]
    public void Gap_over_30_minutes_splits_sessions()
    {
        var spins = new[]
        {
            Spin(T0),
            Spin(T0.AddMinutes(5)),
            Spin(T0.AddMinutes(45)), // > 30min gap from previous
            Spin(T0.AddMinutes(50)),
        };

        var result = SpinSessionService.GroupSessions(spins);
        Assert.Equal(2, result.Count);
        // Ordered by descending start time.
        Assert.Equal(2, result[0].SpinCount); // second session (45+50 min)
        Assert.Equal(2, result[1].SpinCount); // first session (0+5 min)
    }

    [Fact]
    public void Roi_and_itm_are_computed()
    {
        var spins = new[]
        {
            Spin(T0, prizeWinnings: 15m),   // won (ITM)
            Spin(T0.AddMinutes(5), prizeWinnings: 0m), // lost
            Spin(T0.AddMinutes(10), prizeWinnings: 15m), // won (ITM)
            Spin(T0.AddMinutes(15), prizeWinnings: 0m), // lost
        };

        var result = SpinSessionService.GroupSessions(spins);
        var session = result[0];
        Assert.Equal(4, session.SpinCount);

        // Total cost = 4 × 5.50 = 22.00
        // Total winnings = 30.00
        // Net = 8.00
        Assert.Equal(8.00m, session.NetMoney);
        // ROI = (30 - 22) / 22 × 100 = 36.4%
        Assert.Equal(36.4m, session.Roi);
        // ITM = 2/4 = 50%
        Assert.Equal(50.0m, session.Itm);
    }

    [Fact]
    public void Mixed_table_sizes_picks_most_common()
    {
        var spins = new[]
        {
            Spin(T0, registeredPlayers: 3),
            Spin(T0.AddMinutes(5), registeredPlayers: 3),
            Spin(T0.AddMinutes(10), registeredPlayers: 6),
        };

        var result = SpinSessionService.GroupSessions(spins);
        Assert.Equal(3, result[0].TableSize); // 3-max is most common
    }
}
