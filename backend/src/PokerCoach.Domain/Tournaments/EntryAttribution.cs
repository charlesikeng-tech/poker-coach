namespace PokerCoach.Domain.Tournaments;

/// <summary>A hand that needs entry attribution, ordered by play time.</summary>
public sealed record AttributableHand(Guid HandId, DateTimeOffset StartedAt, long HeroStack, long NetChips);

/// <summary>An entry that can be assigned to hands.</summary>
public sealed record AvailableEntry(Guid EntryId, int EntryNumber, int Rebuys, int Addons);

/// <summary>
/// Assigns each hand in a tournament to the entry it belongs to, using the same bust-detection
/// heuristic as <see cref="TournamentCoverage"/>: a bust (stack reaching 0) followed by a new
/// non-zero stack starts a new entry. Rebuys and add-ons (chip purchases between hands) are
/// accounted for — they do not start a new entry.
/// </summary>
public static class EntryAttribution
{
    /// <summary>
    /// Assigns entry IDs to hands. Hands must be sorted by <see cref="AttributableHand.StartedAt"/>.
    /// Returns one mapping per hand. Hands that cannot be attributed (more entries seen than available)
    /// map to <c>null</c>.
    /// </summary>
    public static IReadOnlyList<(Guid HandId, Guid? EntryId)> Assign(
        IReadOnlyList<AttributableHand> hands,
        IReadOnlyList<AvailableEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(hands);
        ArgumentNullException.ThrowIfNull(entries);

        if (hands.Count == 0)
        {
            return [];
        }

        if (entries.Count == 0)
        {
            return hands.Select(h => (h.HandId, (Guid?)null)).ToList();
        }

        // Total chip purchases across all entries — rebuys and add-ons that cause stack jumps
        // between hands without starting a new entry.
        var purchasesLeft = entries.Sum(e => e.Rebuys + e.Addons);
        var currentEntryIndex = 0;
        var result = new List<(Guid HandId, Guid? EntryId)>(hands.Count);

        result.Add((hands[0].HandId, entries[0].EntryId));

        for (var i = 1; i < hands.Count; i++)
        {
            var previousEnd = hands[i - 1].HeroStack + hands[i - 1].NetChips;

            if (hands[i].HeroStack != previousEnd)
            {
                if (hands[i].HeroStack > previousEnd && purchasesLeft > 0)
                {
                    // Chip purchase (rebuy/add-on): same entry.
                    purchasesLeft--;
                }
                else if (previousEnd == 0)
                {
                    // Busted then back: new entry.
                    currentEntryIndex++;
                }
                // else: stack break (missing hands), stay on current entry.
            }

            var entryId = currentEntryIndex < entries.Count
                ? entries[currentEntryIndex].EntryId
                : (Guid?)null;
            result.Add((hands[i].HandId, entryId));
        }

        return result;
    }
}
