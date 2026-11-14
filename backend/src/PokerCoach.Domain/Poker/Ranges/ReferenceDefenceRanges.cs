using PokerCoach.Domain.Poker.Analysis;

namespace PokerCoach.Domain.Poker.Ranges;

/// <summary>What a reference does with a hand facing an open.</summary>
public enum DefenceAction
{
    Fold,
    Call,
    ThreeBet,
}

/// <summary>A reference defence: the hands called and the hands re-raised, the rest folded.</summary>
public sealed record DefenceReference(
    IReadOnlySet<HandClass> Call,
    IReadOnlySet<HandClass> ThreeBet,
    string CallNotation,
    string ThreeBetNotation)
{
    public DefenceAction ActionFor(HandClass hand) =>
        ThreeBet.Contains(hand) ? DefenceAction.ThreeBet : Call.Contains(hand) ? DefenceAction.Call : DefenceAction.Fold;
}

/// <summary>
/// Reference defence ranges facing a single open, version 1 (ADR-0018): what a solid regular calls and 3-bets in
/// low-stakes online MTTs with antes, against an open of about 2–2.3 BB (3 BB from the small blind), chip EV, no
/// ICM. Our own conventions written as plain in/out grids, like the opening references (ADR-0009): references,
/// never "GTO". 3-bet bluffs are kept to suited wheel aces so the grids stay readable.
/// <para>
/// Written for 25 BB and more (mid and deep bands): below, 3-bets become shoves and flats shrink, a different
/// strategy not written yet. Openers are grouped (early: UTG–UTG+2, middle: lojack–hijack, then cutoff, button,
/// small blind) and seats go by distance to the button, so a 6-max UTG opens and defends like a full-ring lojack.
/// Only the spots that matter most have a reference: the big blind and the small blind against every opener, the
/// button and the cutoff against earlier seats, a middle seat against an early or middle open.
/// </para>
/// </summary>
public static class ReferenceDefenceRanges
{
    public const int Version = 3;

    private enum Defender
    {
        Middle,
        Cutoff,
        Button,
        SmallBlind,
        BigBlind,
    }

    private enum Opener
    {
        Early,
        Middle,
        Cutoff,
        Button,
        SmallBlind,
    }

    // ── Mid/Deep (25+ BB) — standard references ──────────────────────────────────
    // 3-bets are non-all-in re-raises; flats are wide because SPR allows postflop play.

    private static readonly Dictionary<(Defender, Opener), (string Call, string ThreeBet)> Notation = new()
    {
        [(Defender.BigBlind, Opener.Early)] = (
            "22-JJ, A2s-A3s, A6s-AQs, K9s+, Q9s+, J9s+, T8s+, 97s+, 86s+, 76s, 65s, 54s, ATo-AQo, KJo+, QJo",
            "QQ+, AKs, AKo, A5s-A4s"),
        [(Defender.BigBlind, Opener.Middle)] = (
            "22-TT, A2s-A3s, A6s-AJs, K7s+, Q8s+, J8s+, T7s+, 96s+, 86s+, 75s+, 64s+, 54s, A9o-AQo, KTo+, QTo+, JTo",
            "JJ+, AQs+, AKo, A5s-A4s"),
        [(Defender.BigBlind, Opener.Cutoff)] = (
            "22-99, A2s, A6s-ATs, K2s-KJs, Q5s-QJs, J6s-JTs, T6s-T9s, 96s-98s, 85s-87s, 74s-76s, 64s-65s, 53s-54s, 43s, A2o-AJo, K8o-KQo, Q9o-QJo, J9o-JTo, T9o, 98o",
            "TT+, AJs+, KQs, AQo+, A5s-A3s"),
        [(Defender.BigBlind, Opener.Button)] = (
            "22-88, A2s, A6s-A9s, K2s-KTs, Q2s-QJs, J4s-JTs, T5s-T9s, 95s-98s, 84s-87s, 74s-76s, 63s-65s, 53s-54s, 43s, A2o-ATo, K5o-KJo, Q7o-QJo, J8o-JTo, T8o-T9o, 97o-98o, 87o",
            "99+, ATs+, KJs+, AJo+, KQo, A5s-A3s"),
        [(Defender.BigBlind, Opener.SmallBlind)] = (
            "22-77, A6s-A8s, K2s-K9s, Q2s-QTs, J3s-JTs, T5s-T9s, 95s-98s, 84s-87s, 73s-76s, 63s-65s, 52s-54s, 42s-43s, 32s, A2o-A9o, K5o-KTo, Q7o-QJo, J7o-JTo, T7o-T9o, 97o-98o, 86o-87o, 76o",
            "88+, A9s+, KTs+, QJs, ATo+, KJo+, A5s-A2s"),

        [(Defender.SmallBlind, Opener.Early)] = ("99-JJ, AJs-AQs, KQs", "QQ+, AKs, AKo, A5s"),
        [(Defender.SmallBlind, Opener.Middle)] = ("88-TT, ATs-AJs, KJs, QJs, JTs", "JJ+, AQs+, AKo, KQs, A5s-A4s"),
        [(Defender.SmallBlind, Opener.Cutoff)] = ("66-99, A8s-A9s, KTs, QTs, JTs, T9s, 98s", "TT+, ATs+, KJs+, QJs, AJo+, KQo, A5s-A3s"),
        [(Defender.SmallBlind, Opener.Button)] = ("22-77, A6s-A7s, K8s, Q9s, J9s, T9s, 98s, 87s", "88+, A8s+, K9s+, QTs+, JTs, ATo+, KJo+, A5s-A2s"),

        [(Defender.Button, Opener.Early)] = ("22-JJ, ATs-AQs, KTs+, QTs+, JTs, T9s, 98s, 87s, AQo", "QQ+, AKs, AKo, A5s"),
        [(Defender.Button, Opener.Middle)] = ("22-TT, A9s-AJs, KTs+, QTs+, J9s+, T9s, 98s, 87s, 76s, AJo-AQo, KQo", "JJ+, AQs+, AKo, A5s-A4s"),
        [(Defender.Button, Opener.Cutoff)] = ("22-99, A7s-ATs, KTs-KJs, QTs+, J9s+, T8s+, 98s, 87s, 76s, 65s, ATo-AJo, KJo+", "TT+, AJs+, KQs, AQo+, A5s-A3s"),

        [(Defender.Cutoff, Opener.Early)] = ("77-JJ, AJs-AQs, KQs, QJs, JTs", "QQ+, AKs, AKo"),
        [(Defender.Cutoff, Opener.Middle)] = ("55-TT, ATs-AJs, KJs+, QJs, JTs, T9s, AQo", "JJ+, AQs+, AKo, A5s"),

        [(Defender.Middle, Opener.Early)] = ("88-JJ, AJs-AQs, KQs", "QQ+, AKs, AKo"),
        [(Defender.Middle, Opener.Middle)] = ("77-JJ, AJs-AQs, KQs, QJs, JTs", "QQ+, AKs, AKo, A5s"),
    };

    // ── Short (15–25 BB) — reshove-or-call references ───────────────────────────
    // At this depth a 3-bet is all-in (ReferenceSizings.ShoveThreeBetBelow = 25). The reshove carries
    // extra fold equity, so reshove ranges widen ~1–2 pair ranks vs the mid/deep 3-bet. Call ranges
    // shrink: low SPR punishes speculative hands, but small pairs still set-mine at ~2 BB to call.

    private static readonly Dictionary<(Defender, Opener), (string Call, string ThreeBet)> ShortNotation = new()
    {
        [(Defender.BigBlind, Opener.Early)] = (
            "22-TT, ATs-AQs, K9s+, QTs+, JTs, T9s, AJo-AQo, KQo",
            "JJ+, AKs, AKo, A5s-A4s"),
        [(Defender.BigBlind, Opener.Middle)] = (
            "22-99, A7s-AJs, K8s+, Q9s+, J9s+, T8s+, 97s+, 86s+, ATo-AQo, KJo+, QJo",
            "TT+, AQs+, AKo, A5s-A4s"),
        [(Defender.BigBlind, Opener.Cutoff)] = (
            "22-88, A6s-ATs, K5s-KJs, Q8s-QJs, J7s-JTs, T7s-T9s, 96s-98s, 85s-87s, 75s-76s, 65s, A6o-AJo, K9o-KQo, QTo-QJo, JTo",
            "99+, AJs+, KQs, AQo+, A5s-A3s"),
        [(Defender.BigBlind, Opener.Button)] = (
            "22-77, A6s-A9s, K4s-KTs, Q5s-QJs, J6s-JTs, T6s-T9s, 96s-98s, 85s-87s, 74s-76s, 64s-65s, 54s, A4o-ATo, K7o-KJo, Q8o-QJo, J9o-JTo, T9o, 98o",
            "88+, ATs+, KJs+, AJo+, KQo, A5s-A3s"),
        [(Defender.BigBlind, Opener.SmallBlind)] = (
            "22-66, A6s-A8s, K3s-K9s, Q4s-QTs, J5s-JTs, T6s-T9s, 95s-98s, 84s-87s, 74s-76s, 63s-65s, 53s-54s, 43s, A2o-A9o, K6o-KTo, Q8o-QJo, J8o-JTo, T8o-T9o, 97o-98o, 87o",
            "77+, A9s+, KTs+, QJs, ATo+, KJo+, A5s-A2s"),

        [(Defender.SmallBlind, Opener.Early)] = ("99-TT, AQs", "JJ+, AKs, AKo, A5s"),
        [(Defender.SmallBlind, Opener.Middle)] = ("88-99, AJs", "TT+, AQs+, AKo, KQs, A5s-A4s"),
        [(Defender.SmallBlind, Opener.Cutoff)] = ("66-88, A9s, KTs, QTs, JTs", "99+, ATs+, KJs+, QJs, AJo+, KQo, A5s-A3s"),
        [(Defender.SmallBlind, Opener.Button)] = ("22-66, A6s-A7s, K8s, Q9s, J9s, T9s, 98s, 87s", "77+, A8s+, K9s+, QTs+, JTs, ATo+, KJo+, A5s-A2s"),

        [(Defender.Button, Opener.Early)] = ("22-TT, ATs-AQs, KTs+, QTs+, JTs, T9s, 98s, 87s, AQo", "JJ+, AKs, AKo, A5s"),
        [(Defender.Button, Opener.Middle)] = ("22-99, A9s-AJs, KTs+, QTs+, JTs, T9s, 98s, 87s, 76s, AJo-AQo, KQo", "TT+, AQs+, AKo, A5s-A4s"),
        [(Defender.Button, Opener.Cutoff)] = ("22-88, A7s-ATs, KTs-KJs, QTs+, JTs, T9s, 98s, 87s, 76s, ATo-AJo, KJo+", "99+, AJs+, KQs, AQo+, A5s-A3s"),

        [(Defender.Cutoff, Opener.Early)] = ("88-TT, AQs, KQs", "JJ+, AKs, AKo"),
        [(Defender.Cutoff, Opener.Middle)] = ("66-99, AJs, KQs, QJs", "TT+, AQs+, AKo, A5s"),

        [(Defender.Middle, Opener.Early)] = ("99-TT, AQs", "JJ+, AKs, AKo"),
        [(Defender.Middle, Opener.Middle)] = ("88-TT, AQs, KQs", "JJ+, AKs, AKo, A5s"),
    };

    private static readonly Dictionary<(Defender, Opener), DefenceReference> Parsed = Notation.ToDictionary(
        e => e.Key,
        e => new DefenceReference(RangeNotation.Parse(e.Value.Call), RangeNotation.Parse(e.Value.ThreeBet), e.Value.Call, e.Value.ThreeBet));

    private static readonly Dictionary<(Defender, Opener), DefenceReference> ShortParsed = ShortNotation.ToDictionary(
        e => e.Key,
        e => new DefenceReference(RangeNotation.Parse(e.Value.Call), RangeNotation.Parse(e.Value.ThreeBet), e.Value.Call, e.Value.ThreeBet));

    // ── Heads-up and super short-handed overrides ───────────────────────────────
    // The standard references above assume multiway dynamics (SB opens ~40%, BTN opens ~50% in 6-max).
    // In HU the SB opens ~80%, and in 3-max the BTN opens ~55%: defences must widen accordingly.
    // Mid/Deep and Short have separate dictionaries because the reshove/call balance differs.

    private static readonly Dictionary<(TableFormat, Defender, Opener), (string Call, string ThreeBet)> SmallTableNotation = new()
    {
        // HU: BB vs SB — SB opens ~80%, BB defends very wide (~67%).
        [(TableFormat.HeadsUp, Defender.BigBlind, Opener.SmallBlind)] = (
            "22-77, A6s-A8s, K2s-K9s, Q2s-QTs, J3s-JTs, T4s-T9s, 94s-98s, 83s-87s, 73s-76s, 63s-65s, 52s-54s, 42s-43s, 32s, A2o-A9o, K3o-KTo, Q6o-QJo, J7o-JTo, T7o-T9o, 97o-98o, 86o-87o, 76o, 65o",
            "88+, A9s+, KTs+, QJs, ATo+, KJo+, A5s-A2s"),

        // 3-max: BB vs BTN — BTN opens ~55%, BB defends wider than 6-max BTN spot.
        [(TableFormat.SuperShortHanded, Defender.BigBlind, Opener.Button)] = (
            "22-88, A2s, A6s-A9s, K2s-KTs, Q3s-QJs, J4s-JTs, T5s-T9s, 95s-98s, 84s-87s, 74s-76s, 63s-65s, 53s-54s, 43s, A2o-ATo, K4o-KJo, Q7o-QJo, J8o-JTo, T8o-T9o, 97o-98o, 87o",
            "99+, ATs+, KJs+, AJo+, KQo, A5s-A3s"),

        // 3-max: SB vs BTN — OOP, tighter than BB but wider than 6-max SB vs BTN.
        [(TableFormat.SuperShortHanded, Defender.SmallBlind, Opener.Button)] = (
            "22-77, A6s-A7s, K7s-K8s, Q9s, J9s, T9s, 98s, 87s, 76s",
            "88+, A8s+, K9s+, QTs+, JTs, ATo+, KJo+, A5s-A2s"),
    };

    private static readonly Dictionary<(TableFormat, Defender, Opener), (string Call, string ThreeBet)> ShortSmallTableNotation = new()
    {
        // HU: BB vs SB — SB opens ~80%, reshove wide with fold equity bonus; calls shrink (SPR ~4.5).
        [(TableFormat.HeadsUp, Defender.BigBlind, Opener.SmallBlind)] = (
            "22-44, A6s, K4s-K8s, Q5s-Q9s, J6s-J9s, T6s-T9s, 95s-98s, 84s-87s, 74s-76s, 63s-65s, 53s-54s, 43s, A2o-A7o, K5o-K9o, Q7o-QTo, J8o-JTo, T8o-T9o, 97o-98o, 87o",
            "55+, A7s+, K9s+, QTs+, JTs, A8o+, KTo+, QJo, A5s-A2s"),

        // 3-max: BB vs BTN — reshove from 77+ (up from 99+ deep); calls drop weakest speculative hands.
        [(TableFormat.SuperShortHanded, Defender.BigBlind, Opener.Button)] = (
            "22-66, A6s-A9s, K3s-KTs, Q5s-QJs, J6s-JTs, T6s-T9s, 96s-98s, 85s-87s, 74s-76s, 64s-65s, 54s, A3o-ATo, K6o-KJo, Q8o-QJo, J9o-JTo, T9o, 98o",
            "77+, ATs+, KJs+, AJo+, KQo, A5s-A3s"),

        // 3-max: SB vs BTN — OOP, reshove from 77+ (up from 88+ deep); minimal calls.
        [(TableFormat.SuperShortHanded, Defender.SmallBlind, Opener.Button)] = (
            "22-66, A6s-A7s, K8s, Q9s, J9s, T9s, 98s, 87s",
            "77+, A8s+, K9s+, QTs+, JTs, ATo+, KJo+, A5s-A2s"),
    };

    private static readonly Dictionary<(TableFormat, Defender, Opener), DefenceReference> SmallTableParsed = SmallTableNotation.ToDictionary(
        e => e.Key,
        e => new DefenceReference(RangeNotation.Parse(e.Value.Call), RangeNotation.Parse(e.Value.ThreeBet), e.Value.Call, e.Value.ThreeBet));

    private static readonly Dictionary<(TableFormat, Defender, Opener), DefenceReference> ShortSmallTableParsed = ShortSmallTableNotation.ToDictionary(
        e => e.Key,
        e => new DefenceReference(RangeNotation.Parse(e.Value.Call), RangeNotation.Parse(e.Value.ThreeBet), e.Value.Call, e.Value.ThreeBet));

    /// <summary>The stack bands a reference is written for: 15 BB and more (short, mid and deep).</summary>
    public static bool Covers(StackBand band) => band is StackBand.Short or StackBand.Mid or StackBand.Deep;

    /// <summary>
    /// The reference for a defender facing an open, or null when none is written (push/fold band, a spot left
    /// out, or a defender acting before the opener). Seats as <see cref="OpeningSeat.Canonical"/> names them.
    /// </summary>
    public static DefenceReference? For(StackBand band, TableFormat format, PokerPosition defender, PokerPosition opener)
    {
        if (!Covers(band)) return null;

        var d = DefenderOf(OpeningSeat.FullRingEquivalent(defender, format));
        var o = OpenerOf(OpeningSeat.FullRingEquivalent(opener, format));
        if (d is null || o is null) return null;

        var isShort = band == StackBand.Short;

        // HU/3-max: format-specific references override the standard ones (wider defences vs wider opens).
        if (format is TableFormat.HeadsUp or TableFormat.SuperShortHanded)
        {
            var smallTable = isShort ? ShortSmallTableParsed : SmallTableParsed;
            if (smallTable.TryGetValue((format, d.Value, o.Value), out var smallRef))
                return smallRef;
        }

        return (isShort ? ShortParsed : Parsed).GetValueOrDefault((d.Value, o.Value));
    }

    /// <summary>Every written reference, for checks: no hand both called and 3-bet, every notation readable.</summary>
    public static IEnumerable<DefenceReference> All =>
        Parsed.Values
            .Concat(ShortParsed.Values)
            .Concat(SmallTableParsed.Values)
            .Concat(ShortSmallTableParsed.Values);

    private static Defender? DefenderOf(PokerPosition seat) => seat switch
    {
        PokerPosition.BigBlind => Defender.BigBlind,
        PokerPosition.SmallBlind => Defender.SmallBlind,
        PokerPosition.Button => Defender.Button,
        PokerPosition.Cutoff => Defender.Cutoff,
        PokerPosition.Hijack or PokerPosition.Lojack => Defender.Middle,
        _ => null,
    };

    private static Opener? OpenerOf(PokerPosition seat) => seat switch
    {
        PokerPosition.Utg or PokerPosition.Utg1 or PokerPosition.Utg2 => Opener.Early,
        PokerPosition.Lojack or PokerPosition.Hijack => Opener.Middle,
        PokerPosition.Cutoff => Opener.Cutoff,
        PokerPosition.Button => Opener.Button,
        PokerPosition.SmallBlind => Opener.SmallBlind,
        _ => null,
    };
}
