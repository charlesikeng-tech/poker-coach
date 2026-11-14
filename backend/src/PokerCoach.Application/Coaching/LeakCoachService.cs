using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PokerCoach.Application.Hands;
using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Coaching;

public enum CoachingFailure
{
    /// <summary>No model configured (no API key).</summary>
    Unavailable,

    /// <summary>The statistic is not (or no longer) a leak with the current figures.</summary>
    NotALeak,

    /// <summary>The user reached the daily number of new explanations.</summary>
    DailyLimitReached,

    /// <summary>The feature is in the Pro plan only (ADR-0014).</summary>
    PlanRequired,

    /// <summary>The Free plan's monthly allowance is used up (ADR-0014).</summary>
    PlanLimitReached,

    /// <summary>The monthly spend cap is reached, for everyone.</summary>
    BudgetExhausted,

    /// <summary>The provider failed or answered outside the schema.</summary>
    ModelFailed,

    /// <summary>The subject (tournament, week) does not exist for this user.</summary>
    NotFound,

    /// <summary>Hand facts are still being computed: figures would be partial.</summary>
    HandsPending,

    /// <summary>Too little played to say anything worth paying for.</summary>
    NotEnoughData,
}

public sealed record CoachingOutcome(StoredExplanation? Explanation, CoachingFailure? Failure)
{
    public static CoachingOutcome Of(StoredExplanation explanation) => new(explanation, null);

    public static CoachingOutcome Fail(CoachingFailure failure) => new(null, failure);
}

/// <summary>
/// Explains one detected leak with the player's own hands (ADR-0008). The figures come from our leak
/// analysis; the model only writes. An explanation is stored and reused until its inputs change.
/// </summary>
public sealed class LeakCoachService(
    ILeakService leaks,
    ICoachingStore store,
    AiUsageGuard guard,
    CoachingOptions options,
    IOpponentStatsReader opponentStatsReader,
    TimeProvider time)
{

    public async Task<CoachingOutcome> ExplainAsync(
        Guid userId,
        LeakStat stat,
        PokerPosition? position,
        LeakDirection direction,
        TableFormat? format,
        DateTimeOffset? from,
        string language,
        StakesLevel stakesLevel,
        CancellationToken cancellationToken,
        GameType? gameType = null)
    {
        var analysis = await leaks.GetAsync(userId, format, from, null, stakesLevel, cancellationToken, gameType);
        var leak = analysis.Report.Leaks.FirstOrDefault(l => l.Stat == stat && l.Position == position && l.Direction == direction);
        if (leak is null)
        {
            return CoachingOutcome.Fail(CoachingFailure.NotALeak);
        }

        var fingerprint = Fingerprint(leak, analysis.Format, language, analysis.ReferenceVersion);
        var cached = await store.FindExplanationAsync(userId, fingerprint, cancellationToken);
        if (cached is not null)
        {
            return CoachingOutcome.Of(cached);
        }

        IReadOnlyDictionary<PokerPosition, (int Made, int Opportunities)>? positionRates = null;
        if (leak.Position is null && !leak.Stat.IsSizing())
        {
            var counts = await leaks.CountAsync(userId, analysis.Format, from, null, cancellationToken, gameType);
            positionRates = counts.ByPosition
                .Select(kvp => (Position: kvp.Key, Measure: LeakDetector.Measure(stat, kvp.Value)))
                .Where(x => x.Measure.Opportunities >= 10)
                .ToDictionary(x => x.Position, x => x.Measure);
        }

        var situation = new LeakSituation(stat, position, direction, ReferenceRanges.MinStackBigBlinds, analysis.Format);
        IReadOnlyList<ExampleHandLabel> labels = [];
        var outcome = await guard.RunAsync(
            userId,
            AiTask.LeakExplanation,
            async (model, ct) =>
            {
                var examples = await store.FindExampleHandsAsync(userId, situation, options.ExampleHands, HeroHandFacts.Version, ct);
                var opponentNames = HandNarrator.OpponentNames(examples);
                var opponentTypes = opponentNames.Count > 0
                    ? HandNarrator.ClassifyOpponents(await opponentStatsReader.GetByUserAsync(userId, opponentNames, ct))
                    : new Dictionary<string, PlayerType>();
                labels = examples
                    .Select((e, i) =>
                    {
                        var facts = HandAnalyzer.Analyze(e.Hand);
                        return new ExampleHandLabel($"H{i + 1}", e.HandId, e.StartedAt, e.Level, facts.Position, e.HeroCards, facts.StackInBigBlinds);
                    })
                    .ToList();
                var prompt = new ExplanationPrompt(
                    language,
                    Facts(leak, analysis.Format, positionRates),
                    examples.Select((e, i) => (labels[i].Ref, HandNarrator.Tell(e, opponentTypes))).ToList(),
                    gameType ?? GameType.Tournament,
                    stakesLevel,
                    analysis.Format);
                return await model.ExplainAsync(prompt, ct);
            },
            cancellationToken);
        if (outcome.Answer is not { } answer)
        {
            return CoachingOutcome.Fail(outcome.Failure!.Value);
        }

        // The model may only cite hands we gave it.
        var known = labels.Select(l => l.Ref).ToHashSet(StringComparer.Ordinal);
        var explanation = answer.Value with
        {
            Hands = answer.Value.Hands.Where(h => known.Contains(h.Ref)).ToList(),
        };
        var cited = explanation.Hands.Select(h => h.Ref).ToHashSet(StringComparer.Ordinal);
        var stored = new StoredExplanation(explanation, labels.Where(l => cited.Contains(l.Ref)).ToList(), answer.Usage.Model, time.GetUtcNow());
        await store.SaveExplanationAsync(userId, fingerprint, language, stored, cancellationToken);
        return CoachingOutcome.Of(stored);
    }

    /// <summary>The leak in plain facts, all computed by us.</summary>
    internal static string Facts(Leak leak, TableFormat format, IReadOnlyDictionary<PokerPosition, (int Made, int Opportunities)>? byPosition = null)
    {
        string Pct(decimal ratio) => (ratio * 100m).ToString("0.#", CultureInfo.InvariantCulture) + " %";
        string PotFraction(decimal ratio) => (ratio * 100m).ToString("0.#", CultureInfo.InvariantCulture) + " % pot";
        var formatLabel = format switch
        {
            TableFormat.HeadsUp => "heads-up",
            TableFormat.SuperShortHanded => "3-max",
            TableFormat.FullRing => "full-ring",
            _ => "6-max",
        };

        // Sizing leaks measure a continuous average (pot fraction), not a frequency rate.
        if (leak.Stat.IsSizing())
        {
            var streetLabel = leak.Stat switch
            {
                LeakStat.CbetFlopSizing => "flop c-bet",
                LeakStat.CbetTurnSizing => "turn barrel",
                LeakStat.CbetRiverSizing => "river barrel",
                _ => leak.Stat.ToString(),
            };
            return $"Statistic: {streetLabel} sizing, {formatLabel} tables. "
                + $"Player's average size: {PotFraction(leak.Rate)} over {leak.Opportunities} c-bets. "
                + $"Reference for solid regulars at these stakes: {PotFraction(leak.Range.Min)}–{PotFraction(leak.Range.Max)}. "
                + $"Direction: {(leak.Direction == LeakDirection.TooHigh ? "sizing too large" : "sizing too small")}; "
                + $"confidence: {(leak.Confidence == LeakConfidence.Confirmed ? "confirmed" : "possible, sample still small")}. "
                + "Only hands with 15+ big blinds are counted.";
        }

        var where = leak.Position is { } p ? $" from {HandNarrator.Label(p)}" : string.Empty;
        var result = $"Statistic: {leak.Stat}{where}, {formatLabel} tables. "
            + $"Player's rate: {Pct(leak.Rate)} over {leak.Opportunities} situations "
            + $"(95 % interval {Pct(leak.IntervalLow)}–{Pct(leak.IntervalHigh)}). "
            + $"Reference for solid regulars at these stakes: {Pct(leak.Range.Min)}–{Pct(leak.Range.Max)}. "
            + $"Direction: {(leak.Direction == LeakDirection.TooHigh ? "too high" : "too low")}; "
            + $"confidence: {(leak.Confidence == LeakConfidence.Confirmed ? "confirmed" : "possible, sample still small")}. "
            + "Only hands with 15+ big blinds are counted.";
        if (byPosition is { Count: > 0 })
        {
            var lines = byPosition
                .Where(kvp => kvp.Value.Opportunities > 0)
                .Select(kvp => $"{HandNarrator.Label(kvp.Key)} {Pct((decimal)kvp.Value.Made / kvp.Value.Opportunities)}")
                .ToList();
            if (lines.Count > 0)
            {
                result += $"\nBreakdown by position: {string.Join(", ", lines)}.";
            }
        }

        return result;
    }

    /// <summary>
    /// Bump when the coach's instructions change in a way the player would see (wording, tone): stored
    /// explanations written under the old ones are then written again. 2: informal address, English poker
    /// terms ("leak" never translated). 3: accents checked (mojibake repaired or rejected, ModelText).
    /// 4: structured actions (spot/advice/why), next_session_focus, raises narrated with total amount.
    /// 5: format-aware context (Spin/SNG for HU/3-max instead of MTT), correct format label in facts.
    /// 6: sizing leak support (average pot fraction instead of frequency rate).
    /// </summary>
    internal const int ExplanationVersion = 6;

    /// <summary>
    /// What makes an explanation still valid: the leak, its confidence and its rate to the percent. A few
    /// more hands that do not move the rate reuse the same explanation instead of paying for a new one.
    /// </summary>
    internal static string Fingerprint(Leak leak, TableFormat format, string language, int referenceVersion)
    {
        var key = string.Join(
            '|',
            ExplanationVersion.ToString(CultureInfo.InvariantCulture),
            format,
            leak.Stat,
            leak.Position?.ToString() ?? "-",
            leak.Direction,
            leak.Confidence,
            Math.Round(leak.Rate * 100m).ToString(CultureInfo.InvariantCulture),
            referenceVersion.ToString(CultureInfo.InvariantCulture),
            language);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }
}
