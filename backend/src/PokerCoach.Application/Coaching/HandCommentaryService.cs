using System.Globalization;
using System.Text;
using PokerCoach.Application.Hands;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Coaching;

/// <summary>
/// On-demand AI commentary for any single hand: tournament, cash or spin. Loads the hand's context,
/// injects strategic references (opening ranges, sizings, Nash push/fold, ICM) and calls the coaching
/// model through the credit guard. Results are cached per (user, hand, language) — a second request
/// for the same hand is free.
/// </summary>
public sealed class HandCommentaryService(
    IHandReplayStore handStore,
    ITournamentDetailStore tournamentStore,
    ICoachingReportStore reports,
    AiUsageGuard guard,
    IOpponentStatsReader opponentStats,
    TimeProvider time)
{
    internal const string Kind = "hand-commentary";

    /// <summary>The stored commentary, if any. Free — no credits charged.</summary>
    public async Task<ReportView<HandCommentaryNote>?> GetAsync(
        Guid userId, Guid handId, string language, CancellationToken cancellationToken)
    {
        var stored = await reports.FindAsync<HandCommentaryNote>(
            userId, Kind, handId.ToString("D"), language, cancellationToken);
        return stored is not null
            ? new ReportView<HandCommentaryNote>(stored.Report, false, stored.Model, stored.CreatedAt)
            : null;
    }

    /// <summary>Generates commentary for one hand. Returns the cached report when it exists (free).</summary>
    public async Task<ReportOutcome<HandCommentaryNote>> GenerateAsync(
        Guid userId, Guid handId, string language, StakesLevel stakesLevel, CancellationToken cancellationToken)
    {
        // Return cached commentary for free.
        var cached = await reports.FindAsync<HandCommentaryNote>(
            userId, Kind, handId.ToString("D"), language, cancellationToken);
        if (cached is not null)
        {
            return ReportOutcome<HandCommentaryNote>.Of(
                new ReportView<HandCommentaryNote>(cached.Report, false, cached.Model, cached.CreatedAt));
        }

        // Load the hand's full data for metadata (format, game type, level…).
        var source = await handStore.FindAsync(userId, handId, cancellationToken);
        if (source is null)
        {
            return ReportOutcome<HandCommentaryNote>.Fail(CoachingFailure.NotFound);
        }

        // Load the example hand for narration.
        var exampleHands = await reports.LoadHandsAsync(userId, [handId], cancellationToken);
        if (exampleHands.Count == 0)
        {
            return ReportOutcome<HandCommentaryNote>.Fail(CoachingFailure.NotFound);
        }

        var example = exampleHands[0];

        // Classify opponents.
        var opponentNames = HandNarrator.OpponentNames(exampleHands);
        var opponentTypes = opponentNames.Count > 0
            ? HandNarrator.ClassifyOpponents(
                await opponentStats.GetByUserAsync(userId, opponentNames, cancellationToken))
            : new Dictionary<string, PlayerType>();

        // Determine game type, format and sub-format.
        var format = TableFormats.Of(source.MaxSeats);
        var isCash = source.TournamentId is null;
        var gameType = isCash ? GameType.CashGame : GameType.Tournament;

        // Resolve tournament sub-format (Spin, SNG, Rebuy, MTT) for correct coaching context.
        TournamentSubFormat? subFormat = null;
        if (!isCash && source.TournamentId is { } tournamentId)
        {
            var tournament = await tournamentStore.FindAsync(userId, tournamentId, cancellationToken);
            subFormat = tournament?.SubFormat;
        }

        // Build context with strategic references.
        var contextFacts = BuildContext(source, format, stakesLevel, example, subFormat);

        var story = HandNarrator.Tell(example, opponentTypes);

        var prompt = new HandCommentaryPrompt(
            language,
            contextFacts,
            [("H1", story)],
            stakesLevel,
            format,
            subFormat,
            gameType);

        var outcome = await guard.RunAsync(
            userId, AiTask.HandCommentary,
            async (model, ct) => await model.CommentHandsAsync(prompt, ct),
            cancellationToken);

        if (outcome.Answer is not { } answer)
        {
            return ReportOutcome<HandCommentaryNote>.Fail(outcome.Failure!.Value);
        }

        var note = answer.Value.Hands.FirstOrDefault(n => n.Ref == "H1");
        if (note is null)
        {
            return ReportOutcome<HandCommentaryNote>.Fail(CoachingFailure.ModelFailed);
        }

        var stored = new StoredReport<HandCommentaryNote>(note, string.Empty, answer.Usage.Model, time.GetUtcNow());
        await reports.SaveAsync(userId, Kind, handId.ToString("D"), language, stored, cancellationToken);

        return ReportOutcome<HandCommentaryNote>.Of(
            new ReportView<HandCommentaryNote>(note, false, answer.Usage.Model, time.GetUtcNow()));
    }

    /// <summary>Builds a context string with game info and strategic references for the hero's spot.</summary>
    internal static string BuildContext(HandReplaySource source, TableFormat format, StakesLevel stakesLevel, ExampleHand example, TournamentSubFormat? subFormat = null)
    {
        var text = new StringBuilder();
        string Bb(decimal value) => value.ToString("0.#", CultureInfo.InvariantCulture) + " BB";

        var isCash = source.TournamentId is null;
        var heroSeat = example.Hand.Seats.FirstOrDefault(s => s.Player == example.Hand.Hero);
        var stackBb = heroSeat is not null && source.BigBlind > 0
            ? Math.Round((decimal)heroSeat.Stack / source.BigBlind, 1)
            : 0m;

        if (isCash)
        {
            var stakes = source.BigBlind >= 100 ? "NL" + (source.BigBlind / 100m).ToString("0", CultureInfo.InvariantCulture) : "micro stakes";
            text.AppendLine(CultureInfo.InvariantCulture, $"Cash game hand ({stakes}, {format}).");
        }
        else
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Tournament hand (level {example.Level}, {format}).");
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"Hero stack: {Bb(stackBb)}.");

        // Resolve hero position for reference injection.
        var positions = PositionResolver.Resolve(example.Hand);
        if (!positions.TryGetValue(example.Hand.Hero, out var heroPosition))
        {
            return text.ToString();
        }

        var band = stackBb < 25m ? StackBand.Short : stackBb < 40m ? StackBand.Mid : StackBand.Deep;

        // Detect the first preflop raiser (opener) and whether they shoved.
        var preflopActions = example.Hand.Actions
            .Where(a => a.Street == Street.Preflop && a.Kind is ActionKind.Raise or ActionKind.Bet)
            .ToList();
        var firstRaiser = preflopActions.FirstOrDefault();
        PokerPosition? openerPosition = firstRaiser is not null && positions.TryGetValue(firstRaiser.Player, out var op) ? op : null;
        var openerShoved = firstRaiser is { IsAllIn: true };

        // Opening range reference.
        if (heroPosition != PokerPosition.BigBlind)
        {
            if (stackBb < ReferenceRanges.MinStackBigBlinds)
            {
                var chart = PushFoldNash.Solve(format, (int)Math.Round(stackBb));
                var shoveRange = chart.Shove(heroPosition);
                if (shoveRange.Count > 0)
                {
                    var share = ReferenceOpeningRanges.ComboShare(shoveRange);
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"Nash push/fold reference at {HandNarrator.Label(heroPosition)} {(int)stackBb}BB: shove {share * 100m:0}% of hands.");
                }
            }
            else
            {
                var notation = ReferenceOpeningRanges.NotationFor(band, format, heroPosition, stakesLevel);
                if (notation is not null)
                {
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"Reference open from {HandNarrator.Label(heroPosition)} at {Bb(stackBb)}: {notation}.");
                }

                var sizing = ReferenceSizings.Open(heroPosition, stackBb, format);
                if (sizing.Best is { IsAllIn: false } && sizing.BestRaiseToBigBlinds is { } best)
                {
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"Reference open sizing from {HandNarrator.Label(heroPosition)} at {Bb(stackBb)}: raise to {best:0.#} BB ({sizing.Min:0.#}–{sizing.Max:0.#} BB).");
                }

                // HU SB limp context.
                if (format == TableFormat.HeadsUp && heroPosition == PokerPosition.SmallBlind)
                {
                    var limpFact = ReferenceHuStrategy.SbLimpFact(stakesLevel, band);
                    if (limpFact is not null)
                    {
                        text.AppendLine(CultureInfo.InvariantCulture, $"{limpFact}");
                    }
                }
            }
        }
        else
        {
            // Hero is BB: inject defence references.
            if (openerPosition is { } opener)
            {
                if (openerShoved && stackBb < ReferenceRanges.MinStackBigBlinds)
                {
                    // Nash calling range BB vs shove.
                    var chart = PushFoldNash.Solve(format, (int)Math.Round(stackBb));
                    var callRange = chart.Call(PokerPosition.BigBlind, opener);
                    if (callRange.Count > 0)
                    {
                        var share = ReferenceOpeningRanges.ComboShare(callRange);
                        text.AppendLine(CultureInfo.InvariantCulture,
                            $"Nash calling range BB vs {HandNarrator.Label(opener)} shove at {(int)stackBb}BB: call {share * 100m:0}% of hands.");
                    }
                }
                else if (ReferenceDefenceRanges.Covers(band))
                {
                    // Standard defence ranges (call + 3-bet) vs an open.
                    var defence = ReferenceDefenceRanges.For(band, format, PokerPosition.BigBlind, opener);
                    if (defence is not null)
                    {
                        text.AppendLine(CultureInfo.InvariantCulture,
                            $"Reference BB defence vs {HandNarrator.Label(opener)} open at {Bb(stackBb)}: call {defence.CallNotation}; 3-bet {defence.ThreeBetNotation}.");
                    }
                }
            }
        }

        // Vs 3-bet reference: when hero opened and faces a single 3-bet.
        if (firstRaiser?.Player == example.Hand.Hero && openerPosition is not null
            && ReferenceVsThreeBetRanges.Covers(band) && preflopActions.Count > 1)
        {
            var threeBetAction = preflopActions[1];
            if (threeBetAction.Player != example.Hand.Hero
                && positions.TryGetValue(threeBetAction.Player, out var threeBettorPos))
            {
                var vs3Bet = ReferenceVsThreeBetRanges.For(band, format, heroPosition, threeBettorPos);
                if (vs3Bet is not null)
                {
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"Reference vs 3-bet from {HandNarrator.Label(threeBettorPos)} at {Bb(stackBb)}: call {vs3Bet.CallNotation}; 4-bet {vs3Bet.FourBetNotation}.");
                }
            }
        }

        // HU BB raise-vs-limp context.
        if (format == TableFormat.HeadsUp && heroPosition == PokerPosition.BigBlind
            && stackBb >= ReferenceHuStrategy.MinLimpStack)
        {
            var bbFact = ReferenceHuStrategy.BbVsLimpFact(band);
            if (bbFact is not null)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"{bbFact}");
            }
        }

        // Postflop c-bet reference: when hero was the preflop raiser and the hand reached the flop.
        if (firstRaiser?.Player == example.Hand.Hero && source.Board.Count >= 3)
        {
            ReadOnlySpan<Card> flop = [source.Board[0], source.Board[1], source.Board[2]];
            var texture = BoardClassifier.Classify(flop);
            var heroIsIp = IsHeroInPositionPostflop(example.Hand, positions, heroPosition);
            var (frequency, size) = ReferenceCbetRanges.For(texture, heroIsIp);
            var sizeLabel = size switch
            {
                CbetSize.Small => "small (25-33% pot)",
                CbetSize.Medium => "medium (50-66% pot)",
                CbetSize.Large => "large (75-100% pot)",
                _ => size.ToString(),
            };
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Flop texture: {texture}. Reference c-bet frequency: {frequency * 100m:0}% at {sizeLabel} sizing.");
        }

        // Multiway and SPR context when the hand reached the flop.
        if (source.Board.Count >= 3)
        {
            var foldedPreflop = example.Hand.Actions
                .Where(a => a.Street == Street.Preflop && a.Kind == ActionKind.Fold)
                .Select(a => a.Player)
                .ToHashSet(StringComparer.Ordinal);
            var allActive = example.Hand.Actions
                .Select(a => a.Player)
                .ToHashSet(StringComparer.Ordinal);
            var playersToFlop = allActive.Count - foldedPreflop.Count;
            if (playersToFlop >= 3)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"Multiway pot: {playersToFlop} players to the flop.");
            }

            var potAtFlop = example.Hand.Actions
                .Where(a => a.Street == Street.Preflop)
                .Sum(a => a.Amount);
            if (heroSeat is not null && potAtFlop > 0)
            {
                var heroPreflop = example.Hand.Actions
                    .Where(a => a.Street == Street.Preflop && a.Player == example.Hand.Hero)
                    .Sum(a => a.Amount);
                var spr = Math.Round((decimal)(heroSeat.Stack - heroPreflop) / potAtFlop, 1);
                text.AppendLine(CultureInfo.InvariantCulture, $"Stack-to-pot ratio at flop: {spr:0.#}.");
            }
        }

        // Preflop all-in equity for the variance verdict.
        if (source.AllInEquity is { } equity)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Preflop all-in, hero's computed equity: {equity * 100m:0}%.");
        }

        // ICM context for tournament hands.
        if (!isCash)
        {
            var icm = IcmContext.Resolve(format, GameType.Tournament, subFormat);
            if (icm.Pressure != IcmPressure.None)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"ICM pressure: {icm.Pressure}. Typical bubble factor: {icm.TypicalBubbleFactor:0.00}.");
            }
        }

        return text.ToString();
    }

    /// <summary>Whether the hero acts last postflop (in position) among players who did not fold preflop.</summary>
    private static bool IsHeroInPositionPostflop(
        HandForAnalysis hand,
        IReadOnlyDictionary<string, PokerPosition> positions,
        PokerPosition heroPosition)
    {
        var preflopFolders = new HashSet<string>(
            hand.Actions
                .Where(a => a.Street == Street.Preflop && a.Kind == ActionKind.Fold)
                .Select(a => a.Player),
            StringComparer.Ordinal);

        var heroOrder = PostflopOrder(heroPosition);
        return !hand.Seats
            .Where(s => s.Player != hand.Hero && !preflopFolders.Contains(s.Player))
            .Any(s => positions.TryGetValue(s.Player, out var p) && PostflopOrder(p) > heroOrder);
    }

    /// <summary>Postflop acting order: SB first (0), BTN last (8).</summary>
    private static int PostflopOrder(PokerPosition position) => position switch
    {
        PokerPosition.SmallBlind => 0,
        PokerPosition.BigBlind => 1,
        PokerPosition.Utg => 2,
        PokerPosition.Utg1 => 3,
        PokerPosition.Utg2 => 4,
        PokerPosition.Lojack => 5,
        PokerPosition.Hijack => 6,
        PokerPosition.Cutoff => 7,
        PokerPosition.Button => 8,
        _ => -1,
    };
}
