using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Api.Statistics;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Identity;
using PokerCoach.Application.Statistics;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;

namespace PokerCoach.Api.Tournaments;

public sealed record SpinSessionSummaryResponse(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    int DurationMinutes,
    int SpinCount,
    int TotalHands,
    decimal? AvgBuyIn,
    string? Currency,
    decimal NetMoney,
    decimal? Roi,
    decimal? Itm,
    int? TableSize,
    PokerRoom Room);

public sealed record SpinSessionPageResponse(
    IReadOnlyList<SpinSessionSummaryResponse> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>Aggregate Spin performance KPIs.</summary>
public sealed record SpinPerformanceResponse(
    int TotalSpins,
    int TotalSessions,
    int TotalHands,
    decimal TotalBuyIns,
    decimal TotalWinnings,
    decimal Profit,
    decimal? Roi,
    decimal? RoiLow,
    decimal? RoiHigh,
    decimal? Itm,
    decimal? AvgBuyIn,
    string? Currency,
    IReadOnlyList<MultiplierTierResponse> MultiplierTiers);

/// <summary>ROI and volume for one multiplier tier.</summary>
public sealed record MultiplierTierResponse(int Multiplier, int Count, decimal TotalCost, decimal TotalWinnings, decimal Profit, decimal? Roi);

public sealed record GenerateSpinDebriefRequest(string? Language);

/// <summary>A key moment in a Spin session debrief.</summary>
public sealed record SpinDebriefMomentResponse(
    string Ref,
    Guid HandId,
    Guid TournamentId,
    PokerPosition? Position,
    string? HeroCards,
    decimal StackInBigBlinds,
    decimal NetBigBlinds,
    MomentVerdict? Verdict,
    string? Note);

/// <summary>AI-written Spin session debrief.</summary>
public sealed record SpinDebriefResponse(
    string Headline,
    string Story,
    IReadOnlyList<SpinDebriefMomentResponse> Moments,
    IReadOnlyList<string> Strengths,
    IReadOnlyList<string> WorkOn,
    bool Stale,
    string Model,
    DateTimeOffset CreatedAt);

public static class SpinSessionEndpoints
{
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapSpinSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var sessions = endpoints.MapGroup("/api/spin-sessions").WithTags("SpinSessions");
        sessions.MapGet("/", ListAsync);
        sessions.MapGet("/stats", GetStatsAsync);
        sessions.MapGet("/{id:guid}/tilt", GetTiltAsync);
        sessions.MapGet("/{id:guid}/debrief", GetDebriefAsync).WithTags("Coaching");
        sessions.MapPost("/{id:guid}/debrief", GenerateDebriefAsync).WithTags("Coaching")
            .AddEndpointFilter<AntiforgeryValidationFilter>().RequireRateLimiting(CoachingEndpoints.AiRateLimitPolicy);
        return endpoints;
    }

    private static async Task<Results<Ok<SpinSessionPageResponse>, ProblemHttpResult, UnauthorizedHttpResult>> ListAsync(
        HttpContext context,
        PlanAccess plans,
        SpinSessionService sessions,
        CancellationToken cancellationToken,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        int page = 1,
        int pageSize = 50,
        decimal? maxBuyIn = null,
        decimal? minBuyIn = null,
        int? tableSize = null)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (page < 1)
        {
            return ApiProblems.Validation("page", "Must be 1 or more.");
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            return ApiProblems.Validation("pageSize", $"Must be between 1 and {MaxPageSize}.");
        }

        from = await plans.ClampFromAsync(userId, from, cancellationToken);
        var result = await sessions.ListAsync(userId, from, to, page, pageSize, cancellationToken, maxBuyIn, minBuyIn, tableSize);
        return TypedResults.Ok(new SpinSessionPageResponse(
            result.Items.Select(ToResponse).ToList(),
            result.Page,
            result.PageSize,
            result.TotalCount));
    }

    private static async Task<Results<Ok<TiltAnalysisResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetTiltAsync(
        Guid id,
        HttpContext context,
        TiltAnalysisService tiltService,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var analysis = await tiltService.AnalyzeSpinSessionAsync(userId, id, cancellationToken);
        if (analysis is null)
        {
            return ApiProblems.WithCode(StatusCodes.Status404NotFound, "TILT_NOT_AVAILABLE",
                "Spin session not found or too few hands for tilt analysis.");
        }

        return TypedResults.Ok(CashSessionEndpoints.ToTiltResponse(analysis));
    }

    private static async Task<Results<Ok<SpinPerformanceResponse>, UnauthorizedHttpResult>> GetStatsAsync(
        HttpContext context,
        PlanAccess plans,
        SpinPerformanceService performance,
        CancellationToken cancellationToken,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        decimal? maxBuyIn = null,
        decimal? minBuyIn = null,
        int? tableSize = null)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        from = await plans.ClampFromAsync(userId, from, cancellationToken);
        var stats = await performance.GetAsync(userId, from, to, cancellationToken, maxBuyIn, minBuyIn, tableSize);

        return TypedResults.Ok(new SpinPerformanceResponse(
            stats.TotalSpins,
            stats.TotalSessions,
            stats.TotalHands,
            stats.TotalBuyIns,
            stats.TotalWinnings,
            stats.Profit,
            stats.Roi,
            stats.RoiLow,
            stats.RoiHigh,
            stats.Itm,
            stats.AvgBuyIn,
            stats.Currency,
            stats.MultiplierTiers.Select(t =>
                new MultiplierTierResponse(t.Multiplier, t.Count, t.TotalCost, t.TotalWinnings, t.Profit, t.Roi)).ToList()));
    }

    private static async Task<Results<Ok<SpinDebriefResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetDebriefAsync(
        Guid id,
        string? language,
        HttpContext context,
        SpinSessionDebriefService debriefs,
        UserProfileService profiles,
        CancellationToken cancellationToken)
    {
        var (user, validationError) = await CoachingEndpoints.ResolveUserAsync(language, context, profiles, cancellationToken);
        if (validationError is not null) return validationError;
        if (user is not { } u) return TypedResults.Unauthorized();

        var view = await debriefs.GetAsync(u.UserId, id, u.Language, cancellationToken);
        return view is null
            ? ApiProblems.WithCode(StatusCodes.Status404NotFound, "SPIN_DEBRIEF_NOT_FOUND", "No debrief written for this Spin session yet.")
            : TypedResults.Ok(ToDebriefResponse(view));
    }

    private static async Task<Results<Ok<SpinDebriefResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GenerateDebriefAsync(
        Guid id,
        GenerateSpinDebriefRequest? request,
        HttpContext context,
        SpinSessionDebriefService debriefs,
        UserProfileService profiles,
        CancellationToken cancellationToken)
    {
        var (user, validationError) = await CoachingEndpoints.ResolveUserAsync(request?.Language, context, profiles, cancellationToken);
        if (validationError is not null) return validationError;
        if (user is not { } u) return TypedResults.Unauthorized();

        var outcome = await debriefs.GenerateAsync(u.UserId, id, u.Language, cancellationToken);
        return outcome.View is { } view
            ? TypedResults.Ok(ToDebriefResponse(view))
            : CoachingEndpoints.Problem(outcome.Failure!.Value, "SPIN_SESSION_NOT_FOUND");
    }

    private static SpinDebriefResponse ToDebriefResponse(ReportView<SpinDebriefReport> view)
    {
        var notes = view.Report.Debrief.Moments.ToDictionary(n => n.Ref, StringComparer.Ordinal);
        var debrief = view.Report.Debrief;
        return new SpinDebriefResponse(
            debrief.Headline,
            debrief.Story,
            view.Report.Moments
                .Select(m =>
                {
                    var note = notes.GetValueOrDefault(m.Ref);
                    return new SpinDebriefMomentResponse(m.Ref, m.HandId, m.TournamentId, m.Position, m.HeroCards, m.StackInBigBlinds, m.NetBigBlinds, note?.Verdict, note?.Note);
                })
                .ToList(),
            debrief.Strengths,
            debrief.WorkOn,
            view.Stale,
            view.Model,
            view.CreatedAt);
    }

    private static SpinSessionSummaryResponse ToResponse(SpinSessionSummary s) =>
        new(s.Id, s.StartedAt, s.EndedAt, s.DurationMinutes, s.SpinCount, s.TotalHands,
            s.AvgBuyIn, s.Currency, s.NetMoney, s.Roi, s.Itm, s.TableSize, s.Room);
}
