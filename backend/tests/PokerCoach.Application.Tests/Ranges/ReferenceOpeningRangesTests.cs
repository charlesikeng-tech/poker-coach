using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Ranges;

public sealed class ReferenceOpeningRangesTests
{
    /// <summary>Bands written by hand; push/fold is computed and tested in PushFoldNashTests.</summary>
    private static readonly StackBand[] Written = [StackBand.Short, StackBand.Mid, StackBand.Deep];

    [Theory]
    [InlineData("77", new[] { "77" })]
    [InlineData("QQ+", new[] { "QQ", "KK", "AA" })]
    [InlineData("99-77", new[] { "77", "88", "99" })]
    [InlineData("KTs+", new[] { "KTs", "KJs", "KQs" })]
    [InlineData("A5s-A3s", new[] { "A3s", "A4s", "A5s" })]
    [InlineData("T9o+", new[] { "T9o" })]
    [InlineData("AKo, AKs", new[] { "AKo", "AKs" })]
    public void Notation_expands_to_its_hands(string notation, string[] expected)
    {
        var hands = RangeNotation.Parse(notation).Select(h => h.ToString()).Order(StringComparer.Ordinal);

        Assert.Equal(expected.Order(StringComparer.Ordinal), hands);
    }

    [Theory]
    [InlineData("AK")]
    [InlineData("AAs")]
    [InlineData("A5s-K2s")]
    [InlineData("A5s-A2o")]
    [InlineData("Z9s")]
    public void Malformed_notation_fails_loudly(string notation)
    {
        Assert.Throws<FormatException>(() => RangeNotation.Parse(notation));
    }

    [Fact]
    public void Every_reference_open_rate_stays_inside_the_leak_reference_rate()
    {
        foreach (var band in Written)
        {
            foreach (var position in ReferenceOpeningRanges.Positions(TableFormat.FullRing))
            {
                var range = ReferenceOpeningRanges.For(band, TableFormat.FullRing, position);
                Assert.NotNull(range);
                var share = ReferenceOpeningRanges.ComboShare(range);
                var rate = ReferenceRanges.LowStakesMtt.Single(r => r.Stat == LeakStat.Rfi && r.Position == position);
                Assert.InRange(share, rate.Min, rate.Max);
            }
        }
    }

    [Fact]
    public void Ranges_widen_from_utg_to_the_button_and_with_depth()
    {
        foreach (var band in Written)
        {
            var shares = ReferenceOpeningRanges.Positions(TableFormat.FullRing)
                .Where(p => p != PokerPosition.SmallBlind)
                .Select(p => ReferenceOpeningRanges.ComboShare(ReferenceOpeningRanges.For(band, TableFormat.FullRing, p)!))
                .ToList();
            Assert.Equal(shares.Order(), shares);
        }

        var button = Written
            .Select(b => ReferenceOpeningRanges.ComboShare(ReferenceOpeningRanges.For(b, TableFormat.FullRing, PokerPosition.Button)!))
            .ToList();
        Assert.Equal(button.Order(), button);
    }

    [Theory]
    [InlineData(PokerPosition.Utg, 9, TableFormat.FullRing, PokerPosition.Utg)]
    [InlineData(PokerPosition.Utg1, 9, TableFormat.FullRing, PokerPosition.Utg1)]
    [InlineData(PokerPosition.Utg2, 9, TableFormat.FullRing, PokerPosition.Utg2)]
    [InlineData(PokerPosition.Utg, 8, TableFormat.FullRing, PokerPosition.Utg1)]
    [InlineData(PokerPosition.Utg1, 8, TableFormat.FullRing, PokerPosition.Utg2)]
    [InlineData(PokerPosition.Utg, 6, TableFormat.FullRing, PokerPosition.Lojack)]
    [InlineData(PokerPosition.Utg, 6, TableFormat.SixMax, PokerPosition.Utg)]
    [InlineData(PokerPosition.Utg, 5, TableFormat.SixMax, PokerPosition.Hijack)]
    [InlineData(PokerPosition.Utg, 4, TableFormat.SixMax, PokerPosition.Cutoff)]
    [InlineData(PokerPosition.Cutoff, 6, TableFormat.SixMax, PokerPosition.Cutoff)]
    [InlineData(PokerPosition.SmallBlind, 6, TableFormat.FullRing, PokerPosition.SmallBlind)]
    public void Seats_are_named_by_distance_to_the_button(PokerPosition position, int players, TableFormat format, PokerPosition expected)
    {
        Assert.Equal(expected, OpeningSeat.Canonical(position, players, format));
    }

    [Theory]
    [InlineData(6, TableFormat.SixMax)]
    [InlineData(5, TableFormat.SixMax)]
    [InlineData(8, TableFormat.FullRing)]
    [InlineData(9, TableFormat.FullRing)]
    public void Format_follows_the_seats_of_the_table(int maxSeats, TableFormat expected)
    {
        Assert.Equal(expected, TableFormats.Of(maxSeats));
    }

    // ── Small table (HU / 3-max) completeness and coherence ─────────────────

    [Theory]
    [InlineData(TableFormat.HeadsUp)]
    [InlineData(TableFormat.SuperShortHanded)]
    public void Every_small_table_position_band_stakes_has_a_range(TableFormat format)
    {
        foreach (var stakes in Enum.GetValues<StakesLevel>())
            foreach (var band in Written)
                foreach (var position in ReferenceOpeningRanges.Positions(format))
                {
                    var range = ReferenceOpeningRanges.For(band, format, position, stakesLevel: stakes);
                    Assert.True(range is not null && range.Count > 0,
                        $"Missing range: {format} {stakes} {band} {position}");
                }
    }

    [Fact]
    public void Small_table_ranges_widen_with_depth()
    {
        foreach (var format in new[] { TableFormat.HeadsUp, TableFormat.SuperShortHanded })
            foreach (var stakes in Enum.GetValues<StakesLevel>())
                foreach (var position in ReferenceOpeningRanges.Positions(format))
                {
                    var shortRange = ReferenceOpeningRanges.For(StackBand.Short, format, position, stakesLevel: stakes)!;
                    var midRange = ReferenceOpeningRanges.For(StackBand.Mid, format, position, stakesLevel: stakes)!;
                    var deepRange = ReferenceOpeningRanges.For(StackBand.Deep, format, position, stakesLevel: stakes)!;

                    Assert.True(ReferenceOpeningRanges.ComboShare(shortRange) <= ReferenceOpeningRanges.ComboShare(midRange),
                        $"{format} {stakes} {position}: Short ({ReferenceOpeningRanges.ComboShare(shortRange):P0}) should be <= Mid ({ReferenceOpeningRanges.ComboShare(midRange):P0})");
                    Assert.True(ReferenceOpeningRanges.ComboShare(midRange) <= ReferenceOpeningRanges.ComboShare(deepRange),
                        $"{format} {stakes} {position}: Mid ({ReferenceOpeningRanges.ComboShare(midRange):P0}) should be <= Deep ({ReferenceOpeningRanges.ComboShare(deepRange):P0})");
                }
    }

    [Fact]
    public void Low_stakes_ranges_are_wider_than_high_stakes()
    {
        foreach (var format in new[] { TableFormat.HeadsUp, TableFormat.SuperShortHanded })
            foreach (var band in Written)
                foreach (var position in ReferenceOpeningRanges.Positions(format))
                {
                    var low = ReferenceOpeningRanges.ComboShare(ReferenceOpeningRanges.For(band, format, position, stakesLevel: StakesLevel.Low)!);
                    var high = ReferenceOpeningRanges.ComboShare(ReferenceOpeningRanges.For(band, format, position, stakesLevel: StakesLevel.High)!);

                    Assert.True(low >= high,
                        $"{format} {band} {position}: Low ({low:P0}) should be >= High ({high:P0})");
                }
    }

    [Fact]
    public void Three_max_btn_opens_wider_than_sb()
    {
        foreach (var stakes in Enum.GetValues<StakesLevel>())
            foreach (var band in Written)
            {
                var btn = ReferenceOpeningRanges.ComboShare(
                    ReferenceOpeningRanges.For(band, TableFormat.SuperShortHanded, PokerPosition.Button, stakesLevel: stakes)!);
                var sb = ReferenceOpeningRanges.ComboShare(
                    ReferenceOpeningRanges.For(band, TableFormat.SuperShortHanded, PokerPosition.SmallBlind, stakesLevel: stakes)!);

                Assert.True(btn >= sb,
                    $"3-max {stakes} {band}: BTN ({btn:P0}) should open wider than SB ({sb:P0})");
            }
    }

    [Fact]
    public void Hu_and_3max_ranges_are_wider_than_6max()
    {
        // HU SB should open wider than 6-max BTN at the same band.
        foreach (var band in Written)
        {
            var huSb = ReferenceOpeningRanges.ComboShare(
                ReferenceOpeningRanges.For(band, TableFormat.HeadsUp, PokerPosition.SmallBlind)!);
            var sixMaxBtn = ReferenceOpeningRanges.ComboShare(
                ReferenceOpeningRanges.For(band, TableFormat.SixMax, PokerPosition.Button)!);

            Assert.True(huSb > sixMaxBtn,
                $"{band}: HU SB ({huSb:P0}) should be wider than 6-max BTN ({sixMaxBtn:P0})");
        }
    }
}
