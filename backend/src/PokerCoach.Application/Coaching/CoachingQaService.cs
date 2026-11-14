using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Coaching;

/// <summary>The answer to a follow-up question, or why there is none.</summary>
public sealed record QaOutcome(CoachingQaAnswer? Answer, string? Model, DateTimeOffset? CreatedAt, CoachingFailure? Failure)
{
    public static QaOutcome Of(CoachingQaAnswer answer, string model, DateTimeOffset createdAt) => new(answer, model, createdAt, null);

    public static QaOutcome Fail(CoachingFailure failure) => new(null, null, null, failure);
}

/// <summary>
/// Answers a follow-up question about an existing coaching report (Q&amp;A). The original report text is
/// sent as context; each question is stateless (no conversation history in v1).
/// </summary>
public sealed class CoachingQaService(AiUsageGuard guard, TimeProvider time)
{
    /// <summary>Maximum length of the player's question, in characters.</summary>
    public const int MaxQuestionLength = 500;

    /// <summary>Report kinds accepted by the endpoint; kept in sync with existing report types.</summary>
    public static readonly IReadOnlySet<string> ValidReportKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "tournament-debrief",
        "cash-debrief",
        "spin-session-debrief",
        "week-review",
        "monthly-report",
        "leak-explanation",
        "strategy-plan",
        "phase-strategy",
        "bankroll-coach",
        "tournament-selection",
        "player-profile",
        "opponent-coaching",
        "hand-commentary",
    };

    public async Task<QaOutcome> AskAsync(
        Guid userId,
        string reportContext,
        string reportKind,
        string question,
        string language,
        StakesLevel stakesLevel,
        TableFormat format,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reportContext))
        {
            return QaOutcome.Fail(CoachingFailure.NotFound);
        }

        var prompt = new CoachingQaPrompt(language, reportContext, reportKind, question, stakesLevel, format);
        var outcome = await guard.RunAsync(
            userId,
            AiTask.CoachingQa,
            (model, ct) => model.AnswerQuestionAsync(prompt, ct),
            cancellationToken);

        return outcome.Answer is { } answer
            ? QaOutcome.Of(answer.Value, answer.Usage.Model, time.GetUtcNow())
            : QaOutcome.Fail(outcome.Failure!.Value);
    }
}
