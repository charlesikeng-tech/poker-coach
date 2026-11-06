using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Poker;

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

public static class SpinSessionEndpoints
{
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapSpinSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var sessions = endpoints.MapGroup("/api/spin-sessions").WithTags("SpinSessions");
        sessions.MapGet("/", ListAsync);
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
        int pageSize = 50)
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
        var result = await sessions.ListAsync(userId, from, to, page, pageSize, cancellationToken);
        return TypedResults.Ok(new SpinSessionPageResponse(
            result.Items.Select(ToResponse).ToList(),
            result.Page,
            result.PageSize,
            result.TotalCount));
    }

    private static SpinSessionSummaryResponse ToResponse(SpinSessionSummary s) =>
        new(s.Id, s.StartedAt, s.EndedAt, s.DurationMinutes, s.SpinCount, s.TotalHands,
            s.AvgBuyIn, s.Currency, s.NetMoney, s.Roi, s.Itm, s.TableSize, s.Room);
}
