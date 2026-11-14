using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Billing;
using PokerCoach.Api.Errors;
using PokerCoach.Api.Statistics;
using PokerCoach.Application.Training;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Subscriptions;
using PokerCoach.Domain.Training;

namespace PokerCoach.Api.Training;

public sealed record PostflopSpotResponse(
    TableFormat Format,
    PostflopStreet Street,
    PokerPosition HeroPosition,
    PokerPosition CallerPosition,
    string Hand,
    IReadOnlyList<string> Cards,
    IReadOnlyList<string> Flop,
    string Turn,
    string? River,
    string FlopTexture,
    string TurnEffect,
    string? RiverEffect,
    bool IsInPosition,
    string RecommendedSize,
    decimal ReferenceFrequency,
    RealBarrelHandResponse? Real = null);

/// <summary>Quiz on real barrel hands: where the spot comes from and what the hero did.</summary>
/// <param name="Remaining">Missed real barrel spots left to fix, this one included.</param>
public sealed record RealBarrelHandResponse(Guid HandId, DateTimeOffset PlayedAt, RealBarrelAction Actual, int Remaining);

/// <param name="SourceHandId">Set when answering a real hand from the quiz.</param>
public sealed record PostflopAnswerRequest(
    TableFormat? Format,
    PostflopStreet? Street,
    string? FlopTexture,
    string? TurnEffect,
    string? RiverEffect,
    bool? IsInPosition,
    string? Answer,
    Guid? SourceHandId = null);

public sealed record PostflopResultResponse(
    BarrelDecision Expected,
    bool Correct,
    decimal ReferenceFrequency,
    string RecommendedSize);

public sealed record PostflopProgressResponse(int Attempts, int Correct, int Streak);

/// <summary>
/// Postflop barrel drills: hero raised preflop, c-bet the flop, and decides whether to barrel
/// the turn or river. The answer key uses the reference frequency for the board development.
/// </summary>
public static class PostflopEndpoints
{
    private const string NoRealBarrelSpotLeft = "NO_REAL_BARREL_SPOT_LEFT";

    public static IEndpointRouteBuilder MapPostflopEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/training/postflop").WithTags("Training");
        group.MapGet("/spot", GetSpot);
        group.MapGet("/real", GetRealSpotAsync).RequiresFeature(Feature.TrainingOwnHands);
        group.MapPost("/answers", Answer).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapGet("/progress", GetProgress);
        return endpoints;
    }

    private static Results<Ok<PostflopSpotResponse>, ProblemHttpResult> GetSpot(
        string format = "sixMax",
        string street = "any")
    {
        if (!TableFormatQuery.TryParse(format, out var tableFormat) || tableFormat is not { } parsedFormat)
        {
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);
        }

        var spot = street.ToLowerInvariant() switch
        {
            "turn" => PostflopDrill.DealTurn(Random.Shared, parsedFormat),
            "river" => PostflopDrill.DealRiver(Random.Shared, parsedFormat),
            _ => PostflopDrill.DealAny(Random.Shared, parsedFormat),
        };

        return TypedResults.Ok(new PostflopSpotResponse(
            spot.Format,
            spot.Street,
            spot.HeroPosition,
            spot.CallerPosition,
            spot.Hand.ToString(),
            [spot.HeroFirst.ToString(), spot.HeroSecond.ToString()],
            spot.Flop.Select(c => c.ToString()).ToList(),
            spot.Turn.ToString(),
            spot.River?.ToString(),
            Camel(spot.FlopTexture),
            Camel(spot.TurnEffect),
            spot.RiverEffect is { } re ? Camel(re) : null,
            spot.IsInPosition,
            Camel(spot.RecommendedSize),
            spot.ReferenceFrequency));
    }

    private static async Task<Results<Ok<PostflopResultResponse>, ProblemHttpResult, UnauthorizedHttpResult>> Answer(
        PostflopAnswerRequest request,
        HttpContext context,
        IPostflopTrainingStore store,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (request.Format is not { } reqFormat)
        {
            return ApiProblems.Validation("format", "Required.");
        }

        if (request.Street is not { } reqStreet)
        {
            return ApiProblems.Validation("street", "Required.");
        }

        if (request.FlopTexture is not { } textureStr || !Enum.TryParse<BoardTexture>(textureStr, ignoreCase: true, out var texture) || !Enum.IsDefined(texture))
        {
            return ApiProblems.Validation("flopTexture", "Must be one of: Dry, SemiWet, Wet, Paired, Trips.");
        }

        if (request.TurnEffect is not { } effectStr || !Enum.TryParse<TurnCardEffect>(effectStr, ignoreCase: true, out var turnEffect) || !Enum.IsDefined(turnEffect))
        {
            return ApiProblems.Validation("turnEffect", "Must be one of: Blank, Overcard, DrawCompletes, PairsBoard, BringsDraws.");
        }

        if (request.IsInPosition is not { } isIp)
        {
            return ApiProblems.Validation("isInPosition", "Required.");
        }

        if (request.Answer is not { } answerStr || !Enum.TryParse<BarrelDecision>(answerStr, ignoreCase: true, out var answer) || !Enum.IsDefined(answer))
        {
            return ApiProblems.Validation("answer", "Must be bet or check.");
        }

        // River spots must include the river card effect.
        TurnCardEffect riverEffect = default;
        if (reqStreet == PostflopStreet.River)
        {
            if (request.RiverEffect is not { } riverStr || !Enum.TryParse(riverStr, ignoreCase: true, out riverEffect) || !Enum.IsDefined(riverEffect))
            {
                return ApiProblems.Validation("riverEffect", "Required for river spots. Must be one of: Blank, Overcard, DrawCompletes, PairsBoard, BringsDraws.");
            }
        }

        var (frequency, size) = reqStreet == PostflopStreet.River
            ? ReferenceBarrelRanges.ForRiver(texture, turnEffect, riverEffect, isIp)
            : ReferenceBarrelRanges.ForTurn(texture, turnEffect, isIp);

        var expected = ReferenceBarrelRanges.Decide(frequency);
        var correct = answer == expected;

        await store.RecordAsync(userId, new PostflopAttempt(
            reqFormat, reqStreet, texture, turnEffect, isIp, answer, correct, time.GetUtcNow(), request.SourceHandId), cancellationToken);

        return TypedResults.Ok(new PostflopResultResponse(expected, correct, frequency, size.ToString()));
    }

    private static async Task<Results<Ok<PostflopProgressResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetProgress(
        HttpContext context,
        IPostflopTrainingStore store,
        string format = "sixMax",
        CancellationToken cancellationToken = default)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (!TableFormatQuery.TryParse(format, out var tableFormat) || tableFormat is not { } parsedFormat)
        {
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);
        }

        var progress = await store.GetProgressAsync(userId, parsedFormat, cancellationToken);
        return TypedResults.Ok(new PostflopProgressResponse(progress.Attempts, progress.Correct, progress.Streak));
    }

    private static async Task<Results<Ok<PostflopSpotResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetRealSpotAsync(
        HttpContext context,
        PostflopBarrelTrainingService training,
        CancellationToken cancellationToken,
        string format = "sixMax")
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (!TableFormatQuery.TryParse(format, out var tableFormat) || tableFormat is not { } parsedFormat)
        {
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);
        }

        var real = await training.NextRealAsync(userId, parsedFormat, cancellationToken);
        if (real is null)
        {
            return ApiProblems.WithCode(StatusCodes.Status404NotFound, NoRealBarrelSpotLeft, "No missed real barrel spot left to train.");
        }

        var spot = real.Spot;
        return TypedResults.Ok(new PostflopSpotResponse(
            spot.Format,
            spot.Street,
            spot.HeroPosition,
            spot.CallerPosition,
            spot.Hand.ToString(),
            [spot.HeroFirst.ToString(), spot.HeroSecond.ToString()],
            spot.Flop.Select(c => c.ToString()).ToList(),
            spot.Turn.ToString(),
            spot.River?.ToString(),
            Camel(spot.FlopTexture),
            Camel(spot.TurnEffect),
            spot.RiverEffect is { } rre ? Camel(rre) : null,
            spot.IsInPosition,
            Camel(spot.RecommendedSize),
            spot.ReferenceFrequency,
            new RealBarrelHandResponse(real.HandId, real.PlayedAt, real.Actual, real.Remaining)));
    }

    private static string Camel<T>(T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
