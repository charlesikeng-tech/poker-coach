using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Api.Hud;

public sealed record HudNoteRequest(string StatsText);

public sealed record HudNoteResponse(string Note);

public sealed record HudExploitTipsRequest(string StatsText);

public sealed record HudExploitTipsResponse(string Tips);

public sealed record HudAccountResponse(string Plan, int MonthlyCredits, int CreditsUsed, int PurchasedCreditsBalance);

public static class HudEndpoints
{
    public static IEndpointRouteBuilder MapHudEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/hud").WithTags("HUD")
            .RequiresFeature(Feature.Hud);

        group.MapGet("/account", GetAccountAsync);
        group.MapPost("/ai-note", GenerateAiNoteAsync);
        group.MapPost("/exploit-tips", GenerateExploitTipsAsync);

        return endpoints;
    }

    private static async Task<Results<Ok<HudAccountResponse>, UnauthorizedHttpResult>> GetAccountAsync(
        HttpContext context,
        SubscriptionService subscriptions,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var s = await subscriptions.GetAsync(userId, cancellationToken);
        return TypedResults.Ok(new HudAccountResponse(
            s.Plan.ToString(),
            s.MonthlyCredits,
            s.CreditsUsedThisMonth,
            s.PurchasedCreditsBalance));
    }

    private static async Task<Results<Ok<HudNoteResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GenerateAiNoteAsync(
        HudNoteRequest request,
        HttpContext context,
        AiUsageGuard guard,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.StatsText))
        {
            return ApiProblems.Validation("statsText", "Stats text is required.");
        }

        var outcome = await guard.RunAsync<HudNote>(
            userId,
            AiTask.HudNote,
            async (model, ct) => await model.GenerateHudNoteAsync(new HudNotePrompt(request.StatsText), ct),
            cancellationToken);

        if (outcome.Answer is { } answer)
        {
            return TypedResults.Ok(new HudNoteResponse(answer.Value.Note));
        }

        return CoachingEndpoints.Problem(outcome.Failure!.Value, "HUD_NOTE_FAILED");
    }

    private static async Task<Results<Ok<HudExploitTipsResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GenerateExploitTipsAsync(
        HudExploitTipsRequest request,
        HttpContext context,
        AiUsageGuard guard,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.StatsText))
        {
            return ApiProblems.Validation("statsText", "Stats text is required.");
        }

        var outcome = await guard.RunAsync<HudExploitTips>(
            userId,
            AiTask.HudExploitTips,
            async (model, ct) => await model.GenerateHudExploitTipsAsync(new HudExploitTipsPrompt(request.StatsText), ct),
            cancellationToken);

        if (outcome.Answer is { } answer)
        {
            return TypedResults.Ok(new HudExploitTipsResponse(answer.Value.Tips));
        }

        return CoachingEndpoints.Problem(outcome.Failure!.Value, "HUD_EXPLOIT_TIPS_FAILED");
    }
}
