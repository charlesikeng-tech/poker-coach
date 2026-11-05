using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PokerCoach.Application.Coaching;
using PokerCoach.Infrastructure.Coaching;

namespace PokerCoach.IntegrationTests.Evaluation;

/// <summary>
/// Shared fixture for AI evaluation tests (ADR-0008, ADR-0012).
/// Creates a real <see cref="AnthropicCoachingModel"/> backed by the Anthropic API.
/// The API key is read from the NUTSIQ_ANTHROPIC_KEY environment variable; tests are skipped when absent.
/// </summary>
public sealed class EvalFixture : IDisposable
{
    private readonly HttpClient http = new();

    public ICoachingModel Model { get; }

    /// <summary>True when a valid API key is available.</summary>
    public bool IsConfigured { get; }

    public EvalFixture()
    {
        var apiKey = Environment.GetEnvironmentVariable("NUTSIQ_ANTHROPIC_KEY");
        IsConfigured = !string.IsNullOrWhiteSpace(apiKey);
        Model = new AnthropicCoachingModel(
            http,
            Options.Create(new AnthropicOptions { ApiKey = apiKey ?? "missing" }),
            NullLogger<AnthropicCoachingModel>.Instance);
    }

    public void Dispose() => http.Dispose();
}

/// <summary>
/// Assertion helpers that validate the quality properties ADR-0008 and ADR-0012 require:
/// structural completeness, correct encoding, poker vocabulary in English, language compliance,
/// and expected key-point coverage.
/// </summary>
internal static class EvalAssert
{
    /// <summary>All string fields that should never be empty.</summary>
    public static void NotEmpty(string value, string field)
    {
        Assert.False(string.IsNullOrWhiteSpace(value), $"{field} should not be empty.");
    }

    /// <summary>Text is valid UTF-8, not mojibake.</summary>
    public static void NoGarbledText(string text, string field)
    {
        Assert.False(ModelText.IsGarbled(text), $"{field} contains garbled characters: «{Truncate(text)}».");
    }

    /// <summary>Poker terms must stay in English (the system prompt forbids translating them).</summary>
    public static void NoTranslatedPokerTerms(string text, string field)
    {
        Assert.False(
            AnthropicCoachingModel.ContainsTranslatedPokerTerm(text),
            $"{field} contains a translated poker term: «{Truncate(text)}».");
    }

    /// <summary>The text contains all expected keywords (case-insensitive).</summary>
    public static void ContainsAll(string text, IReadOnlyList<string> keywords, string field)
    {
        foreach (var kw in keywords)
        {
            Assert.Contains(kw, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>The text contains at least one of the given keywords (case-insensitive).</summary>
    public static void ContainsAny(string text, IReadOnlyList<string> keywords, string field)
    {
        var found = keywords.Any(kw => text.Contains(kw, StringComparison.OrdinalIgnoreCase));
        Assert.True(found, $"{field} should contain at least one of [{string.Join(", ", keywords)}] but was: «{Truncate(text)}».");
    }

    /// <summary>Validates structural quality of a <see cref="LeakExplanation"/>.</summary>
    public static void ValidLeakExplanation(LeakExplanation e)
    {
        NotEmpty(e.Summary, nameof(e.Summary));
        NotEmpty(e.WhyItCosts, nameof(e.WhyItCosts));
        Assert.True(e.Actions.Count >= 1, $"Expected ≥1 action step, got {e.Actions.Count}.");
        foreach (var a in e.Actions)
        {
            NotEmpty(a.Spot, nameof(a.Spot));
            NotEmpty(a.Advice, nameof(a.Advice));
            NotEmpty(a.Why, nameof(a.Why));
        }

        var fullText = FullText(e);
        NoGarbledText(fullText, "LeakExplanation");
        NoTranslatedPokerTerms(fullText, "LeakExplanation");
    }

    /// <summary>Validates structural quality of a <see cref="TournamentDebrief"/>.</summary>
    public static void ValidDebrief(TournamentDebrief d)
    {
        NotEmpty(d.Headline, nameof(d.Headline));
        NotEmpty(d.Story, nameof(d.Story));
        Assert.True(d.Strengths.Count >= 1, $"Expected ≥1 strength, got {d.Strengths.Count}.");
        Assert.True(d.WorkOn.Count >= 1, $"Expected ≥1 work-on item, got {d.WorkOn.Count}.");

        var fullText = FullText(d);
        NoGarbledText(fullText, "TournamentDebrief");
        NoTranslatedPokerTerms(fullText, "TournamentDebrief");
    }

    /// <summary>Validates structural quality of a <see cref="WeekReview"/>.</summary>
    public static void ValidWeekReview(WeekReview r)
    {
        NotEmpty(r.Headline, nameof(r.Headline));
        NotEmpty(r.Summary, nameof(r.Summary));
        Assert.True(r.Priorities.Count >= 1, $"Expected ≥1 priority note, got {r.Priorities.Count}.");
        Assert.True(r.NextSteps.Count >= 1, $"Expected ≥1 next step, got {r.NextSteps.Count}.");
        foreach (var p in r.Priorities)
        {
            NotEmpty(p.Ref, nameof(p.Ref));
            NotEmpty(p.Note, nameof(p.Note));
        }

        var fullText = FullText(r);
        NoGarbledText(fullText, "WeekReview");
        NoTranslatedPokerTerms(fullText, "WeekReview");
    }

    /// <summary>Concatenates all text fields for global checks.</summary>
    private static string FullText(LeakExplanation e) =>
        string.Join('\n', new[] { e.Summary, e.WhyItCosts, e.NextSessionFocus ?? "" }
            .Concat(e.Actions.SelectMany(a => new[] { a.Spot, a.Advice, a.Why }))
            .Concat(e.Hands.Select(h => h.Note)));

    private static string FullText(TournamentDebrief d) =>
        string.Join('\n', new[] { d.Headline, d.Story }
            .Concat(d.Moments.Select(m => m.Note))
            .Concat(d.Strengths)
            .Concat(d.WorkOn));

    private static string FullText(WeekReview r) =>
        string.Join('\n', new[] { r.Headline, r.Summary }
            .Concat(r.Priorities.Select(p => p.Note))
            .Concat(r.NextSteps));

    private static string Truncate(string text, int max = 120) =>
        text.Length <= max ? text : text[..max] + "…";
}
