using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Api.Errors;
using PokerCoach.Api.Statistics;
using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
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

public sealed record SaveReferenceRequest(LeakStat Stat, PokerPosition? Position, GameType GameType, decimal Min, decimal Max, TableFormat? Format = null);

public static class ReferenceEndpoints
{
    public static void MapReferenceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/references").WithTags("References");
        group.MapGet("/", GetAsync);
        group.MapPut("/", SaveAsync).RequiresFeature(Feature.CustomReferences).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/", DeleteAsync).RequiresFeature(Feature.CustomReferences).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapPost("/reset", ResetAsync).RequiresFeature(Feature.CustomReferences).AddEndpointFilter<AntiforgeryValidationFilter>();
    }

    /// <summary>
    /// Returns the merged reference ranges for the user's stakes and game type.
    /// Each range shows defaults and whether it was overridden. Available to all plans (read-only view).
    /// </summary>
    private static async Task<Results<Ok<IReadOnlyList<ReferenceRangeDetail>>, ProblemHttpResult, UnauthorizedHttpResult>> GetAsync(
        HttpContext http,
        ReferenceService references,
        IReferenceOverrideStore store,
        string? gameType,
        string? stakesLevel,
        string? format,
        CancellationToken cancellationToken)
    {
        if (!http.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        if (!GameTypeQuery.TryParse(gameType, out var parsedGameType))
            return ApiProblems.Validation("gameType", "Must be tournament or cashGame.");

        if (!TryParseStakesLevel(stakesLevel, out var parsedStakesLevel))
            return ApiProblems.Validation("stakesLevel", "Must be low, mid or high.");

        if (!TableFormatQuery.TryParse(format, out var tableFormat))
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);

        var gt = parsedGameType ?? GameType.Tournament;
        var sl = parsedStakesLevel ?? StakesLevel.Low;

        var defaults = ReferenceRanges.For(sl, gt, tableFormat);
        var overrides = await store.ListAsync(userId, gt, cancellationToken);

        // Format-specific override takes precedence over a null-format (all-formats) override.
        var byKey = overrides.ToLookup(o => (o.Stat, o.Position));
        var result = defaults.Select(d =>
        {
            var candidates = byKey[(d.Stat, d.Position)];
            var best = candidates.FirstOrDefault(o => o.Format == tableFormat)
                       ?? candidates.FirstOrDefault(o => o.Format is null);
            var isCustom = best is not null;
            return new ReferenceRangeDetail(
                d.Stat,
                d.Position,
                isCustom ? best!.MinRate : d.Min,
                isCustom ? best!.MaxRate : d.Max,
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

        // Validate that the stat+position combination exists in the defaults for the given format.
        var defaults = ReferenceRanges.For(StakesLevel.Low, request.GameType, request.Format);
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
            Format = request.Format,
            MinRate = request.Min,
            MaxRate = request.Max,
        }, cancellationToken);

        return TypedResults.Ok();
    }

    /// <summary>Delete one reference override (revert to default). Elite plan required.</summary>
    private static async Task<Results<Ok, NotFound, ProblemHttpResult, UnauthorizedHttpResult>> DeleteAsync(
        HttpContext http,
        IReferenceOverrideStore store,
        string? stat,
        string? gameType,
        string? position,
        string? format,
        CancellationToken cancellationToken)
    {
        if (!http.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        if (string.IsNullOrEmpty(stat) || !TryParseEnum<LeakStat>(stat, out var parsedStat))
            return ApiProblems.Validation("stat", "Required.");

        if (!GameTypeQuery.TryParse(gameType, out var parsedGameType) || parsedGameType is null)
            return ApiProblems.Validation("gameType", "Must be tournament or cashGame.");

        PokerPosition? parsedPosition = null;
        if (!string.IsNullOrEmpty(position))
        {
            if (!TryParseEnum<PokerPosition>(position, out var pos))
                return ApiProblems.Validation("position", "Invalid position.");
            parsedPosition = pos;
        }

        if (!TableFormatQuery.TryParse(format, out var tableFormat))
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);

        return await store.DeleteAsync(userId, parsedStat, parsedPosition, parsedGameType.Value, tableFormat, cancellationToken)
            ? TypedResults.Ok()
            : TypedResults.NotFound();
    }

    /// <summary>Reset all overrides for a game type. Elite plan required.</summary>
    private static async Task<Results<Ok<int>, ProblemHttpResult, UnauthorizedHttpResult>> ResetAsync(
        HttpContext http,
        string? gameType,
        IReferenceOverrideStore store,
        CancellationToken cancellationToken)
    {
        if (!http.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        if (!GameTypeQuery.TryParse(gameType, out var parsedGameType))
            return ApiProblems.Validation("gameType", "Must be tournament or cashGame.");

        var gt = parsedGameType ?? GameType.Tournament;
        var count = await store.DeleteAllAsync(userId, gt, cancellationToken);
        return TypedResults.Ok(count);
    }

    private static bool TryParseStakesLevel(string? value, out StakesLevel? level)
    {
        level = null;
        if (value is null) return true;
        if (Enum.TryParse<StakesLevel>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(value, out _))
        {
            level = parsed;
            return true;
        }

        return false;
    }

    private static bool TryParseEnum<T>(string? value, out T result) where T : struct, Enum
    {
        result = default;
        if (value is null || int.TryParse(value, out _)) return false;
        return Enum.TryParse(value, ignoreCase: true, out result) && Enum.IsDefined(result);
    }
}
