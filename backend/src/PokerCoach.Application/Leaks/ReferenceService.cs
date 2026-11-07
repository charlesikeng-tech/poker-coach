using System.Security.Cryptography;
using System.Text;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Leaks;

/// <summary>
/// Merges the system-default reference ranges with the user's custom overrides (Elite feature).
/// Non-Elite users always get the unmodified defaults. The effective version includes a fingerprint
/// of the overrides so that cached AI reports regenerate when the user changes their targets.
/// </summary>
public sealed class ReferenceService(IReferenceOverrideStore store)
{
    /// <summary>
    /// Returns the effective reference ranges: system defaults merged with the user's overrides.
    /// An override replaces the default for the same (Stat, Position) key.
    /// </summary>
    public async Task<MergedReferences> GetAsync(Guid userId, StakesLevel stakesLevel, GameType gameType, CancellationToken cancellationToken, TableFormat? format = null)
    {
        var defaults = ReferenceRanges.For(stakesLevel, gameType, format);
        var overrides = await store.ListAsync(userId, gameType, cancellationToken);

        if (overrides.Count == 0)
            return new MergedReferences(defaults, ReferenceRanges.Version, HasOverrides: false);

        // Format-specific override takes precedence over a null-format (all-formats) override.
        var byKey = overrides.ToLookup(o => (o.Stat, o.Position));
        var merged = defaults
            .Select(d =>
            {
                var candidates = byKey[(d.Stat, d.Position)];
                var best = candidates.FirstOrDefault(o => o.Format == format)
                           ?? candidates.FirstOrDefault(o => o.Format is null);
                return best is not null ? d with { Min = best.MinRate, Max = best.MaxRate } : d;
            })
            .ToList();

        var version = EffectiveVersion(overrides);
        return new MergedReferences(merged, version, HasOverrides: true);
    }

    /// <summary>
    /// A version that changes when the user's overrides change, so that AI report fingerprints
    /// based on reference ranges invalidate correctly.
    /// </summary>
    internal static int EffectiveVersion(IReadOnlyList<ReferenceOverride> overrides)
    {
        if (overrides.Count == 0) return ReferenceRanges.Version;

        // Hash the overrides into a stable int that changes with any override edit.
        var sb = new StringBuilder();
        sb.Append(ReferenceRanges.Version);
        foreach (var o in overrides.OrderBy(o => o.Stat).ThenBy(o => o.Position?.ToString() ?? "").ThenBy(o => o.Format?.ToString() ?? ""))
        {
            sb.Append('|');
            sb.Append(o.Stat);
            sb.Append(':');
            sb.Append(o.Position?.ToString() ?? "-");
            sb.Append(':');
            sb.Append(o.Format?.ToString() ?? "-");
            sb.Append(':');
            sb.Append(o.MinRate);
            sb.Append(':');
            sb.Append(o.MaxRate);
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        // Combine base version with a hash-derived component to stay positive and change with overrides.
        return ReferenceRanges.Version + Math.Abs(BitConverter.ToInt32(hash, 0) % 1_000_000) + 1;
    }
}

/// <summary>The merged result: ranges to use, their effective version, and whether overrides are active.</summary>
public sealed record MergedReferences(IReadOnlyList<ReferenceRange> Ranges, int Version, bool HasOverrides);
