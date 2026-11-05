using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Hud;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Api.Hud;

public sealed record HudNoteRequest(string StatsText);

public sealed record HudNoteResponse(string Note);

public sealed record HudExploitTipsRequest(string StatsText);

public sealed record HudExploitTipsResponse(string Tips);

public sealed record HudSyncRequest(IReadOnlyList<HudSyncPlayer> Players);

public sealed record HudSyncPlayer(
    string Name,
    int Hands,
    int Vpip,
    int Pfr,
    int RfiOpportunity,
    int Rfi,
    int StealOpportunity,
    int Steal,
    int ThreeBetOpportunity,
    int ThreeBet,
    int FoldToThreeBetOpportunity,
    int FoldToThreeBet,
    int SawFlop,
    int CbetFlopOpportunity,
    int CbetFlop,
    int FoldToCbetFlopOpportunity,
    int FoldToCbetFlop,
    int WentToShowdown,
    int WonAtShowdown,
    int PostflopAggressive,
    int PostflopDecisions,
    int SqueezeOpportunity,
    int Squeeze,
    int CbetTurnOpportunity,
    int CbetTurn,
    int FoldToCbetTurnOpportunity,
    int FoldToCbetTurn,
    int CheckRaiseFlopOpportunity,
    int CheckRaiseFlop,
    int DonkBetFlopOpportunity,
    int DonkBetFlop,
    int ProbeBetTurnOpportunity,
    int ProbeBetTurn);

public sealed record HudSyncResponse(int Synced);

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
        group.MapPost("/sync", SyncStatsAsync);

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

    private static async Task<Results<Ok<HudSyncResponse>, ProblemHttpResult, UnauthorizedHttpResult>> SyncStatsAsync(
        HudSyncRequest request,
        HttpContext context,
        IHudSyncStore store,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (request.Players is null || request.Players.Count == 0)
        {
            return TypedResults.Ok(new HudSyncResponse(0));
        }

        if (request.Players.Count > 500)
        {
            return ApiProblems.Validation("players", "Too many players (max 500 per sync).");
        }

        var snapshots = request.Players
            .Where(p => !string.IsNullOrWhiteSpace(p.Name) && p.Hands > 0)
            .Select(p => new HudPlayerSnapshot(
                p.Name,
                p.Hands, p.Vpip, p.Pfr,
                p.RfiOpportunity, p.Rfi, p.StealOpportunity, p.Steal,
                p.ThreeBetOpportunity, p.ThreeBet, p.FoldToThreeBetOpportunity, p.FoldToThreeBet,
                p.SawFlop, p.CbetFlopOpportunity, p.CbetFlop, p.FoldToCbetFlopOpportunity, p.FoldToCbetFlop,
                p.WentToShowdown, p.WonAtShowdown, p.PostflopAggressive, p.PostflopDecisions,
                p.SqueezeOpportunity, p.Squeeze,
                p.CbetTurnOpportunity, p.CbetTurn, p.FoldToCbetTurnOpportunity, p.FoldToCbetTurn,
                p.CheckRaiseFlopOpportunity, p.CheckRaiseFlop,
                p.DonkBetFlopOpportunity, p.DonkBetFlop,
                p.ProbeBetTurnOpportunity, p.ProbeBetTurn))
            .ToList();

        await store.SyncAsync(userId, snapshots, cancellationToken);
        return TypedResults.Ok(new HudSyncResponse(snapshots.Count));
    }
}
