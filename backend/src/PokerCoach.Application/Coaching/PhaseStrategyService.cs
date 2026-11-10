using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Coaching;

/// <summary>
/// Generates an AI strategy plan per tournament phase (early / middle / late),
/// based on the player's leaks in each phase. Tournament only — cash games have no phases.
/// </summary>
public sealed class PhaseStrategyService(
    ILeakService leaks,
    ICoachingReportStore reports,
    AiUsageGuard guard,
    TimeProvider time)
{
    internal const string Kind = "phase-strategy";

    /// <summary>2: Reference opening ranges injected per phase.</summary>
    internal const int Version = 2;
    public const int MinHands = 500;

    public async Task<ReportView<PhaseStrategyAdvice>?> GetAsync(Guid userId, string language, StakesLevel stakesLevel, CancellationToken cancellationToken)
    {
        var facts = await MeasureAsync(userId, stakesLevel, cancellationToken);
        if (facts is null) return null;

        var stored = await reports.FindAsync<PhaseStrategyAdvice>(userId, Kind, Kind, language, cancellationToken);
        return stored is null ? null : View(stored, Fingerprint(facts, language));
    }

    public async Task<ReportOutcome<PhaseStrategyAdvice>> GenerateAsync(Guid userId, string language, StakesLevel stakesLevel, CancellationToken cancellationToken)
    {
        var facts = await MeasureAsync(userId, stakesLevel, cancellationToken);
        if (facts is null)
            return ReportOutcome<PhaseStrategyAdvice>.Fail(CoachingFailure.NotFound);

        if (facts.TotalHands < MinHands)
            return ReportOutcome<PhaseStrategyAdvice>.Fail(CoachingFailure.NotEnoughData);

        var fingerprint = Fingerprint(facts, language);
        var stored = await reports.FindAsync<PhaseStrategyAdvice>(userId, Kind, Kind, language, cancellationToken);
        if (stored is not null && stored.Fingerprint == fingerprint)
            return ReportOutcome<PhaseStrategyAdvice>.Of(View(stored, fingerprint));

        var outcome = await guard.RunAsync(
            userId,
            AiTask.PhaseStrategy,
            (model, ct) => model.AdvisePhaseStrategyAsync(new PhaseStrategyPrompt(language, BuildFacts(facts), stakesLevel, facts.Format), ct),
            cancellationToken);
        if (outcome.Answer is not { } answer)
            return ReportOutcome<PhaseStrategyAdvice>.Fail(outcome.Failure!.Value);

        var report = new StoredReport<PhaseStrategyAdvice>(answer.Value, fingerprint, answer.Usage.Model, time.GetUtcNow());
        await reports.SaveAsync(userId, Kind, Kind, language, report, cancellationToken);
        return ReportOutcome<PhaseStrategyAdvice>.Of(View(report, fingerprint));
    }

    internal sealed record PhaseFacts(TournamentPhase Phase, int Hands, IReadOnlyList<Leak> ConfirmedLeaks, IReadOnlyList<Leak> PossibleLeaks);

    internal sealed record PhaseStrategyFacts(int TotalHands, IReadOnlyList<PhaseFacts> Phases, TableFormat Format = TableFormat.SixMax, StakesLevel StakesLevel = StakesLevel.Low);

    private async Task<PhaseStrategyFacts?> MeasureAsync(Guid userId, StakesLevel stakesLevel, CancellationToken cancellationToken)
    {
        // Overall leak analysis (no phase filter) to get total hands and check we have data.
        var overall = await leaks.GetAsync(userId, format: null, from: null, to: null, stakesLevel, cancellationToken);
        if (overall.Hands == 0) return null;

        var phaseTasks = new[] { TournamentPhase.Early, TournamentPhase.Middle, TournamentPhase.Late }
            .Select(async phase =>
            {
                var analysis = await leaks.GetAsync(userId, format: null, from: null, to: null, stakesLevel, cancellationToken, phase: phase);
                var confirmed = analysis.Report.Leaks.Where(l => l.Confidence == LeakConfidence.Confirmed).ToList();
                var possible = analysis.Report.Leaks.Where(l => l.Confidence == LeakConfidence.Possible).ToList();
                return new PhaseFacts(phase, analysis.Hands, confirmed, possible);
            })
            .ToList();
        var phases = (await Task.WhenAll(phaseTasks)).ToList();

        return new PhaseStrategyFacts(overall.Hands, phases, overall.Format, stakesLevel);
    }

    internal static string BuildFacts(PhaseStrategyFacts facts)
    {
        string Pct(decimal ratio) => (ratio * 100m).ToString("0.#", CultureInfo.InvariantCulture) + " %";
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Tournament phase strategy analysis — {facts.TotalHands} hands total.");
        text.AppendLine();

        foreach (var phase in facts.Phases)
        {
            var label = phase.Phase switch
            {
                TournamentPhase.Early => "EARLY (levels 1-6, deep stacks 40+ BB)",
                TournamentPhase.Middle => "MIDDLE (levels 7-12, medium stacks 20-40 BB)",
                TournamentPhase.Late => "LATE (levels 13+, short stacks <20 BB, antes significant)",
                _ => phase.Phase.ToString(),
            };
            text.AppendLine(CultureInfo.InvariantCulture, $"=== {label} — {phase.Hands} hands ===");

            if (phase.ConfirmedLeaks.Count > 0)
            {
                text.AppendLine("Confirmed leaks:");
                foreach (var l in phase.ConfirmedLeaks)
                    AppendLeak(text, l, Pct);
            }

            if (phase.PossibleLeaks.Count > 0)
            {
                text.AppendLine("Possible leaks:");
                foreach (var l in phase.PossibleLeaks)
                    AppendLeak(text, l, Pct);
            }

            if (phase.ConfirmedLeaks.Count == 0 && phase.PossibleLeaks.Count == 0)
                text.AppendLine("No leaks detected in this phase.");

            if (phase.Hands < 200)
                text.AppendLine("⚠ Small sample: figures may be unreliable.");

            // Reference opening ranges for the typical stack band of this phase.
            var phaseBand = phase.Phase switch
            {
                TournamentPhase.Early => StackBand.Deep,
                TournamentPhase.Middle => StackBand.Mid,
                _ => StackBand.Short,
            };
            var samplePositions = new[] { PokerPosition.Cutoff, PokerPosition.Button, PokerPosition.SmallBlind };
            var rangeLines = samplePositions
                .Select(p => (Pos: p, Notation: ReferenceOpeningRanges.NotationFor(phaseBand, facts.Format, p, facts.StakesLevel)))
                .Where(x => x.Notation is not null)
                .ToList();
            if (rangeLines.Count > 0)
            {
                text.AppendLine($"Reference opening ranges ({phaseBand} stack):");
                foreach (var (pos, notation) in rangeLines)
                    text.AppendLine(CultureInfo.InvariantCulture, $"  {HandNarrator.Label(pos)}: {notation}");
            }

            text.AppendLine();
        }

        text.AppendLine("Instructions: for each phase, give 2-3 concrete playing instructions adapted to the player's leaks in that phase. Cite which leaks motivate each instruction. If a phase has no leaks, give general strategic advice appropriate for that stack depth.");
        return text.ToString();
    }

    private static void AppendLeak(StringBuilder text, Leak leak, Func<decimal, string> pct)
    {
        var position = leak.Position is { } p ? $" ({p})" : " (global)";
        var direction = leak.Direction == LeakDirection.TooHigh ? "too high" : "too low";
        text.AppendLine(CultureInfo.InvariantCulture,
            $"  {leak.Stat} {direction}{position}: rate {pct(leak.Rate)}, expected {pct(leak.Range.Min)}–{pct(leak.Range.Max)}, {leak.Opportunities} opportunities");
    }

    internal static string Fingerprint(PhaseStrategyFacts facts, string language)
    {
        var parts = new List<string>
        {
            Version.ToString(CultureInfo.InvariantCulture),
            facts.TotalHands.ToString(CultureInfo.InvariantCulture),
        };
        foreach (var phase in facts.Phases)
        {
            parts.Add(phase.Phase.ToString());
            parts.Add(phase.Hands.ToString(CultureInfo.InvariantCulture));
            parts.Add(phase.ConfirmedLeaks.Count.ToString(CultureInfo.InvariantCulture));
            parts.Add(phase.PossibleLeaks.Count.ToString(CultureInfo.InvariantCulture));
        }

        parts.Add(language);
        var key = string.Join('|', parts);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    private static ReportView<PhaseStrategyAdvice> View(StoredReport<PhaseStrategyAdvice> stored, string fingerprint) =>
        new(stored.Report, stored.Fingerprint != fingerprint, stored.Model, stored.CreatedAt);
}
