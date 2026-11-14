using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Tests.Training;

public sealed class RealCbetSpotsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    // ── From() basic conversion ──────────────────────────────────────

    [Fact]
    public void From_dry_flop_ip_produces_bet_expected()
    {
        // Dry flop (A♠ 9♦ 2♣), hero is BTN (IP vs BB caller), hero did NOT c-bet.
        var row = CbetRow("AhKd", ["As", "9d", "2c"], PokerPosition.Button, PokerPosition.BigBlind, didCbet: false);

        var spot = RealCbetSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(CbetDecision.Bet, spot.Expected);
        Assert.Equal(RealCbetAction.Check, spot.Actual);
        Assert.True(spot.Missed, "Dry board IP: should bet, hero checked.");
        Assert.Equal(BoardTexture.Dry, spot.Spot.Texture);
        Assert.True(spot.Spot.IsInPosition);
    }

    [Fact]
    public void From_wet_flop_oop_produces_check_expected()
    {
        // Wet flop: J♠ T♠ 9♦ (veryConnected totalGap=2, twoTone → Wet), hero SB (OOP in 6-max).
        var row = CbetRow("AcKc", ["Js", "Ts", "9d"], PokerPosition.SmallBlind, PokerPosition.BigBlind, didCbet: true);

        var spot = RealCbetSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(BoardTexture.Wet, spot.Spot.Texture);
        // Wet + OOP → reference frequency is 35% → Check expected.
        Assert.Equal(CbetDecision.Check, spot.Expected);
        Assert.Equal(RealCbetAction.Bet, spot.Actual);
        Assert.True(spot.Missed, "Wet board OOP: should check, hero bet.");
    }

    [Fact]
    public void From_hero_correct_is_not_missed()
    {
        // Dry flop IP, hero bet → correct.
        var row = CbetRow("AhKd", ["As", "9d", "2c"], PokerPosition.Button, PokerPosition.BigBlind, didCbet: true);

        var spot = RealCbetSpots.From(row);

        Assert.NotNull(spot);
        Assert.False(spot.Missed);
    }

    // ── IP/OOP ──────────────────────────────────────────────────────

    [Fact]
    public void HU_hero_sb_is_in_position()
    {
        var row = CbetRow("AhKd", ["Ks", "7d", "3c"], PokerPosition.SmallBlind, PokerPosition.BigBlind,
            didCbet: true, format: TableFormat.HeadsUp);

        var spot = RealCbetSpots.From(row);

        Assert.NotNull(spot);
        Assert.True(spot.Spot.IsInPosition, "HU: SB is BTN, acts last postflop.");
    }

    [Fact]
    public void SixMax_hero_sb_vs_bb_is_oop()
    {
        var row = CbetRow("AhKd", ["Ks", "7d", "3c"], PokerPosition.SmallBlind, PokerPosition.BigBlind,
            didCbet: true, format: TableFormat.SixMax);

        var spot = RealCbetSpots.From(row);

        Assert.NotNull(spot);
        Assert.False(spot.Spot.IsInPosition, "SB acts before BB postflop in non-HU.");
    }

    // ── Edge cases ──────────────────────────────────────────────────

    [Fact]
    public void From_invalid_hero_cards_returns_null()
    {
        var row = CbetRow("XX", ["As", "9d", "2c"], PokerPosition.Button, PokerPosition.BigBlind, didCbet: false);

        Assert.Null(RealCbetSpots.From(row));
    }

    [Fact]
    public void From_insufficient_board_returns_null()
    {
        var row = CbetRow("AhKd", ["As", "9d"], PokerPosition.Button, PokerPosition.BigBlind, didCbet: false);

        Assert.Null(RealCbetSpots.From(row));
    }

    [Fact]
    public void From_unreadable_board_card_returns_null()
    {
        var row = CbetRow("AhKd", ["As", "XX", "2c"], PokerPosition.Button, PokerPosition.BigBlind, didCbet: false);

        Assert.Null(RealCbetSpots.From(row));
    }

    [Fact]
    public void From_paired_flop_ip_expects_bet()
    {
        // Paired flop (K♠ K♦ 5♣), hero BTN IP → frequency ~85% → Bet.
        var row = CbetRow("AhQd", ["Ks", "Kd", "5c"], PokerPosition.Button, PokerPosition.BigBlind, didCbet: true);

        var spot = RealCbetSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(BoardTexture.Paired, spot.Spot.Texture);
        Assert.Equal(CbetDecision.Bet, spot.Expected);
        Assert.False(spot.Missed);
    }

    // ── Helpers ─────────────────────────────────────────────────────

    private static RealCbetRow CbetRow(
        string heroCards,
        IReadOnlyList<string> board,
        PokerPosition heroPosition,
        PokerPosition callerPosition,
        bool didCbet,
        TableFormat format = TableFormat.SixMax) =>
        new(Guid.NewGuid(), Now.AddDays(-3), format, heroPosition, callerPosition, 30m, heroCards, board, didCbet);
}
