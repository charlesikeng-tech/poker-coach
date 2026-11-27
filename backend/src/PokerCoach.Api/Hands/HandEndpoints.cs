using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Hands;
using PokerCoach.Application.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Api.Hands;

/// <summary>A seat. Opponents include their screen name and archetype when enough data exists.</summary>
/// <param name="Cards">Text form ("Ah", "Tc"); null when unknown (not the hero, not shown).</param>
/// <param name="Collected">Chips collected from the pot(s), uncalled bets included.</param>
/// <param name="OpponentName">The opponent's screen name; null for the hero.</param>
/// <param name="OpponentType">Archetype classification (nit, tag, lag…); null when fewer than 20 hands or for the hero.</param>
/// <param name="OpponentHands">Number of hands observed; null for the hero.</param>
public sealed record ReplaySeatResponse(
    int SeatNumber,
    PokerPosition? Position,
    bool IsHero,
    bool IsDealt,
    long Stack,
    IReadOnlyList<string>? Cards,
    long Collected,
    string? OpponentName,
    string? OpponentType,
    int? OpponentHands,
    Guid? OpponentId);

/// <param name="Amount">Chips this action adds to the pot (a raise's increment, not its total).</param>
public sealed record ReplayActionResponse(Street Street, int SeatNumber, ActionKind Kind, long Amount, bool IsAllIn);

/// <param name="Index">Position of the hand in its tournament, from 1, in play order.</param>
/// <param name="AllInEquity">Hero's preflop all-in equity (0–1) when computed; null otherwise.</param>
public sealed record HandReplayResponse(
    Guid HandId,
    Guid? TournamentId,
    string? TournamentName,
    DateTimeOffset StartedAt,
    int Level,
    long SmallBlind,
    long BigBlind,
    long? Ante,
    int MaxSeats,
    int ButtonSeat,
    IReadOnlyList<ReplaySeatResponse> Seats,
    IReadOnlyList<ReplayActionResponse> Actions,
    IReadOnlyList<string> Board,
    int Index,
    int HandCount,
    Guid? PreviousHandId,
    Guid? NextHandId,
    decimal? AllInEquity);

public sealed record HandCommentaryRequest(string? Language);

public sealed record StandaloneCommentaryResponse(string Verdict, string Analysis, string? Suggestion, string Model, DateTimeOffset CreatedAt);

public static class HandEndpoints
{
    public static IEndpointRouteBuilder MapHandEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/hands/{id:guid}", GetAsync).WithTags("Hands");
        endpoints.MapGet("/api/hands/{id:guid}/commentary", GetCommentaryAsync).WithTags("Hands");
        endpoints.MapPost("/api/hands/{id:guid}/commentary", GenerateCommentaryAsync)
            .RequiresFeature(Feature.HandCommentary)
            .AddEndpointFilter<AntiforgeryValidationFilter>()
            .RequireRateLimiting(CoachingEndpoints.AiRateLimitPolicy)
            .WithTags("Hands");
        return endpoints;
    }

    private static string? ToCamelCase(string? value) =>
        value is { Length: > 0 } ? char.ToLowerInvariant(value[0]) + value[1..] : null;

    /// <summary>One hand for the replayer. Someone else's hand answers like a missing one.</summary>
    private static async Task<Results<Ok<HandReplayResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetAsync(
        Guid id,
        HttpContext context,
        HandReplayService hands,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var replay = await hands.GetAsync(userId, id, cancellationToken);
        if (replay is null)
        {
            return ApiProblems.WithCode(StatusCodes.Status404NotFound, "HAND_NOT_FOUND", "No such hand.");
        }

        return TypedResults.Ok(new HandReplayResponse(
            replay.HandId,
            replay.TournamentId,
            replay.TournamentName,
            replay.StartedAt,
            replay.Level,
            replay.SmallBlind,
            replay.BigBlind,
            replay.Ante,
            replay.MaxSeats,
            replay.ButtonSeat,
            replay.Seats
                .Select(s => new ReplaySeatResponse(
                    s.SeatNumber, s.Position, s.IsHero, s.IsDealt, s.Stack,
                    s.Cards?.Select(c => c.ToString()).ToList(), s.Collected,
                    s.OpponentName, ToCamelCase(s.OpponentType?.ToString()), s.OpponentHands, s.OpponentId))
                .ToList(),
            replay.Actions.Select(a => new ReplayActionResponse(a.Street, a.SeatNumber, a.Kind, a.Amount, a.IsAllIn)).ToList(),
            replay.Board.Select(c => c.ToString()).ToList(),
            replay.Index,
            replay.HandCount,
            replay.PreviousHandId,
            replay.NextHandId,
            replay.AllInEquity));
    }

    /// <summary>Cached commentary for one hand; 404 when none exists yet.</summary>
    private static async Task<Results<Ok<StandaloneCommentaryResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetCommentaryAsync(
        Guid id,
        string? language,
        HttpContext context,
        HandCommentaryService commentary,
        UserProfileService profiles,
        CancellationToken cancellationToken)
    {
        var (user, validationError) = await CoachingEndpoints.ResolveUserAsync(language, context, profiles, cancellationToken);
        if (validationError is not null) return validationError;
        if (user is not { } u) return TypedResults.Unauthorized();

        var view = await commentary.GetAsync(u.UserId, id, u.Language, cancellationToken);
        return view is not null
            ? TypedResults.Ok(new StandaloneCommentaryResponse(view.Report.Verdict, view.Report.Analysis, view.Report.Suggestion, view.Model, view.CreatedAt))
            : ApiProblems.WithCode(StatusCodes.Status404NotFound, "COMMENTARY_NOT_FOUND", "No commentary for this hand yet.");
    }

    /// <summary>Generates AI commentary for one hand (3 credits). Returns the cached report when one exists (free).</summary>
    private static async Task<Results<Ok<StandaloneCommentaryResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GenerateCommentaryAsync(
        Guid id,
        HandCommentaryRequest? request,
        HttpContext context,
        HandCommentaryService commentary,
        UserProfileService profiles,
        CancellationToken cancellationToken)
    {
        var (user, validationError) = await CoachingEndpoints.ResolveUserAsync(request?.Language, context, profiles, cancellationToken);
        if (validationError is not null) return validationError;
        if (user is not { } u) return TypedResults.Unauthorized();

        var outcome = await commentary.GenerateAsync(u.UserId, id, u.Language, u.StakesLevel, cancellationToken);
        return outcome.View is { } view
            ? TypedResults.Ok(new StandaloneCommentaryResponse(view.Report.Verdict, view.Report.Analysis, view.Report.Suggestion, view.Model, view.CreatedAt))
            : CoachingEndpoints.Problem(outcome.Failure!.Value, "COMMENTARY_NOT_AVAILABLE");
    }
}
