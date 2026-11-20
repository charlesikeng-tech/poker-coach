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
/// sent as context; each question is stateless (no conversation history in v1). Relevant memories from
/// previous interactions are injected into the prompt, and new facts are extracted after the answer.
/// </summary>
public sealed class CoachingQaService(
    AiUsageGuard guard,
    ICoachingMemoryStore memoryStore,
    ICoachingModel coachingModel,
    TimeProvider time)
{
    /// <summary>Maximum length of the player's question, in characters.</summary>
    public const int MaxQuestionLength = 500;

    /// <summary>Memories injected into the prompt as context.</summary>
    internal const int MemoryRetrievalLimit = 10;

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

    /// <summary>
    /// Streams the answer to a follow-up question as SSE events. The guard handles reservation and settlement.
    /// Memories are retrieved before the call and extracted (fire-and-forget) from the final answer.
    /// </summary>
    public async IAsyncEnumerable<CoachingStreamEvent> AskStreamAsync(
        Guid userId,
        string reportContext,
        string reportKind,
        string question,
        string language,
        StakesLevel stakesLevel,
        TableFormat format,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var memories = await RetrieveMemoriesSafeAsync(userId, question, cancellationToken);
        var enrichedContext = EnrichWithMemories(reportContext, memories);
        var prompt = new CoachingQaPrompt(language, enrichedContext, reportKind, question, stakesLevel, format);

        string? finalAnswer = null;
        await foreach (var evt in guard.RunStreamAsync(
            userId,
            AiTask.CoachingQa,
            (model, ct) => model.AnswerQuestionStreamAsync(prompt, ct),
            cancellationToken))
        {
            if (evt.Type == "done" && evt.Answer is not null)
            {
                finalAnswer = evt.Answer;
            }

            yield return evt;
        }

        if (finalAnswer is not null)
        {
            _ = ExtractAndSaveMemoriesSafeAsync(userId, question, finalAnswer, language);
        }
    }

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

        var memories = await RetrieveMemoriesSafeAsync(userId, question, cancellationToken);
        var enrichedContext = EnrichWithMemories(reportContext, memories);
        var prompt = new CoachingQaPrompt(language, enrichedContext, reportKind, question, stakesLevel, format);
        var outcome = await guard.RunAsync(
            userId,
            AiTask.CoachingQa,
            (model, ct) => model.AnswerQuestionAsync(prompt, ct),
            cancellationToken);

        if (outcome.Answer is not { } answer)
        {
            return QaOutcome.Fail(outcome.Failure!.Value);
        }

        _ = ExtractAndSaveMemoriesSafeAsync(userId, question, answer.Value.Answer, language);
        return QaOutcome.Of(answer.Value, answer.Usage.Model, time.GetUtcNow());
    }

    /// <summary>Best-effort: a failure retrieving memories must not block the Q&amp;A.</summary>
    private async Task<IReadOnlyList<CoachingMemory>> RetrieveMemoriesSafeAsync(Guid userId, string question, CancellationToken cancellationToken)
    {
        try
        {
            return await memoryStore.SearchAsync(userId, question, MemoryRetrievalLimit, cancellationToken);
        }
        catch
        {
            return [];
        }
    }

    internal static string EnrichWithMemories(string reportContext, IReadOnlyList<CoachingMemory> memories)
    {
        if (memories.Count == 0)
        {
            return reportContext;
        }

        var lines = string.Join("\n", memories.Select(m => $"- {m.Fact}"));
        return $"--- What you know about this player ---\n{lines}\n--- End of player context ---\n\n{reportContext}";
    }

    /// <summary>Fire-and-forget: extraction failure must never affect the Q&amp;A response.</summary>
    private async Task ExtractAndSaveMemoriesSafeAsync(Guid userId, string question, string answer, string language)
    {
        try
        {
            var facts = await coachingModel.ExtractMemoriesAsync(question, answer, language, CancellationToken.None);
            if (facts.Count > 0)
            {
                await memoryStore.SaveAsync(userId, facts, "coaching-qa", CancellationToken.None);
            }
        }
        catch
        {
            // Best-effort: extraction is an optimization, not a critical path.
        }
    }
}
