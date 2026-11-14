using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Tests.Training;

public sealed class RealBarrelSpotsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    // ── Turn barrel ─────────────────────────────────────────────────

    [Fact]
    public void Turn_dry_blank_ip_expects_bet()
    {
        // Dry flop (A♠ 9♦ 2♣), blank turn (6♥), hero BTN (IP), hero checked → missed.
        var row = BarrelRow(
            "AhKd",
            ["As", "9d", "2c", "6h"],
            PokerPosition.Button, PokerPosition.BigBlind,
            PostflopStreet.Turn, didBarrel: false);

        var spot = RealBarrelSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(PostflopStreet.Turn, spot.Spot.Street);
        Assert.Equal(BarrelDecision.Bet, spot.Expected);
        Assert.True(spot.Missed, "Dry + blank turn + IP: should barrel.");
        Assert.Equal(BoardTexture.Dry, spot.Spot.FlopTexture);
        Assert.Equal(TurnCardEffect.Blank, spot.Spot.TurnEffect);
    }

    [Fact]
    public void Turn_wet_draw_completes_oop_expects_check()
    {
        // Wet flop (J♠ T♠ 8♦), draw-completing turn (9♠, completes straight), hero SB (OOP).
        var row = BarrelRow(
            "AcKc",
            ["Js", "Ts", "8d", "9s"],
            PokerPosition.SmallBlind, PokerPosition.BigBlind,
            PostflopStreet.Turn, didBarrel: true);

        var spot = RealBarrelSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(BarrelDecision.Check, spot.Expected);
        Assert.True(spot.Missed, "Wet + draw completes + OOP: should check.");
    }

    // ── River barrel ────────────────────────────────────────────────

    [Fact]
    public void River_dry_blank_blank_ip_expects_bet()
    {
        // Dry flop, blank turn, blank river, IP → should triple barrel.
        // Flop: A♠ 9♦ 2♣, Turn: 6♥ (blank), River: 4♣ (blank on 4-card board).
        var row = BarrelRow(
            "AhKd",
            ["As", "9d", "2c", "6h", "4c"],
            PokerPosition.Button, PokerPosition.BigBlind,
            PostflopStreet.River, didBarrel: false);

        var spot = RealBarrelSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(PostflopStreet.River, spot.Spot.Street);
        Assert.NotNull(spot.Spot.RiverEffect);
        Assert.True(spot.Spot.ReferenceFrequency > 0m);
    }

    [Fact]
    public void River_draw_completes_slashes_frequency()
    {
        // Flop: K♠ 8♠ 2♦, Turn: 5♣ (blank), River: 3♠ (3rd spade = DrawCompletes).
        var row = BarrelRow(
            "AhQd",
            ["Ks", "8s", "2d", "5c", "3s"],
            PokerPosition.Cutoff, PokerPosition.BigBlind,
            PostflopStreet.River, didBarrel: false);

        var spot = RealBarrelSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(TurnCardEffect.DrawCompletes, spot.Spot.RiverEffect);
        // Draw completes on river should heavily reduce the barrel frequency.
        Assert.True(spot.Spot.ReferenceFrequency <= 0.30m,
            $"Expected ≤ 30% with DrawCompletes river, got {spot.Spot.ReferenceFrequency:P1}");
    }

    // ── Correct is not missed ───────────────────────────────────────

    [Fact]
    public void Hero_correct_barrel_is_not_missed()
    {
        // Dry + blank + IP, hero barreled → correct.
        var row = BarrelRow(
            "AhKd",
            ["As", "9d", "2c", "6h"],
            PokerPosition.Button, PokerPosition.BigBlind,
            PostflopStreet.Turn, didBarrel: true);

        var spot = RealBarrelSpots.From(row);

        Assert.NotNull(spot);
        Assert.Equal(BarrelDecision.Bet, spot.Expected);
        Assert.False(spot.Missed);
    }

    // ── Edge cases ──────────────────────────────────────────────────

    [Fact]
    public void Turn_with_insufficient_board_returns_null()
    {
        // Only 3 cards = not enough for turn.
        var row = BarrelRow("AhKd", ["As", "9d", "2c"],
            PokerPosition.Button, PokerPosition.BigBlind,
            PostflopStreet.Turn, didBarrel: false);

        Assert.Null(RealBarrelSpots.From(row));
    }

    [Fact]
    public void River_with_four_cards_returns_null()
    {
        // 4 cards = enough for turn but not river.
        var row = BarrelRow("AhKd", ["As", "9d", "2c", "6h"],
            PokerPosition.Button, PokerPosition.BigBlind,
            PostflopStreet.River, didBarrel: false);

        Assert.Null(RealBarrelSpots.From(row));
    }

    [Fact]
    public void Invalid_hero_cards_returns_null()
    {
        var row = BarrelRow("ZZ", ["As", "9d", "2c", "6h"],
            PokerPosition.Button, PokerPosition.BigBlind,
            PostflopStreet.Turn, didBarrel: false);

        Assert.Null(RealBarrelSpots.From(row));
    }

    // ── HU IP ───────────────────────────────────────────────────────

    [Fact]
    public void HU_hero_is_always_ip_for_barrel()
    {
        var row = BarrelRow("AhKd", ["Ks", "7d", "3c", "9h"],
            PokerPosition.SmallBlind, PokerPosition.BigBlind,
            PostflopStreet.Turn, didBarrel: true, format: TableFormat.HeadsUp);

        var spot = RealBarrelSpots.From(row);

        Assert.NotNull(spot);
        Assert.True(spot.Spot.IsInPosition, "HU: SB is BTN, always IP.");
    }

    // ── Helpers ─────────────────────────────────────────────────────

    private static RealBarrelRow BarrelRow(
        string heroCards,
        IReadOnlyList<string> board,
        PokerPosition heroPosition,
        PokerPosition callerPosition,
        PostflopStreet street,
        bool didBarrel,
        TableFormat format = TableFormat.SixMax) =>
        new(Guid.NewGuid(), Now.AddDays(-3), format, heroPosition, callerPosition, 30m, heroCards, board, street, didBarrel);
}
