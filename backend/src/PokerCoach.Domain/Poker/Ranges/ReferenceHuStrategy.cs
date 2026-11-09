using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;

namespace PokerCoach.Domain.Poker.Ranges;

/// <summary>
/// Heads-up SB/BTN preflop strategy reference, version 1. In HU the SB (= BTN) opens preflop as first
/// to act. At deep and mid stacks, solver-approved play splits the entering range into a raise portion
/// (the bulk) and a limp (complete) portion for hands that prefer a cheap flop over building the pot
/// against a single opponent who can 3-bet.
/// <para>
/// The limp range is a strict subset of the opening range at the same (stakes, band). Below 25 BB,
/// the stack is shallow enough that raise-or-fold (and push-or-fold below 15 BB) dominates.
/// </para>
/// <para>
/// BB response: when SB limps instead of raising, BB should raise for value + bluffs with a polarised
/// range and check the rest. The limp caps the SB range (no monsters), so raising punishes it.
/// </para>
/// </summary>
public static class ReferenceHuStrategy
{
    /// <summary>Bump on any change below.</summary>
    public const int Version = 1;

    /// <summary>Below this effective stack, raise-or-fold is preferred (no limping).</summary>
    public const int MinLimpStack = 25;

    // ── SB limp ranges ────────────────────────────────────────────────────
    // Notation per (stakes, band). Each entry must be a subset of the matching
    // ReferenceOpeningRanges.SmallTableNotation[(HeadsUp, stakes, band, SB)].

    private static readonly Dictionary<(StakesLevel, StackBand), string> SbLimpNotation = new()
    {
        // Low stakes · Deep (40+ BB) — ~12% limp, total VPIP ~87%
        // Limp hands: small/medium pairs (set-mine cheaply, fold to 3-bet), low suited
        // connectors (postflop playability), bottom offsuit from entering range.
        [(StakesLevel.Low, StackBand.Deep)] =
            "66-22, 76s-73s, 65s-63s, 54s-53s, 43s, 84s-83s, 94s, Q3o-Q4o, J5o, 85o, 75o, 65o",

        // Low stakes · Mid (25–40 BB) — ~5% limp, stacks too short for wide limping
        [(StakesLevel.Low, StackBand.Mid)] =
            "55-22, 76s-74s, 65s-64s, 54s, 85s",

        // Mid stakes · Deep — ~9% limp
        [(StakesLevel.Mid, StackBand.Deep)] =
            "66-22, 76s-74s, 65s-63s, 54s-53s, 43s, 84s, Q4o, 86o, 76o",

        // Mid stakes · Mid — ~5% limp
        [(StakesLevel.Mid, StackBand.Mid)] =
            "55-22, 76s-74s, 65s-64s, 54s, 85s",

        // High stakes · Deep — ~6% limp (opponents exploit limps aggressively)
        [(StakesLevel.High, StackBand.Deep)] =
            "55-22, 76s-74s, 65s-64s, 54s, 85s, Q5o, 87o",

        // High stakes · Mid — ~3% limp (opponents exploit limps aggressively at short stacks)
        [(StakesLevel.High, StackBand.Mid)] =
            "44-22, 54s",
    };

    // ── BB raise-vs-limp ranges ───────────────────────────────────────────
    // When SB limps, BB should raise for value + bluffs (polarised). The limp caps
    // the SB range, so raising punishes it. Stack-dependent, stakes-independent.

    private static readonly Dictionary<StackBand, string> BbRaiseVsLimpNotation = new()
    {
        // Deep: ~22% raise — value (88+, ATs+, KQs, AJo+, KQo) + bluffs (A5s-A2s)
        [StackBand.Deep] = "88+, ATs+, KQs, A5s-A2s, AJo+, KQo",

        // Mid: ~18% raise — tighter because raises are more committal
        [StackBand.Mid] = "99+, ATs+, KQs, A5s-A3s, AQo+, KQo",
    };

    // ── Parsed caches ────────────────────────────────────────────────────

    private static readonly Dictionary<(StakesLevel, StackBand), IReadOnlySet<HandClass>> SbLimpParsed =
        SbLimpNotation.ToDictionary(
            e => e.Key,
            e => (IReadOnlySet<HandClass>)RangeNotation.Parse(e.Value).ToHashSet());

    private static readonly Dictionary<StackBand, IReadOnlySet<HandClass>> BbRaiseVsLimpParsed =
        BbRaiseVsLimpNotation.ToDictionary(
            e => e.Key,
            e => (IReadOnlySet<HandClass>)RangeNotation.Parse(e.Value).ToHashSet());

    /// <summary>SB limp range for HU at the given stakes and stack. Null when limping is not recommended.</summary>
    public static IReadOnlySet<HandClass>? SbLimp(StakesLevel stakes, StackBand band) =>
        SbLimpParsed.GetValueOrDefault((stakes, band));

    /// <summary>SB limp range notation. Null when limping is not recommended.</summary>
    public static string? SbLimpNotationFor(StakesLevel stakes, StackBand band) =>
        SbLimpNotation.GetValueOrDefault((stakes, band));

    /// <summary>BB raise-vs-limp range. Null when no limp strategy applies to this band.</summary>
    public static IReadOnlySet<HandClass>? BbRaiseVsLimp(StackBand band) =>
        BbRaiseVsLimpParsed.GetValueOrDefault(band);

    /// <summary>BB raise-vs-limp notation. Null when no limp strategy applies to this band.</summary>
    public static string? BbRaiseVsLimpNotationFor(StackBand band) =>
        BbRaiseVsLimpNotation.GetValueOrDefault(band);

    /// <summary>Approximate limp combo share as a fraction of all 1326 combos.</summary>
    public static decimal SbLimpShare(StakesLevel stakes, StackBand band) =>
        SbLimpParsed.TryGetValue((stakes, band), out var range) ? ReferenceOpeningRanges.ComboShare(range) : 0m;

    /// <summary>
    /// One-line coaching context for an HU SB key moment: what to limp (and approximate share).
    /// Returns null when no limp strategy applies.
    /// </summary>
    public static string? SbLimpFact(StakesLevel stakes, StackBand band)
    {
        if (!SbLimpNotation.TryGetValue((stakes, band), out var notation))
            return null;

        var share = SbLimpShare(stakes, band);
        return $"HU SB limp range ({share * 100m:0}% of hands): {notation}. Raise the rest of the opening range.";
    }

    /// <summary>
    /// One-line coaching context for an HU BB moment facing a limp.
    /// Returns null when no limp strategy applies.
    /// </summary>
    public static string? BbVsLimpFact(StackBand band)
    {
        if (!BbRaiseVsLimpNotation.TryGetValue(band, out var notation))
            return null;

        return $"When SB limps, BB raise for value + bluffs: {notation}. Check the rest.";
    }
}
