using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Api.Statistics;
using PokerCoach.Application.Coaching;
using PokerCoach.Domain.Poker;
using PokerCoach.Application.Identity;
using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Api.Leaks;

/// <param name="Min">Lower bound of the reference range (ratio).</param>
public sealed record ReferenceRangeResponse(decimal Min, decimal Max);

/// <param name="Rate">The hero's rate (ratio); IntervalLow/High bound it at 95 %.</param>
/// <param name="TrendPp">Rate change in percentage points (recent 30 days vs prior); null when insufficient data.</param>
/// <param name="Improving">True = moving toward the reference range; false = moving away; null = stable or no data.</param>
public sealed record LeakResponse(
    LeakStat Stat,
    PokerPosition? Position,
    LeakDirection Direction,
    LeakConfidence Confidence,
    decimal Rate,
    int Made,
    int Opportunities,
    decimal IntervalLow,
    decimal IntervalHigh,
    ReferenceRangeResponse Range,
    decimal? TrendPp = null,
    bool? Improving = null);

public sealed record UnderSampledResponse(LeakStat Stat, PokerPosition? Position, int Opportunities, int Needed);

/// <param name="Hands">Hands looked at: only those with 15+ big blinds (push/fold play is judged differently).</param>
/// <param name="PendingHands">Hands still being analyzed.</param>
/// <param name="ReferenceVersion">Version of the reference ranges used.</param>
/// <param name="Format">Table format analysed; positions are named within it.</param>
/// <param name="HandsByFormat">Hands (15+ BB) per format.</param>
/// <param name="LockedLeaks">Postflop leaks found but not shown: the plan does not include them (ADR-0016).</param>
/// <param name="IcmContext">ICM pressure context for the analysed format; null when not applicable.</param>
public sealed record LeakAnalysisResponse(
    IReadOnlyList<LeakResponse> Leaks,
    IReadOnlyList<UnderSampledResponse> UnderSampled,
    int Hands,
    int Tournaments,
    int CompleteTournaments,
    int PendingHands,
    int ReferenceVersion,
    TableFormat Format,
    FormatCountsResponse HandsByFormat,
    int LockedLeaks,
    IcmContextResponse? IcmContext = null);

/// <summary>ICM pressure context for short-handed tournament formats.</summary>
public sealed record IcmContextResponse(
    IcmPressure Pressure,
    decimal TypicalBubbleFactor,
    decimal ChipEvMultiplier,
    string Description);

/// <param name="Format">The table format the leak was shown for, as returned by GET /api/leaks.</param>
/// <param name="From">The period the leak was shown for, as in GET /api/leaks.</param>
/// <param name="Language">fr, en or es; defaults to the account's language.</param>
/// <param name="GameType">tournament or cashGame; defaults to tournament.</param>
public sealed record ExplainLeakRequest(
    LeakStat? Stat,
    PokerPosition? Position,
    LeakDirection? Direction,
    TableFormat? Format,
    DateTimeOffset? From,
    string? Language,
    GameType? GameType = null);

/// <summary>An example hand as Poker Coach knows it (facts), next to the coach's note about it.</summary>
public sealed record ExampleHandResponse(string Ref, Guid HandId, DateTimeOffset StartedAt, int Level, PokerPosition? Position, string? HeroCards, decimal StackInBigBlinds, string Note);

public sealed record ActionStepResponse(string Spot, string Advice, string Why);

/// <summary>AI-written text: label it as such in the UI. Figures shown next to it come from the analysis.</summary>
public sealed record LeakExplanationResponse(
    string Summary,
    string WhyItCosts,
    IReadOnlyList<ActionStepResponse> Actions,
    IReadOnlyList<ExampleHandResponse> Hands,
    string? NextSessionFocus,
    string Model,
    DateTimeOffset CreatedAt);

public static class LeakEndpoints
{
    public static IEndpointRouteBuilder MapLeakEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/leaks", GetAsync).WithTags("Leaks");
        endpoints.MapPost("/api/leaks/explanations", ExplainAsync).WithTags("Leaks").AddEndpointFilter<AntiforgeryValidationFilter>()
            .RequireRateLimiting(CoachingEndpoints.AiRateLimitPolicy);
        return endpoints;
    }

    private static async Task<Results<Ok<LeakAnalysisResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetAsync(
        HttpContext context,
        PlanAccess plans,
        ILeakService leaks,
        IUserAccountStore users,
        CancellationToken cancellationToken,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        string? format = null,
        string? gameType = null,
        string? subFormat = null)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (from is not null && to is not null && from >= to)
        {
            return ApiProblems.Validation("to", "Must be after 'from'.");
        }

        if (!TableFormatQuery.TryParse(format, out var tableFormat))
        {
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);
        }

        if (!GameTypeQuery.TryParse(gameType, out var parsedGameType))
        {
            return ApiProblems.Validation("gameType", "Must be tournament or cashGame.");
        }

        if (!TournamentSubFormatQuery.TryParse(subFormat, out var parsedSubFormat))
        {
            return ApiProblems.Validation("subFormat", TournamentSubFormatQuery.ValidationMessage);
        }

        // Free plan: history window (ADR-0014). Data is kept, only not shown.
        from = await plans.ClampFromAsync(userId, from, cancellationToken);
        var stakesLevel = (await users.FindByIdAsync(userId, cancellationToken))?.StakesLevel ?? StakesLevel.Low;
        var analysis = await leaks.GetAsync(userId, tableFormat, from, to, stakesLevel, cancellationToken, parsedGameType, parsedSubFormat);

        // Postflop leaks are Elite (ADR-0016): counted, not shown, so the page can say what Elite would add.
        var advanced = (await plans.GetPlanAsync(userId, cancellationToken)).Allows(Feature.AdvancedLeaks);
        var indexed = analysis.Report.Leaks.Select((l, i) => (l, trend: analysis.Trends is { } t && i < t.Count ? t[i] : null)).ToList();
        var shown = indexed.Where(x => advanced || !x.l.Stat.IsPostflop()).ToList();
        return TypedResults.Ok(new LeakAnalysisResponse(
            shown.Select(x => new LeakResponse(
                x.l.Stat,
                x.l.Position,
                x.l.Direction,
                x.l.Confidence,
                x.l.Rate,
                x.l.Made,
                x.l.Opportunities,
                x.l.IntervalLow,
                x.l.IntervalHigh,
                new ReferenceRangeResponse(x.l.Range.Min, x.l.Range.Max),
                x.trend?.TrendPp,
                x.trend?.Improving)).ToList(),
            analysis.Report.UnderSampled.Where(u => advanced || !u.Stat.IsPostflop()).Select(u => new UnderSampledResponse(u.Stat, u.Position, u.Opportunities, u.Needed)).ToList(),
            analysis.Hands,
            analysis.Sample.Tournaments,
            analysis.Sample.CompleteTournaments,
            analysis.PendingHands,
            analysis.ReferenceVersion,
            analysis.Format,
            new FormatCountsResponse(analysis.HandsByFormat.HeadsUp, analysis.HandsByFormat.SuperShortHanded, analysis.HandsByFormat.SixMax, analysis.HandsByFormat.FullRing),
            analysis.Report.Leaks.Count - shown.Count,
            analysis.IcmContext is { } icm ? new IcmContextResponse(icm.Pressure, icm.TypicalBubbleFactor, icm.ChipEvMultiplier, icm.Description) : null));
    }

    /// <summary>
    /// Explains one current leak with the player's own hands (ADR-0008). Returns the stored explanation
    /// when the leak has not moved since; otherwise asks the model, within the daily and monthly limits.
    /// </summary>
    private static async Task<Results<Ok<LeakExplanationResponse>, ProblemHttpResult, UnauthorizedHttpResult>> ExplainAsync(
        ExplainLeakRequest request,
        HttpContext context,
        LeakCoachService coach,
        UserProfileService profiles,
        PlanAccess plans,
        IUserAccountStore users,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (request.Stat is not { } stat)
        {
            return ApiProblems.Validation("stat", "Required.");
        }

        if (stat.IsPostflop() && !(await plans.GetPlanAsync(userId, cancellationToken)).Allows(Feature.AdvancedLeaks))
        {
            return PlanGates.Required(Feature.AdvancedLeaks);
        }

        if (request.Direction is not { } direction)
        {
            return ApiProblems.Validation("direction", "Required.");
        }

        if (request.Language is not null && !UserLanguages.IsSupported(request.Language))
        {
            return ApiProblems.Validation("language", $"Must be one of: {string.Join(", ", UserLanguages.All)}.");
        }

        var answerLanguage = request.Language
            ?? (await profiles.GetAsync(userId, cancellationToken))?.PreferredLanguage
            ?? UserLanguages.Default;
        // The leak is the one the page shows: same history window (ADR-0014).
        var from = await plans.ClampFromAsync(userId, request.From, cancellationToken);
        var stakesLevel = (await users.FindByIdAsync(userId, cancellationToken))?.StakesLevel ?? StakesLevel.Low;
        var outcome = await coach.ExplainAsync(userId, stat, request.Position, direction, request.Format, from, answerLanguage, stakesLevel, cancellationToken, request.GameType);
        if (outcome.Explanation is { } explanation)
        {
            var notes = explanation.Explanation.Hands.ToDictionary(h => h.Ref, h => h.Note, StringComparer.Ordinal);
            return TypedResults.Ok(new LeakExplanationResponse(
                explanation.Explanation.Summary,
                explanation.Explanation.WhyItCosts,
                explanation.Explanation.Actions.Select(a => new ActionStepResponse(a.Spot, a.Advice, a.Why)).ToList(),
                explanation.Hands
                    .Where(h => notes.ContainsKey(h.Ref))
                    .Select(h => new ExampleHandResponse(h.Ref, h.HandId, h.StartedAt, h.Level, h.Position, h.HeroCards, h.StackInBigBlinds, notes[h.Ref]))
                    .ToList(),
                explanation.Explanation.NextSessionFocus,
                explanation.Model,
                explanation.CreatedAt));
        }

        return Coaching.CoachingEndpoints.Problem(outcome.Failure!.Value, "LEAK_NOT_FOUND");
    }
}
