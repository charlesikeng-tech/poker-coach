using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Coaching;

/// <summary>Limits and prices of the coaching model (ADR-0008). Configuration section "Coaching".</summary>
public sealed class CoachingOptions
{
    public const string SectionName = "Coaching";

    /// <summary>Hard monthly cap on model spend, all users together (USD).</summary>
    public decimal MonthlyBudgetUsd { get; set; } = 20m;

    /// <summary>New explanations a user can generate per UTC day (cached ones are free).</summary>
    public int DailyExplanationsPerUser { get; set; } = 20;

    /// <summary>New tournament debriefs a user can generate per UTC day.</summary>
    public int DailyDebriefsPerUser { get; set; } = 10;

    /// <summary>New weekly reviews a user can generate per UTC day.</summary>
    public int DailyWeekReviewsPerUser { get; set; } = 5;

    /// <summary>Example hands given to the model per explanation.</summary>
    public int ExampleHands { get; set; } = 5;

    // List prices, USD per million tokens, for the configured model (Claude Sonnet 5.5 on 2026-10-09).
    public decimal InputPricePerMillion { get; set; } = 2m;

    public decimal OutputPricePerMillion { get; set; } = 10m;

    public decimal CacheWritePricePerMillion { get; set; } = 2.5m;

    public decimal CacheReadPricePerMillion { get; set; } = 0.10m;

    public decimal CostOf(ModelUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return ((usage.InputTokens * InputPricePerMillion)
                + (usage.OutputTokens * OutputPricePerMillion)
                + (usage.CacheWriteTokens * CacheWritePricePerMillion)
                + (usage.CacheReadTokens * CacheReadPricePerMillion)) / 1_000_000m;
    }
}

/// <summary>What the model is asked. Contains no player name, pseudonym or id (ADR-0008, principle 3).</summary>
/// <param name="Language">BCP-47 code of the answer language (fr, en, es).</param>
/// <param name="Facts">The leak and its figures, written by us.</param>
/// <param name="Hands">Example hands: a short reference ("H1") and their anonymized story.</param>
/// <param name="GameType">Selects the coaching context (MTT or cash game instructions).</param>
public sealed record ExplanationPrompt(string Language, string Facts, IReadOnlyList<(string Ref, string Story)> Hands, GameType GameType = GameType.Tournament, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax);

public sealed record HandNote(string Ref, string Note);

/// <summary>One concrete action step: the situation, what to do, and why it works.</summary>
public sealed record ActionStep(string Spot, string Advice, string Why);

/// <summary>The model's answer, after schema validation.</summary>
public sealed record LeakExplanation(string Summary, string WhyItCosts, IReadOnlyList<ActionStep> Actions, IReadOnlyList<HandNote> Hands, string? NextSessionFocus = null);

public sealed record ModelUsage(string Model, int InputTokens, int OutputTokens, int CacheWriteTokens, int CacheReadTokens);

/// <summary>A validated answer of the model and what it cost.</summary>
public sealed record ModelAnswer<T>(T Value, ModelUsage Usage);

/// <summary>The model's monthly report, after schema validation.</summary>
public sealed record MonthlyReport(string Headline, string Summary, IReadOnlyList<string> Progress, IReadOnlyList<string> WeakPoints, IReadOnlyList<string> NextMonth);

/// <summary>What the model is asked for the monthly report. No player name or id.</summary>
/// <param name="GameType">Selects the coaching context (MTT or cash game instructions).</param>
public sealed record MonthlyReportPrompt(string Language, string Facts, StakesLevel StakesLevel = StakesLevel.Low, GameType GameType = GameType.Tournament, TableFormat Format = TableFormat.SixMax);

/// <summary>What the model is asked for bankroll coaching. No player name or id.</summary>
/// <param name="Language">BCP-47 code of the answer language (fr, en, es).</param>
/// <param name="Facts">Bankroll figures assembled by <c>BankrollCoachService</c>.</param>
/// <param name="GameType">Selects the coaching context (MTT or cash game instructions).</param>
public sealed record BankrollCoachPrompt(string Language, string Facts, StakesLevel StakesLevel = StakesLevel.Low, GameType GameType = GameType.Tournament, TableFormat Format = TableFormat.SixMax);

/// <summary>What the model is asked for tournament selection. No player name or id.</summary>
public sealed record TournamentSelectionPrompt(string Language, string Facts, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax);

/// <summary>The model's tournament selection recommendation, after schema validation.</summary>
public sealed record TournamentSelectionAdvice(string Headline, string Summary, IReadOnlyList<string> Strengths, IReadOnlyList<string> Avoid, IReadOnlyList<string> Recommendations);

/// <summary>What the model is asked for the strategy plan. No player name or id.</summary>
/// <param name="GameType">Selects the coaching context (MTT or cash game instructions).</param>
public sealed record StrategyPlanPrompt(string Language, string Facts, GameType GameType = GameType.Tournament, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax);

/// <summary>One buy-in band or stake level's strategic recommendation.</summary>
/// <param name="Approach">"gto", "exploitative", or "mixed".</param>
public sealed record StrategyPlanBand(string Band, string Approach, string Rationale, IReadOnlyList<string> Adjustments, string? PriorityLeak);

/// <summary>The model's strategy plan, after schema validation.</summary>
public sealed record StrategyPlanAdvice(string Headline, string Overview, IReadOnlyList<StrategyPlanBand> Bands, string Progression, IReadOnlyList<string> KeyFocus);

/// <summary>What the model is asked for the player profile. No player name or id.</summary>
public sealed record PlayerProfilePrompt(string Language, string Facts, GameType GameType = GameType.Tournament, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax);

/// <summary>The model's player profile classification, after schema validation.</summary>
/// <param name="Archetype">One of: nit, tag, lag, calling_station, maniac, shark.</param>
public sealed record PlayerProfile(string Archetype, string Title, string Description, IReadOnlyList<string> Strengths, IReadOnlyList<string> Weaknesses, string Advice);

/// <summary>What the model is asked for hand commentary. No player name or id.</summary>
/// <param name="ContextFacts">Game context: tournament info or cash session, plus strategic references.</param>
/// <param name="Hands">Numbered hand stories (H1, H2…) with their context.</param>
/// <param name="GameType">Selects the coaching context (tournament or cash game instructions).</param>
public sealed record HandCommentaryPrompt(string Language, string ContextFacts, IReadOnlyList<(string Ref, string Story)> Hands, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax, TournamentSubFormat? SubFormat = null, GameType GameType = GameType.Tournament);

/// <summary>The model's commentary on one hand.</summary>
/// <param name="Verdict">"well_played", "mistake", "variance", "standard", or "routine".</param>
/// <param name="Analysis">2–4 sentences: what happened and what to notice.</param>
/// <param name="Suggestion">1 sentence on what to do differently; null when well played or routine.</param>
public sealed record HandCommentaryNote(string Ref, string Verdict, string Analysis, string? Suggestion);

/// <summary>The model's batch answer: one note per hand asked.</summary>
public sealed record HandCommentaryBatch(IReadOnlyList<HandCommentaryNote> Hands);

/// <summary>What the model is asked for opponent coaching. No player name or id — opponent is anonymized.</summary>
public sealed record OpponentCoachingPrompt(string Language, string Facts, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax, GameType GameType = GameType.Tournament);

/// <summary>One concrete adjustment when facing this opponent.</summary>
/// <param name="Spot">The game situation where the adjustment applies.</param>
/// <param name="Action">What to do differently.</param>
/// <param name="Why">Why it exploits this opponent's tendency.</param>
public sealed record OpponentAdjustment(string Spot, string Action, string Why);

/// <summary>The model's opponent coaching report, after schema validation.</summary>
/// <param name="Summary">2–3 sentence scouting report.</param>
/// <param name="Adjustments">3–5 concrete adjustments.</param>
/// <param name="KeyTips">2–3 one-line reminders for the HUD or notes.</param>
public sealed record OpponentCoachingAdvice(string Summary, IReadOnlyList<OpponentAdjustment> Adjustments, IReadOnlyList<string> KeyTips);

/// <summary>What the model is asked for the phase strategy. No player name or id.</summary>
public sealed record PhaseStrategyPrompt(string Language, string Facts, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax);

/// <summary>HUD player-note generation from stats text. Lightweight (Haiku).</summary>
/// <param name="Language">BCP-47 code (fr, en, es). Defaults to "fr" when omitted by the HUD client.</param>
public sealed record HudNotePrompt(string StatsText, string Language = "fr");

/// <summary>A short (2-3 lines) opponent note for the HUD overlay.</summary>
public sealed record HudNote(string Note);

/// <summary>HUD exploit tips generation from stats text. Lightweight (Haiku).</summary>
/// <param name="Language">BCP-47 code (fr, en, es). Defaults to "fr" when omitted by the HUD client.</param>
public sealed record HudExploitTipsPrompt(string StatsText, string Language = "fr");

/// <summary>3-4 actionable exploit tips for the HUD overlay popup.</summary>
public sealed record HudExploitTips(string Tips);

/// <summary>One tournament phase's strategic recommendation based on the player's leaks.</summary>
/// <param name="Phase">"early", "middle", or "late".</param>
/// <param name="StackContext">Typical stack depth and blind structure for this phase.</param>
/// <param name="Headline">One-line summary of the key recommendation.</param>
/// <param name="Instructions">2–3 actionable playing instructions for this phase.</param>
/// <param name="LeaksCited">Leak names motivating the instructions.</param>
/// <param name="RangeAdvice">Optional range guidance relevant to this phase; null when not applicable.</param>
public sealed record PhaseAdvice(string Phase, string StackContext, string Headline, IReadOnlyList<string> Instructions, IReadOnlyList<string> LeaksCited, string? RangeAdvice);

/// <summary>The model's phase strategy: one advice block per tournament phase, plus a cross-phase synthesis.</summary>
public sealed record PhaseStrategyAdvice(string Title, IReadOnlyList<PhaseAdvice> Phases, string Summary);

/// <summary>What the model is asked for a follow-up Q&amp;A on an existing coaching report. No player name or id.</summary>
/// <param name="ReportContext">The original report's text, as written by the model.</param>
/// <param name="ReportKind">What was generated: "tournament-debrief", "week-review", "leak-explanation", etc.</param>
/// <param name="Question">The player's follow-up question.</param>
public sealed record CoachingQaPrompt(string Language, string ReportContext, string ReportKind, string Question, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax);

/// <summary>The model's answer to a follow-up question about a coaching report.</summary>
public sealed record CoachingQaAnswer(string Answer);

/// <summary>A streaming event sent over SSE during an AI coaching call.</summary>
/// <param name="Type">Event kind: "thinking", "thinking_done", "delta", "done", or "error".</param>
/// <param name="Text">Token text for "thinking" and "delta" events; null otherwise.</param>
/// <param name="DurationMs">Thinking wall-clock time for "thinking_done"; null otherwise.</param>
/// <param name="Answer">The complete answer text for the "done" event; null otherwise.</param>
/// <param name="Model">Model used, on "done" events.</param>
/// <param name="Usage">Token usage, on "done" events.</param>
/// <param name="Message">Error description, on "error" events.</param>
public sealed record CoachingStreamEvent(
    string Type,
    string? Text = null,
    int? DurationMs = null,
    string? Answer = null,
    string? Model = null,
    ModelUsage? Usage = null,
    string? Message = null)
{
    public static CoachingStreamEvent Thinking(string text) => new("thinking", Text: text);

    public static CoachingStreamEvent ThinkingDone(int durationMs) => new("thinking_done", DurationMs: durationMs);

    public static CoachingStreamEvent Delta(string text) => new("delta", Text: text);

    public static CoachingStreamEvent Done(string answer, string model, ModelUsage usage) =>
        new("done", Answer: answer, Model: model, Usage: usage);

    public static CoachingStreamEvent Error(string message) => new("error", Message: message);
}

/// <summary>What the model is asked for a short weekly summary insight (email teaser, no credits). No player name or id.</summary>
/// <param name="Facts">Compact stats: hands, BB/100, top leak name + rate vs reference.</param>
public sealed record WeeklySummaryInsightPrompt(string Language, string Facts, StakesLevel StakesLevel = StakesLevel.Low, TableFormat Format = TableFormat.SixMax);

/// <summary>A short AI-generated insight for the weekly summary email (2-3 sentences).</summary>
public sealed record WeeklySummaryInsight(string Insight);

/// <summary>Port to the language model (Infrastructure adapter per provider).</summary>
public interface ICoachingModel
{
    /// <summary>False when not configured (no API key): the feature reports itself unavailable.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// The most a call of this task can be billed, correction attempts included: reserved against the budget
    /// before the call (ADR-0017).
    /// </summary>
    ModelUsage Ceiling(AiTask task);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<LeakExplanation>> ExplainAsync(ExplanationPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<TournamentDebrief>> DebriefTournamentAsync(DebriefPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<TournamentDebrief>> DebriefCashSessionAsync(DebriefPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<TournamentDebrief>> DebriefSpinSessionAsync(DebriefPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<WeekReview>> ReviewWeekAsync(WeekReviewPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<BankrollAdvice>> AdviseOnBankrollAsync(BankrollCoachPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<MonthlyReport>> ReviewMonthAsync(MonthlyReportPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<TournamentSelectionAdvice>> AdviseTournamentSelectionAsync(TournamentSelectionPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<StrategyPlanAdvice>> AdviseStrategyPlanAsync(StrategyPlanPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<PlayerProfile>> ProfilePlayerAsync(PlayerProfilePrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<HandCommentaryBatch>> CommentHandsAsync(HandCommentaryPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<OpponentCoachingAdvice>> CoachAgainstOpponentAsync(OpponentCoachingPrompt prompt, CancellationToken cancellationToken);

    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<PhaseStrategyAdvice>> AdvisePhaseStrategyAsync(PhaseStrategyPrompt prompt, CancellationToken cancellationToken);

    /// <summary>Generates a short opponent note from HUD stats. Uses a fast/cheap model (Haiku).</summary>
    /// <exception cref="CoachingModelException">The provider failed.</exception>
    Task<ModelAnswer<HudNote>> GenerateHudNoteAsync(HudNotePrompt prompt, CancellationToken cancellationToken);

    /// <summary>Generates actionable exploit tips from HUD stats. Uses a fast/cheap model (Haiku).</summary>
    /// <exception cref="CoachingModelException">The provider failed.</exception>
    Task<ModelAnswer<HudExploitTips>> GenerateHudExploitTipsAsync(HudExploitTipsPrompt prompt, CancellationToken cancellationToken);

    /// <summary>Answers a follow-up question about an existing coaching report.</summary>
    /// <exception cref="CoachingModelException">The provider failed or answered outside the schema.</exception>
    Task<ModelAnswer<CoachingQaAnswer>> AnswerQuestionAsync(CoachingQaPrompt prompt, CancellationToken cancellationToken);

    /// <summary>Generates a short insight for the weekly summary email. Uses a fast/cheap model (Haiku). No credits charged.</summary>
    /// <exception cref="CoachingModelException">The provider failed.</exception>
    Task<ModelAnswer<WeeklySummaryInsight>> GenerateWeeklySummaryInsightAsync(WeeklySummaryInsightPrompt prompt, CancellationToken cancellationToken);

    /// <summary>Streams the answer to a follow-up question as SSE events (thinking + text deltas + done).</summary>
    /// <exception cref="CoachingModelException">The provider failed before the first event.</exception>
    IAsyncEnumerable<CoachingStreamEvent> AnswerQuestionStreamAsync(CoachingQaPrompt prompt, CancellationToken cancellationToken);

    /// <summary>
    /// Extracts memorable facts from a Q&amp;A exchange using a fast/cheap model (Haiku). No credits charged.
    /// Returns an empty list when there is nothing worth remembering.
    /// </summary>
    /// <exception cref="CoachingModelException">The provider failed.</exception>
    Task<IReadOnlyList<string>> ExtractMemoriesAsync(string question, string answer, string language, CancellationToken cancellationToken);
}

/// <summary>The provider failed or answered outside the schema.</summary>
public sealed class CoachingModelException : Exception
{
    public CoachingModelException(string message)
        : base(message)
    {
    }

    public CoachingModelException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CoachingModelException()
    {
    }

    /// <param name="usage">What the provider billed before the answer was rejected.</param>
    public CoachingModelException(string message, ModelUsage usage)
        : base(message)
    {
        Usage = usage;
    }

    /// <summary>
    /// Tokens billed by the provider for the failed call; null when unknown (the provider was not reached or did
    /// not answer). An error status is not billed: its usage is zero, not null.
    /// </summary>
    public ModelUsage? Usage { get; init; }
}

/// <summary>A hand that illustrates a leak, with what the story needs beyond the analysis input.</summary>
/// <param name="HeroCards">Text form ("AhKd"); null if unknown.</param>
public sealed record ExampleHand(
    Guid HandId,
    DateTimeOffset StartedAt,
    int Level,
    long? Ante,
    HandForAnalysis Hand,
    IReadOnlyList<Card> Board,
    string? HeroCards);

/// <summary>The spot a leak is about: hands where it happened (too high) or could have and did not (too low).</summary>
/// <param name="Position">Seat named within <paramref name="Format"/> (see OpeningSeat).</param>
public sealed record LeakSituation(LeakStat Stat, PokerPosition? Position, LeakDirection Direction, decimal MinStackBigBlinds, TableFormat Format);

public sealed record StoredExplanation(LeakExplanation Explanation, IReadOnlyList<ExampleHandLabel> Hands, string Model, DateTimeOffset CreatedAt);

/// <summary>How the UI shows an example hand next to the model's note: our facts, not the model's.</summary>
public sealed record ExampleHandLabel(string Ref, Guid HandId, DateTimeOffset StartedAt, int Level, PokerPosition? Position, string? HeroCards, decimal StackInBigBlinds);

// ── Coaching Memory ────────────────────────────────────────────────────

/// <summary>A fact the coach extracted from a previous conversation with this player.</summary>
/// <param name="Fact">The extracted fact (1–2 sentences).</param>
/// <param name="SourceKind">The coaching interaction that produced it (e.g. "coaching-qa").</param>
public sealed record CoachingMemory(Guid Id, string Fact, string SourceKind, DateTimeOffset CreatedAt);

/// <summary>Persists and retrieves coaching memories per user (PostgreSQL FTS).</summary>
public interface ICoachingMemoryStore
{
    /// <summary>Full-text search for memories relevant to <paramref name="query"/>. Most relevant first, then most recent.</summary>
    Task<IReadOnlyList<CoachingMemory>> SearchAsync(Guid userId, string query, int limit, CancellationToken cancellationToken);

    /// <summary>Saves new facts, evicting the oldest when the per-user cap is reached.</summary>
    Task SaveAsync(Guid userId, IReadOnlyList<string> facts, string sourceKind, CancellationToken cancellationToken);

    /// <summary>Total memories stored for this user.</summary>
    Task<int> CountAsync(Guid userId, CancellationToken cancellationToken);
}

public interface ICoachingStore
{
    Task<StoredExplanation?> FindExplanationAsync(Guid userId, string fingerprint, CancellationToken cancellationToken);

    Task SaveExplanationAsync(Guid userId, string fingerprint, string language, StoredExplanation explanation, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExampleHand>> FindExampleHandsAsync(Guid userId, LeakSituation situation, int count, int factsVersion, CancellationToken cancellationToken);
}
