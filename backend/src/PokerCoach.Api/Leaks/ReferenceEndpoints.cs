using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Api.Leaks;

/// <summary>A reference range with its default and whether the user overrode it.</summary>
public sealed record ReferenceRangeDetail(
    LeakStat Stat,
    PokerPosition? Position,
    decimal Min,
    decimal Max,
    decimal DefaultMin,
    decimal DefaultMax,
    bool IsCustom);

public sealed record SaveReferenceRequest(LeakStat Stat, PokerPosition? Position, GameType GameType, decimal Min, decimal Max);

public sealed record DeleteReferenceRequest(LeakStat Stat, PokerPosition? Position, GameType GameType);

public static class ReferenceEndpoints
{
    public static void MapReferenceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/references").WithTags("References");
        group.MapGet("/", GetAsync);
        group.MapPut("/", SaveAsync).RequiresFeature(Feature.CustomReferences);
        group.MapDelete("/", DeleteAsync).RequiresFeature(Feature.CustomReferences);
        group.MapPost("/reset", ResetAsync).RequiresFeature(Feature.CustomReferences);
    }

    /// <summary>
    /// Returns the merged reference ranges for the user's stakes and game type.
    /// Each range shows defaults and whether it was overridden. Available to all plans (read-only view).
    /// </summary>
    private static async Task<Results<Ok<IReadOnlyList<ReferenceRangeDetail>>, UnauthorizedHttpResult>> GetAsync(
        HttpContext http,
        ReferenceService references,
        IReferenceOverrideStore store,
        GameType? gameType,
        StakesLevel? stakesLevel,
        CancellationToken cancellationToken)
    {
        if (!http.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        var gt = gameType ?? GameType.Tournament;
        var sl = stakesLevel ?? StakesLevel.Low;

        var defaults = ReferenceRanges.For(sl, gt);
        var overrides = await store.ListAsync(userId, gt, cancellationToken);
        var lookup = overrides.ToDictionary(o => (o.Stat, o.Position));

        var result = defaults.Select(d =>
        {
            var isCustom = lookup.TryGetValue((d.Stat, d.Position), out var o);
            return new ReferenceRangeDetail(
                d.Stat,
                d.Position,
                isCustom ? o!.MinRate : d.Min,
                isCustom ? o!.MaxRate : d.Max,
                d.Min,
                d.Max,
                isCustom);
        }).ToList();

        return TypedResults.Ok<IReadOnlyList<ReferenceRangeDetail>>(result);
    }

    /// <summary>Upsert one reference override. Elite plan required.</summary>
    private static async Task<Results<Ok, BadRequest<string>, UnauthorizedHttpResult>> SaveAsync(
        HttpContext http,
        SaveReferenceRequest request,
        IReferenceOverrideStore store,
        CancellationToken cancellationToken)
    {
        if (request.Min < 0 || request.Max > 1 || request.Min >= request.Max)
            return TypedResults.BadRequest("min must be ≥ 0, max must be ≤ 1, and min must be < max.");

        // Validate that the stat+position combination exists in the defaults.
        var defaults = ReferenceRanges.For(StakesLevel.Low, request.GameType);
        if (!defaults.Any(d => d.Stat == request.Stat && d.Position == request.Position))
            return TypedResults.BadRequest($"No default reference for {request.Stat} at position {request.Position}.");

        if (!http.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();
        await store.SaveAsync(new ReferenceOverride
        {
            UserId = userId,
            Stat = request.Stat,
            Position = request.Position,
            GameType = request.GameType,
            MinRate = request.Min,
            MaxRate = request.Max,
        }, cancellationToken);

        return TypedResults.Ok();
    }

    /// <summary>Delete one reference override (revert to default). Elite plan required.</summary>
    private static async Task<Results<Ok, NotFound, UnauthorizedHttpResult>> DeleteAsync(
        HttpContext http,
        [AsParameters] DeleteReferenceRequest request,
        IReferenceOverrideStore store,
        CancellationToken cancellationToken)
    {
        if (!http.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();
        return await store.DeleteAsync(userId, request.Stat, request.Position, request.GameType, cancellationToken)
            ? TypedResults.Ok()
            : TypedResults.NotFound();
    }

    /// <summary>Reset all overrides for a game type. Elite plan required.</summary>
    private static async Task<Results<Ok<int>, UnauthorizedHttpResult>> ResetAsync(
        HttpContext http,
        GameType? gameType,
        IReferenceOverrideStore store,
        CancellationToken cancellationToken)
    {
        if (!http.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();
        var gt = gameType ?? GameType.Tournament;
        var count = await store.DeleteAllAsync(userId, gt, cancellationToken);
        return TypedResults.Ok(count);
    }
}
