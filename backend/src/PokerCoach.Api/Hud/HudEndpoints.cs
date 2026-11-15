using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Hud;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Api.Hud;

/// <param name="Language">BCP-47 code (fr, en, es). Optional: defaults to "fr" for backward compatibility.</param>
/// <param name="Hands">Observed hand count. When provided, the server rejects requests below the minimum sample size.</param>
public sealed record HudNoteRequest(string StatsText, string? Language = null, int? Hands = null);

public sealed record HudNoteResponse(string Note);

/// <param name="Language">BCP-47 code (fr, en, es). Optional: defaults to "fr" for backward compatibility.</param>
/// <param name="Hands">Observed hand count. When provided, the server rejects requests below the minimum sample size.</param>
public sealed record HudExploitTipsRequest(string StatsText, string? Language = null, int? Hands = null);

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
    int ProbeBetTurn,
    int PredominantMaxSeats = 6,
    string Room = "unknown");

public sealed record HudSyncResponse(int Synced);

public sealed record HudAccountResponse(string Plan, int MonthlyCredits, int CreditsUsed, int PurchasedCreditsBalance);

public sealed record HudOpponentListItemResponse(
    string OpponentName,
    string Room,
    int Hands,
    PlayerType Type,
    decimal VpipRate,
    decimal PfrRate,
    decimal ThreeBetRate,
    DateTimeOffset SyncedAt);

public sealed record HudOpponentListResponse(IReadOnlyList<HudOpponentListItemResponse> Items, int TotalCount);

public sealed record HudOpponentStatsResponse(
    int Hands,
    decimal VpipRate,
    decimal PfrRate,
    decimal? RfiRate,
    decimal? StealRate,
    decimal ThreeBetRate,
    decimal? FoldToThreeBetRate,
    decimal? CbetFlopRate,
    decimal? FoldToCbetFlopRate,
    decimal AggressionFrequency,
    decimal WtsdRate,
    decimal? WsdRate,
    decimal? SqueezeRate,
    decimal? CbetTurnRate,
    decimal? FoldToCbetTurnRate,
    decimal? CheckRaiseFlopRate,
    decimal? DonkBetFlopRate,
    decimal? ProbeBetTurnRate);

public sealed record HudOpponentDetailResponse(
    string OpponentName,
    string Room,
    HudOpponentStatsResponse Stats,
    PlayerType Type,
    ClassificationConfidence Confidence,
    DateTimeOffset SyncedAt);

public static class HudEndpoints
{
    private const int MinHudHands = 20;

    public static IEndpointRouteBuilder MapHudEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/hud").WithTags("HUD")
            .RequiresFeature(Feature.Hud);

        group.MapGet("/account", GetAccountAsync);
        group.MapPost("/ai-note", GenerateAiNoteAsync).RequireRateLimiting(CoachingEndpoints.AiRateLimitPolicy);
        group.MapPost("/exploit-tips", GenerateExploitTipsAsync).RequireRateLimiting(CoachingEndpoints.AiRateLimitPolicy);
        group.MapPost("/sync", SyncStatsAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapGet("/opponents", ListOpponentsAsync);
        group.MapGet("/opponents/{name}", GetOpponentAsync);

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

        if (request.Hands is < MinHudHands)
        {
            return ApiProblems.Validation("hands", $"At least {MinHudHands} hands are required.");
        }

        var outcome = await guard.RunAsync<HudNote>(
            userId,
            AiTask.HudNote,
            async (model, ct) => await model.GenerateHudNoteAsync(new HudNotePrompt(request.StatsText, request.Language ?? "fr"), ct),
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

        if (request.Hands is < MinHudHands)
        {
            return ApiProblems.Validation("hands", $"At least {MinHudHands} hands are required.");
        }

        var outcome = await guard.RunAsync<HudExploitTips>(
            userId,
            AiTask.HudExploitTips,
            async (model, ct) => await model.GenerateHudExploitTipsAsync(new HudExploitTipsPrompt(request.StatsText, request.Language ?? "fr"), ct),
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
                p.Room,
                p.Hands, p.Vpip, p.Pfr,
                p.RfiOpportunity, p.Rfi, p.StealOpportunity, p.Steal,
                p.ThreeBetOpportunity, p.ThreeBet, p.FoldToThreeBetOpportunity, p.FoldToThreeBet,
                p.SawFlop, p.CbetFlopOpportunity, p.CbetFlop, p.FoldToCbetFlopOpportunity, p.FoldToCbetFlop,
                p.WentToShowdown, p.WonAtShowdown, p.PostflopAggressive, p.PostflopDecisions,
                p.SqueezeOpportunity, p.Squeeze,
                p.CbetTurnOpportunity, p.CbetTurn, p.FoldToCbetTurnOpportunity, p.FoldToCbetTurn,
                p.CheckRaiseFlopOpportunity, p.CheckRaiseFlop,
                p.DonkBetFlopOpportunity, p.DonkBetFlop,
                p.ProbeBetTurnOpportunity, p.ProbeBetTurn,
                p.PredominantMaxSeats))
            .ToList();

        await store.SyncAsync(userId, snapshots, cancellationToken);
        return TypedResults.Ok(new HudSyncResponse(snapshots.Count));
    }

    private static async Task<Results<Ok<HudOpponentListResponse>, ProblemHttpResult, UnauthorizedHttpResult>> ListOpponentsAsync(
        HttpContext context,
        IHudOpponentReader reader,
        CancellationToken cancellationToken,
        string? search = null,
        int page = 1,
        int pageSize = 50)
    {
        if (!context.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        if (page < 1)
            return ApiProblems.Validation("page", "Must be at least 1.");
        if (pageSize is < 1 or > 200)
            return ApiProblems.Validation("pageSize", "Must be between 1 and 200.");

        var result = await reader.ListAsync(userId, search, page, pageSize, cancellationToken);
        return TypedResults.Ok(new HudOpponentListResponse(
            result.Items.Select(i => new HudOpponentListItemResponse(
                i.OpponentName, i.Room, i.Hands, i.Type, i.VpipRate, i.PfrRate, i.ThreeBetRate, i.SyncedAt)).ToList(),
            result.TotalCount));
    }

    private static async Task<Results<Ok<HudOpponentDetailResponse>, NotFound, UnauthorizedHttpResult>> GetOpponentAsync(
        string name,
        HttpContext context,
        IHudOpponentReader reader,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        var detail = await reader.GetByNameAsync(userId, name, cancellationToken);
        if (detail is null)
            return TypedResults.NotFound();

        var s = detail.Stats;
        return TypedResults.Ok(new HudOpponentDetailResponse(
            detail.OpponentName,
            detail.Room,
            new HudOpponentStatsResponse(
                s.Hands, s.VpipRate, s.PfrRate, s.RfiRate, s.StealRate,
                s.ThreeBetRate, s.FoldToThreeBetRate,
                s.CbetFlopRate, s.FoldToCbetFlopRate,
                s.AggressionFrequency, s.WtsdRate, s.WsdRate,
                s.SqueezeRate, s.CbetTurnRate, s.FoldToCbetTurnRate,
                s.CheckRaiseFlopRate, s.DonkBetFlopRate, s.ProbeBetTurnRate),
            detail.Type,
            s.Confidence,
            detail.SyncedAt));
    }
}
