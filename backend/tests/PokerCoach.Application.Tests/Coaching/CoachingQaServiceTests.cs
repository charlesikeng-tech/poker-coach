using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Tests.Subscriptions;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Coaching;

public sealed class CoachingQaServiceTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryAiUsageLedger ledger = new();
    private readonly CoachingOptions options = new() { MonthlyBudgetUsd = 20m };
    private readonly FakeQaModel model = new();
    private readonly FakeMemoryStore memoryStore = new();

    // ── Streaming ──────────────────────────────────────────────────────

    [Fact]
    public async Task AskStream_yields_thinking_delta_and_done_events()
    {
        var events = await CollectStreamEventsAsync("Your RFI from BTN is 20%.", "How to fix?");

        Assert.Contains(events, e => e.Type == "thinking");
        Assert.Contains(events, e => e.Type == "thinking_done");
        Assert.Contains(events, e => e.Type == "delta");

        var done = Assert.Single(events, e => e.Type == "done");
        Assert.NotNull(done.Answer);
        Assert.Equal("fake-model", done.Model);
        Assert.NotNull(done.Usage);
    }

    [Fact]
    public async Task AskStream_returns_error_when_model_unavailable()
    {
        model.Available = false;

        var events = await CollectStreamEventsAsync("context", "question?");

        var error = Assert.Single(events, e => e.Type == "error");
        Assert.Equal("UNAVAILABLE", error.Message);
    }

    // ── Memory retrieval ───────────────────────────────────────────────

    [Fact]
    public async Task AskStream_injects_memories_into_prompt()
    {
        memoryStore.Memories.Add(new CoachingMemory(Guid.NewGuid(), "Player plays NL50 cash", "coaching-qa", DateTimeOffset.UtcNow));

        await CollectStreamEventsAsync("RFI from BTN is 20%.", "How to fix?");

        Assert.NotNull(model.LastReceivedPrompt);
        Assert.Contains("What you know about this player", model.LastReceivedPrompt.ReportContext, StringComparison.Ordinal);
        Assert.Contains("Player plays NL50 cash", model.LastReceivedPrompt.ReportContext, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AskStream_works_without_memories()
    {
        var events = await CollectStreamEventsAsync("RFI from BTN is 20%.", "How to fix?");

        Assert.NotNull(model.LastReceivedPrompt);
        Assert.DoesNotContain("What you know about this player", model.LastReceivedPrompt!.ReportContext, StringComparison.Ordinal);
        Assert.Contains(events, e => e.Type == "done");
    }

    [Fact]
    public async Task AskStream_tolerates_memory_retrieval_failure()
    {
        memoryStore.FailOnSearch = true;

        var events = await CollectStreamEventsAsync("context", "question?");

        // Should still complete normally despite memory failure.
        Assert.Contains(events, e => e.Type == "done");
    }

    // ── Memory extraction ──────────────────────────────────────────────

    [Fact]
    public async Task AskStream_extracts_memories_after_done()
    {
        await CollectStreamEventsAsync("context", "How to fix my BTN fold?");

        // Give fire-and-forget a moment to complete.
        await Task.Delay(100, Ct);

        Assert.True(model.ExtractCalled, "ExtractMemoriesAsync should have been called after streaming.");
    }

    // ── Non-streaming with memories ────────────────────────────────────

    [Fact]
    public async Task Ask_injects_memories_into_prompt()
    {
        model.QaAnswer = new CoachingQaAnswer("Open wider from the button.");
        memoryStore.Memories.Add(new CoachingMemory(Guid.NewGuid(), "Player struggles with 3-bet pots", "coaching-qa", DateTimeOffset.UtcNow));

        var outcome = await Service().AskAsync(UserId, "RFI from BTN is 20%.", "leak-explanation", "How to fix?", "en", StakesLevel.Low, TableFormat.SixMax, Ct);

        Assert.NotNull(outcome.Answer);
        Assert.NotNull(model.LastQaPrompt);
        Assert.Contains("What you know about this player", model.LastQaPrompt.ReportContext, StringComparison.Ordinal);
        Assert.Contains("Player struggles with 3-bet pots", model.LastQaPrompt.ReportContext, StringComparison.Ordinal);
    }

    // ── EnrichWithMemories (unit) ──────────────────────────────────────

    [Fact]
    public void EnrichWithMemories_prepends_player_context_block()
    {
        var memories = new List<CoachingMemory>
        {
            new(Guid.NewGuid(), "Plays NL50", "coaching-qa", DateTimeOffset.UtcNow),
            new(Guid.NewGuid(), "Struggles with 3-bet pots", "coaching-qa", DateTimeOffset.UtcNow),
        };

        var enriched = CoachingQaService.EnrichWithMemories("Original report", memories);

        Assert.StartsWith("--- What you know about this player ---", enriched, StringComparison.Ordinal);
        Assert.Contains("- Plays NL50", enriched, StringComparison.Ordinal);
        Assert.Contains("- Struggles with 3-bet pots", enriched, StringComparison.Ordinal);
        Assert.EndsWith("Original report", enriched, StringComparison.Ordinal);
    }

    [Fact]
    public void EnrichWithMemories_returns_original_when_no_memories()
    {
        var enriched = CoachingQaService.EnrichWithMemories("Original report", []);

        Assert.Equal("Original report", enriched);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private CoachingQaService Service() =>
        new(new AiUsageGuard(ledger, model, options, BillingFakes.Unbilled(time), time), memoryStore, model, time);

    private async Task<List<CoachingStreamEvent>> CollectStreamEventsAsync(string reportContext, string question)
    {
        var events = new List<CoachingStreamEvent>();
        await foreach (var evt in Service().AskStreamAsync(UserId, reportContext, "leak-explanation", question, "en", StakesLevel.Low, TableFormat.SixMax, Ct))
        {
            events.Add(evt);
        }

        return events;
    }

    // ── Fakes ───────────────────────────────────────────────────────────

    internal sealed class FakeMemoryStore : ICoachingMemoryStore
    {
        public List<CoachingMemory> Memories { get; } = [];

        public bool FailOnSearch { get; set; }

        public Task<IReadOnlyList<CoachingMemory>> SearchAsync(Guid userId, string query, int limit, CancellationToken cancellationToken)
        {
            if (FailOnSearch) throw new InvalidOperationException("Simulated memory store failure");
            return Task.FromResult<IReadOnlyList<CoachingMemory>>(Memories.Take(limit).ToList());
        }

        public Task SaveAsync(Guid userId, IReadOnlyList<string> facts, string sourceKind, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Memories.Count);
    }

    /// <summary>Fake model that supports both streaming and non-streaming Q&amp;A.</summary>
    private sealed class FakeQaModel : ICoachingModel
    {
        public bool Available { get; set; } = true;

        public CoachingQaPrompt? LastReceivedPrompt { get; private set; }

        public CoachingQaPrompt? LastQaPrompt { get; private set; }

        public CoachingQaAnswer QaAnswer { get; set; } = new("Default answer");

        public bool ExtractCalled { get; private set; }

        public bool IsAvailable => Available;

        public ModelUsage Ceiling(AiTask task) => new("fake-model", 30_000, 4_000, 0, 0);

        public async IAsyncEnumerable<CoachingStreamEvent> AnswerQuestionStreamAsync(
            CoachingQaPrompt prompt,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            LastReceivedPrompt = prompt;
            await Task.Yield();

            yield return CoachingStreamEvent.Thinking("Thinking about this...");
            yield return CoachingStreamEvent.ThinkingDone(100);
            yield return CoachingStreamEvent.Delta("Open wider from ");
            yield return CoachingStreamEvent.Delta("the button.");
            yield return CoachingStreamEvent.Done(
                "Open wider from the button.",
                "fake-model",
                new ModelUsage("fake-model", 500, 100, 0, 0));
        }

        public Task<ModelAnswer<CoachingQaAnswer>> AnswerQuestionAsync(CoachingQaPrompt prompt, CancellationToken cancellationToken)
        {
            LastQaPrompt = prompt;
            return Task.FromResult(new ModelAnswer<CoachingQaAnswer>(QaAnswer, new ModelUsage("fake-model", 500, 100, 0, 0)));
        }

        public Task<IReadOnlyList<string>> ExtractMemoriesAsync(string question, string answer, string language, CancellationToken cancellationToken)
        {
            ExtractCalled = true;
            return Task.FromResult<IReadOnlyList<string>>(["Player wants to work on BTN range"]);
        }

        public Task<ModelAnswer<LeakExplanation>> ExplainAsync(ExplanationPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<TournamentDebrief>> DebriefTournamentAsync(DebriefPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<TournamentDebrief>> DebriefCashSessionAsync(DebriefPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<TournamentDebrief>> DebriefSpinSessionAsync(DebriefPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<WeekReview>> ReviewWeekAsync(WeekReviewPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<BankrollAdvice>> AdviseOnBankrollAsync(BankrollCoachPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<MonthlyReport>> ReviewMonthAsync(MonthlyReportPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<TournamentSelectionAdvice>> AdviseTournamentSelectionAsync(TournamentSelectionPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<StrategyPlanAdvice>> AdviseStrategyPlanAsync(StrategyPlanPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<PlayerProfile>> ProfilePlayerAsync(PlayerProfilePrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<HandCommentaryBatch>> CommentHandsAsync(HandCommentaryPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<OpponentCoachingAdvice>> CoachAgainstOpponentAsync(OpponentCoachingPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<PhaseStrategyAdvice>> AdvisePhaseStrategyAsync(PhaseStrategyPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<HudNote>> GenerateHudNoteAsync(HudNotePrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<HudExploitTips>> GenerateHudExploitTipsAsync(HudExploitTipsPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ModelAnswer<WeeklySummaryInsight>> GenerateWeeklySummaryInsightAsync(WeeklySummaryInsightPrompt prompt, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
