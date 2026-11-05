namespace PokerCoach.Domain.Poker.Analysis;

/// <summary>
/// One opponent's raw facts from a single hand: additive counters that accumulate across hands.
/// Computed by <see cref="OpponentFactsExtractor"/>; stored and aggregated by infrastructure.
/// </summary>
public sealed record OpponentHandFacts(
    bool HadDecision,
    bool Vpip,
    bool Pfr,
    bool RfiOpportunity,
    bool Rfi,
    bool StealOpportunity,
    bool Steal,
    bool ThreeBetOpportunity,
    bool ThreeBet,
    bool FoldToThreeBetOpportunity,
    bool FoldToThreeBet,
    bool SawFlop,
    bool CbetFlopOpportunity,
    bool CbetFlop,
    bool FoldToCbetFlopOpportunity,
    bool FoldToCbetFlop,
    bool WentToShowdown,
    bool WonAtShowdown,
    int PostflopAggressive,
    int PostflopDecisions,
    bool SqueezeOpportunity = false,
    bool Squeeze = false,
    bool CbetTurnOpportunity = false,
    bool CbetTurn = false,
    bool FoldToCbetTurnOpportunity = false,
    bool FoldToCbetTurn = false,
    bool CheckRaiseFlopOpportunity = false,
    bool CheckRaiseFlop = false,
    bool DonkBetFlopOpportunity = false,
    bool DonkBetFlop = false,
    bool ProbeBetTurnOpportunity = false,
    bool ProbeBetTurn = false);

/// <summary>
/// Extracts per-opponent preflop and postflop facts from one hand. Same definitions as
/// <see cref="HandAnalyzer"/> (VPIP, PFR, 3-bet, AF, WTSD) but applied to every non-hero player.
/// </summary>
public static class OpponentFactsExtractor
{
    private static readonly HashSet<PokerPosition> StealPositions =
        [PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind];

    public static IReadOnlyDictionary<string, OpponentHandFacts> Extract(HandForAnalysis hand)
    {
        ArgumentNullException.ThrowIfNull(hand);

        var dealt = hand.Actions.Select(a => a.Player).ToHashSet(StringComparer.Ordinal);
        var opponents = dealt.Where(p => p != hand.Hero).ToList();
        if (opponents.Count == 0) return new Dictionary<string, OpponentHandFacts>();

        var positions = PositionResolver.Resolve(hand);
        var preflopActions = hand.Actions.Where(a => a.Street == Street.Preflop && !IsForced(a.Kind)).ToList();

        var state = new Dictionary<string, PreflopState>(StringComparer.Ordinal);

        var raises = 0;
        var calls = 0;
        string? lastRaiser = null;

        foreach (var action in preflopActions)
        {
            if (action.Player == hand.Hero)
            {
                if (action.Kind is ActionKind.Bet or ActionKind.Raise)
                {
                    raises++;
                    lastRaiser = action.Player;
                }
                else if (action.Kind is ActionKind.Call)
                {
                    calls++;
                }

                continue;
            }

            if (!state.TryGetValue(action.Player, out var ps))
            {
                ps = new PreflopState();
                state[action.Player] = ps;
            }

            if (!ps.HadDecision)
            {
                ps.HadDecision = true;
                ps.RfiOpportunity = raises == 0 && calls == 0;
                ps.ThreeBetOpportunity = raises == 1;

                if (ps.RfiOpportunity)
                {
                    ps.Rfi = action.Kind is ActionKind.Raise;
                    if (ps.Rfi && positions.TryGetValue(action.Player, out var pos))
                        ps.StealOpportunity = StealPositions.Contains(pos);
                    ps.Steal = ps.StealOpportunity && ps.Rfi;
                }

                if (ps.ThreeBetOpportunity)
                    ps.ThreeBet = action.Kind is ActionKind.Raise;

                ps.SqueezeOpportunity = raises == 1 && calls >= 1;
                ps.Squeeze = ps.SqueezeOpportunity && action.Kind is ActionKind.Raise;
            }
            else if (ps.Opened && raises == 2 && !ps.FoldToThreeBetOpportunity)
            {
                ps.FoldToThreeBetOpportunity = true;
                ps.FoldToThreeBet = action.Kind == ActionKind.Fold;
            }

            ps.Vpip |= action.Kind is ActionKind.Call or ActionKind.Bet or ActionKind.Raise;
            ps.Pfr |= action.Kind is ActionKind.Bet or ActionKind.Raise;
            ps.Folded |= action.Kind == ActionKind.Fold;

            if (action.Kind is ActionKind.Bet or ActionKind.Raise)
            {
                raises++;
                lastRaiser = action.Player;
            }
            else if (action.Kind is ActionKind.Call)
            {
                calls++;
            }
        }

        var foldedPreflop = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in hand.Actions.Where(a => a.Street == Street.Preflop && a.Kind == ActionKind.Fold))
            foldedPreflop.Add(action.Player);

        var playersAtFlop = dealt.Count(d => !foldedPreflop.Contains(d));
        var sawFlop = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in opponents)
        {
            if (!foldedPreflop.Contains(p) && playersAtFlop >= 2)
                sawFlop.Add(p);
        }

        var cbetOpp = new Dictionary<string, bool>(StringComparer.Ordinal);
        var cbetDone = new Dictionary<string, bool>(StringComparer.Ordinal);
        var foldToCbetOpp = new Dictionary<string, bool>(StringComparer.Ordinal);
        var foldToCbet = new Dictionary<string, bool>(StringComparer.Ordinal);

        var flopActions = hand.Actions.Where(a => a.Street == Street.Flop).ToList();
        var turnActions = hand.Actions.Where(a => a.Street == Street.Turn).ToList();

        if (lastRaiser is not null && sawFlop.Count > 0)
        {
            var betBefore = false;
            string? cbettor = null;

            foreach (var action in flopActions)
            {
                if (action.Player == lastRaiser && !betBefore)
                {
                    if (state.ContainsKey(lastRaiser))
                    {
                        cbetOpp[lastRaiser] = true;
                        cbetDone[lastRaiser] = action.Kind == ActionKind.Bet;
                        if (cbetDone[lastRaiser]) cbettor = lastRaiser;
                    }

                    break;
                }

                if (action.Player != lastRaiser && action.Player != hand.Hero)
                {
                    if (action.Kind is ActionKind.Bet or ActionKind.Raise)
                        betBefore = true;
                }
            }

            if (cbettor is not null)
            {
                foreach (var action in flopActions)
                {
                    if (action.Player == cbettor) continue;
                    if (action.Player == hand.Hero) continue;
                    if (!sawFlop.Contains(action.Player)) continue;
                    if (action.Kind == ActionKind.Check) continue;

                    foldToCbetOpp[action.Player] = true;
                    foldToCbet[action.Player] = action.Kind == ActionKind.Fold;
                    break;
                }
            }
        }

        // Per-opponent postflop stats: c-bet turn, fold-to-cbet turn, check-raise flop, donk bet, probe bet.
        var cbetTurnOpp = new Dictionary<string, bool>(StringComparer.Ordinal);
        var cbetTurnDone = new Dictionary<string, bool>(StringComparer.Ordinal);
        var foldToCbetTurnOpp = new Dictionary<string, bool>(StringComparer.Ordinal);
        var foldToCbetTurnDone = new Dictionary<string, bool>(StringComparer.Ordinal);
        var checkRaiseFlopOpp = new Dictionary<string, bool>(StringComparer.Ordinal);
        var checkRaiseFlopDone = new Dictionary<string, bool>(StringComparer.Ordinal);
        var donkBetOpp = new Dictionary<string, bool>(StringComparer.Ordinal);
        var donkBetDone = new Dictionary<string, bool>(StringComparer.Ordinal);
        var probeBetOpp = new Dictionary<string, bool>(StringComparer.Ordinal);
        var probeBetDone = new Dictionary<string, bool>(StringComparer.Ordinal);

        // C-bet turn: opponent c-bet the flop, was only called, and bet the turn.
        foreach (var opp in opponents)
        {
            if (!cbetDone.GetValueOrDefault(opp)) continue;
            // Flop was not raised after the c-bet?
            if (flopActions.Any(a => a.Kind == ActionKind.Raise)) continue;
            // Opponent present on the turn?
            if (!turnActions.Any(a => a.Player == opp)) continue;

            foreach (var action in turnActions)
            {
                if (action.Player == opp)
                {
                    if (action.Kind is ActionKind.Bet or ActionKind.Check)
                    {
                        cbetTurnOpp[opp] = true;
                        cbetTurnDone[opp] = action.Kind == ActionKind.Bet;
                    }
                    break;
                }
                if (action.Kind is ActionKind.Bet or ActionKind.Raise)
                    break; // Someone else led; not a turn c-bet spot.
            }
        }

        // Fold to c-bet turn: hero c-bet flop, was only called, bet the turn, opponent faces it.
        if (lastRaiser == hand.Hero && cbetDone.Count == 0 /* hero was the cbetter */)
        {
            // Check if hero c-bet flop (he was lastRaiser and bet the flop first)
            var heroCbetFlop = false;
            foreach (var action in flopActions)
            {
                if (action.Player == hand.Hero)
                {
                    heroCbetFlop = action.Kind == ActionKind.Bet;
                    break;
                }
                if (action.Kind is ActionKind.Bet or ActionKind.Raise) break;
            }

            if (heroCbetFlop && !flopActions.Any(a => a.Kind == ActionKind.Raise))
            {
                // Hero bet the turn?
                var heroBetTurn = false;
                foreach (var action in turnActions)
                {
                    if (action.Player == hand.Hero)
                    {
                        heroBetTurn = action.Kind == ActionKind.Bet;
                        break;
                    }
                    if (action.Kind is ActionKind.Bet or ActionKind.Raise) break;
                }

                if (heroBetTurn)
                {
                    foreach (var action in turnActions)
                    {
                        if (action.Player == hand.Hero) continue;
                        if (!sawFlop.Contains(action.Player)) continue;
                        if (action.Kind == ActionKind.Check) continue;

                        foldToCbetTurnOpp[action.Player] = true;
                        foldToCbetTurnDone[action.Player] = action.Kind == ActionKind.Fold;
                        break;
                    }
                }
            }
        }

        // Check-raise flop: opponent checked then raised on the flop.
        foreach (var opp in opponents)
        {
            if (!sawFlop.Contains(opp)) continue;
            var oppFlopActions = flopActions.Where(a => a.Player == opp).ToList();
            if (oppFlopActions.Count < 2 || oppFlopActions[0].Kind != ActionKind.Check) continue;

            checkRaiseFlopOpp[opp] = true;
            checkRaiseFlopDone[opp] = oppFlopActions[1].Kind == ActionKind.Raise;
        }

        // Donk bet flop: opponent is not the PFR and bets into the PFR on the flop first.
        foreach (var opp in opponents)
        {
            if (!sawFlop.Contains(opp)) continue;
            if (lastRaiser is null || lastRaiser == opp) continue;

            var foundOpp = false;
            foreach (var action in flopActions)
            {
                if (action.Player == opp)
                {
                    if (action.Kind is ActionKind.Bet or ActionKind.Check)
                    {
                        donkBetOpp[opp] = true;
                        donkBetDone[opp] = action.Kind == ActionKind.Bet;
                    }
                    foundOpp = true;
                    break;
                }
                if (action.Kind is ActionKind.Bet or ActionKind.Raise) break;
            }
            _ = foundOpp; // Side-effect only.
        }

        // Probe bet turn: PFR checked back the flop, opponent bets the turn first.
        if (lastRaiser is not null)
        {
            var pfrCheckedFlop = false;
            foreach (var action in flopActions)
            {
                if (action.Kind is ActionKind.Bet or ActionKind.Raise) break;
                if (action.Player == lastRaiser && action.Kind == ActionKind.Check)
                    pfrCheckedFlop = true;
            }

            if (pfrCheckedFlop)
            {
                foreach (var opp in opponents)
                {
                    if (!sawFlop.Contains(opp) || opp == lastRaiser) continue;

                    foreach (var action in turnActions)
                    {
                        if (action.Player == opp)
                        {
                            if (action.Kind is ActionKind.Bet or ActionKind.Check)
                            {
                                probeBetOpp[opp] = true;
                                probeBetDone[opp] = action.Kind == ActionKind.Bet;
                            }
                            break;
                        }
                        if (action.Kind is ActionKind.Bet or ActionKind.Raise) break;
                    }
                }
            }
        }

        var foldedPostflop = new HashSet<string>(foldedPreflop, StringComparer.Ordinal);
        var aggressive = new Dictionary<string, int>(StringComparer.Ordinal);
        var decisions = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var action in hand.Actions.Where(a => a.Street != Street.Preflop))
        {
            if (action.Player == hand.Hero) continue;

            if (action.Kind == ActionKind.Fold)
            {
                foldedPostflop.Add(action.Player);
                decisions[action.Player] = decisions.GetValueOrDefault(action.Player) + 1;
                continue;
            }

            if (action.Kind is ActionKind.Call)
                decisions[action.Player] = decisions.GetValueOrDefault(action.Player) + 1;
            else if (action.Kind is ActionKind.Bet or ActionKind.Raise)
            {
                aggressive[action.Player] = aggressive.GetValueOrDefault(action.Player) + 1;
                decisions[action.Player] = decisions.GetValueOrDefault(action.Player) + 1;
            }
            else if (action.Kind is ActionKind.Check)
            {
                decisions[action.Player] = decisions.GetValueOrDefault(action.Player) + 1;
            }
        }

        var remaining = dealt.Count(p => !foldedPostflop.Contains(p));
        var wentToShowdown = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in opponents)
        {
            if (sawFlop.Contains(p) && !foldedPostflop.Contains(p) && remaining >= 2)
                wentToShowdown.Add(p);
        }

        var result = new Dictionary<string, OpponentHandFacts>(StringComparer.Ordinal);
        foreach (var p in opponents)
        {
            if (!state.TryGetValue(p, out var ps) || !ps.HadDecision) continue;

            result[p] = new OpponentHandFacts(
                true,
                ps.Vpip,
                ps.Pfr,
                ps.RfiOpportunity,
                ps.Rfi,
                ps.StealOpportunity,
                ps.Steal,
                ps.ThreeBetOpportunity,
                ps.ThreeBet,
                ps.FoldToThreeBetOpportunity,
                ps.FoldToThreeBet,
                sawFlop.Contains(p),
                cbetOpp.GetValueOrDefault(p),
                cbetDone.GetValueOrDefault(p),
                foldToCbetOpp.GetValueOrDefault(p),
                foldToCbet.GetValueOrDefault(p),
                wentToShowdown.Contains(p),
                wentToShowdown.Contains(p) && hand.Collected.GetValueOrDefault(p) > 0,
                aggressive.GetValueOrDefault(p),
                decisions.GetValueOrDefault(p),
                ps.SqueezeOpportunity,
                ps.Squeeze,
                cbetTurnOpp.GetValueOrDefault(p),
                cbetTurnDone.GetValueOrDefault(p),
                foldToCbetTurnOpp.GetValueOrDefault(p),
                foldToCbetTurnDone.GetValueOrDefault(p),
                checkRaiseFlopOpp.GetValueOrDefault(p),
                checkRaiseFlopDone.GetValueOrDefault(p),
                donkBetOpp.GetValueOrDefault(p),
                donkBetDone.GetValueOrDefault(p),
                probeBetOpp.GetValueOrDefault(p),
                probeBetDone.GetValueOrDefault(p));
        }

        return result;
    }

    private static bool IsForced(ActionKind kind) =>
        kind is ActionKind.PostAnte or ActionKind.PostSmallBlind or ActionKind.PostBigBlind;

    private sealed class PreflopState
    {
        public bool HadDecision { get; set; }
        public bool Vpip { get; set; }
        public bool Pfr { get; set; }
        public bool RfiOpportunity { get; set; }
        public bool Rfi { get; set; }
        public bool StealOpportunity { get; set; }
        public bool Steal { get; set; }
        public bool ThreeBetOpportunity { get; set; }
        public bool ThreeBet { get; set; }
        public bool FoldToThreeBetOpportunity { get; set; }
        public bool FoldToThreeBet { get; set; }
        public bool Folded { get; set; }
        public bool Opened => Rfi;
        public bool SqueezeOpportunity { get; set; }
        public bool Squeeze { get; set; }
    }
}
