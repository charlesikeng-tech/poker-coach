using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tests.Tournaments;

public sealed class SpinPerformanceServiceTests
{
    private static TournamentFacts Spin(
        decimal prizePoolBuyIn = 4.50m,
        decimal fee = 0.50m,
        int registeredPlayers = 3,
        decimal prizePool = 27m,
        decimal prizeWinnings = 0m)
    {
        return new TournamentFacts(
            Guid.NewGuid(),
            "Spin",
            new DateTimeOffset(2026, 11, 6, 10, 0, 0, TimeSpan.Zero),
            "EUR",
            PrizePoolBuyIn: prizePoolBuyIn,
            BountyBuyIn: null,
            BuyInExcludingFee: prizePoolBuyIn,
            Fee: fee,
            registeredPlayers,
            HandCount: 15,
            [new EntryOutcome(prizeWinnings > 0 ? 1 : registeredPlayers, prizeWinnings, null)],
            PokerRoom.Betclic,
            SubFormat: TournamentSubFormat.Spin,
            PrizePool: prizePool);
    }

    [Theory]
    [InlineData(27, 4.50, 3, 2)]       // 27 / (4.50 × 3) = 2x
    [InlineData(40.50, 4.50, 3, 3)]     // 40.50 / (4.50 × 3) = 3x
    [InlineData(67.50, 4.50, 3, 5)]     // 67.50 / (4.50 × 3) = 5x
    [InlineData(135, 4.50, 3, 10)]      // 135 / (4.50 × 3) = 10x
    [InlineData(337.50, 4.50, 3, 25)]   // 337.50 / (4.50 × 3) = 25x
    public void DeriveMultiplier_standard_tiers(decimal prizePool, decimal prizePoolBuyIn, int players, int expected)
    {
        var spin = Spin(prizePoolBuyIn: prizePoolBuyIn, registeredPlayers: players, prizePool: prizePool);
        Assert.Equal(expected, SpinPerformanceService.DeriveMultiplier(spin));
    }

    [Fact]
    public void DeriveMultiplier_returns_zero_when_no_prize_pool()
    {
        var spin = new TournamentFacts(
            Guid.NewGuid(), "Spin", null, "EUR",
            PrizePoolBuyIn: 4.50m, BountyBuyIn: null, BuyInExcludingFee: 4.50m, Fee: 0.50m,
            RegisteredPlayers: 3, HandCount: 15,
            Entries: [new EntryOutcome(3, 0m, null)],
            Room: PokerRoom.Betclic, SubFormat: TournamentSubFormat.Spin, PrizePool: null);

        Assert.Equal(0, SpinPerformanceService.DeriveMultiplier(spin));
    }

    [Fact]
    public void DeriveMultiplier_snaps_to_nearest_tier()
    {
        // 28 / (4.50 × 3) ≈ 2.07 → snaps to 2x
        var spin = Spin(prizePool: 28m);
        Assert.Equal(2, SpinPerformanceService.DeriveMultiplier(spin));

        // 58 / (4.50 × 3) ≈ 4.3 → snaps to 4x
        var spin4 = Spin(prizePool: 58m);
        Assert.Equal(4, SpinPerformanceService.DeriveMultiplier(spin4));
    }
}
