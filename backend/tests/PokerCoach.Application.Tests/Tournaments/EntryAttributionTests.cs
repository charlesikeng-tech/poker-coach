using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Tests.Tournaments;

public sealed class EntryAttributionTests
{
    private static readonly Guid Entry1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Entry2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Entry3 = Guid.Parse("00000000-0000-0000-0000-000000000003");

    private static AttributableHand Hand(int index, long heroStack, long netChips) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(index), heroStack, netChips);

    [Fact]
    public void SingleEntry_AllHandsAttributed()
    {
        var hands = new[]
        {
            Hand(0, 1500, -200),
            Hand(1, 1300, 400),
            Hand(2, 1700, -1700),
        };
        var entries = new[] { new AvailableEntry(Entry1, 1, 0, 0) };

        var result = EntryAttribution.Assign(hands, entries);

        Assert.Equal(3, result.Count);
        Assert.All(result, r => Assert.Equal(Entry1, r.EntryId));
    }

    [Fact]
    public void TwoEntries_BustStartsNewEntry()
    {
        var hands = new[]
        {
            Hand(0, 1500, -200),   // entry 1
            Hand(1, 1300, -1300),  // entry 1, busts
            Hand(2, 1500, 100),    // entry 2 (new stack after bust)
            Hand(3, 1600, -400),   // entry 2
        };
        var entries = new[]
        {
            new AvailableEntry(Entry1, 1, 0, 0),
            new AvailableEntry(Entry2, 2, 0, 0),
        };

        var result = EntryAttribution.Assign(hands, entries);

        Assert.Equal(Entry1, result[0].EntryId);
        Assert.Equal(Entry1, result[1].EntryId);
        Assert.Equal(Entry2, result[2].EntryId);
        Assert.Equal(Entry2, result[3].EntryId);
    }

    [Fact]
    public void RebuyDoesNotStartNewEntry()
    {
        var hands = new[]
        {
            Hand(0, 1500, -200),
            Hand(1, 1300, -1300),  // busts (stack=0)
            Hand(2, 3000, 100),    // rebuy: stack jumps but entry has a rebuy
        };
        // Single entry with 1 rebuy — the rebuy-after-bust is a chip purchase, not a new entry.
        var entries = new[] { new AvailableEntry(Entry1, 1, 1, 0) };

        var result = EntryAttribution.Assign(hands, entries);

        Assert.All(result, r => Assert.Equal(Entry1, r.EntryId));
    }

    [Fact]
    public void AddonDoesNotStartNewEntry()
    {
        var hands = new[]
        {
            Hand(0, 1500, -200),
            Hand(1, 1300, 0),      // no loss, no gain
            Hand(2, 2800, 100),    // stack jumped: addon
        };
        var entries = new[] { new AvailableEntry(Entry1, 1, 0, 1) };

        var result = EntryAttribution.Assign(hands, entries);

        Assert.All(result, r => Assert.Equal(Entry1, r.EntryId));
    }

    [Fact]
    public void MoreEntriesSeenThanAvailable_ExcessHandsGetNull()
    {
        var hands = new[]
        {
            Hand(0, 1500, -1500),  // entry 1, busts
            Hand(1, 1500, -1500),  // entry 2, busts
            Hand(2, 1500, 200),    // would be entry 3, but only 2 available
        };
        var entries = new[]
        {
            new AvailableEntry(Entry1, 1, 0, 0),
            new AvailableEntry(Entry2, 2, 0, 0),
        };

        var result = EntryAttribution.Assign(hands, entries);

        Assert.Equal(Entry1, result[0].EntryId);
        Assert.Equal(Entry2, result[1].EntryId);
        Assert.Null(result[2].EntryId);
    }

    [Fact]
    public void NoEntries_AllHandsGetNull()
    {
        var hands = new[] { Hand(0, 1500, -200) };
        var entries = Array.Empty<AvailableEntry>();

        var result = EntryAttribution.Assign(hands, entries);

        Assert.Single(result);
        Assert.Null(result[0].EntryId);
    }

    [Fact]
    public void NoHands_ReturnsEmpty()
    {
        var result = EntryAttribution.Assign(
            Array.Empty<AttributableHand>(),
            [new AvailableEntry(Entry1, 1, 0, 0)]);

        Assert.Empty(result);
    }

    [Fact]
    public void ThreeEntries_TwoBusts()
    {
        var hands = new[]
        {
            Hand(0, 1500, -200),   // entry 1
            Hand(1, 1300, -1300),  // entry 1, busts
            Hand(2, 1500, 500),    // entry 2
            Hand(3, 2000, -2000),  // entry 2, busts
            Hand(4, 1500, 300),    // entry 3
        };
        var entries = new[]
        {
            new AvailableEntry(Entry1, 1, 0, 0),
            new AvailableEntry(Entry2, 2, 0, 0),
            new AvailableEntry(Entry3, 3, 0, 0),
        };

        var result = EntryAttribution.Assign(hands, entries);

        Assert.Equal(Entry1, result[0].EntryId);
        Assert.Equal(Entry1, result[1].EntryId);
        Assert.Equal(Entry2, result[2].EntryId);
        Assert.Equal(Entry2, result[3].EntryId);
        Assert.Equal(Entry3, result[4].EntryId);
    }

    [Fact]
    public void StackBreak_StaysOnCurrentEntry()
    {
        // Missing hands: stack doesn't match, but previous hand didn't bust.
        var hands = new[]
        {
            Hand(0, 1500, -200),
            Hand(1, 2000, 100),   // stack break: 1300 ≠ 2000, but not a bust
            Hand(2, 2100, -500),
        };
        var entries = new[] { new AvailableEntry(Entry1, 1, 0, 0) };

        var result = EntryAttribution.Assign(hands, entries);

        Assert.All(result, r => Assert.Equal(Entry1, r.EntryId));
    }
}
