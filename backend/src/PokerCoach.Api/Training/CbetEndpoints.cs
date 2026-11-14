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

/// <param name="Cards">Hero's hole cards: ["Ah", "Ks"].</param>
/// <param name="Flop">Three flop cards: ["Jh", "Ts", "4c"].</param>
public sealed record CbetSpotResponse(
    TableFormat Format,
    PokerPosition HeroPosition,
    PokerPosition CallerPosition,
    string Hand,
    IReadOnlyList<string> Cards,
    IReadOnlyList<string> Flop,
    string Texture,
    bool IsInPosition,
    string RecommendedSize,
    RealCbetHandResponse? Real = null);

/// <param name="Answer">bet or check.</param>
/// <param name="SourceHandId">Set when answering a real hand from the quiz.</param>
public sealed record CbetAnswerRequest(
    TableFormat? Format,
    PokerPosition? HeroPosition,
    PokerPosition? CallerPosition,
    string? Texture,
    bool? IsInPosition,
    string? Answer,
    Guid? SourceHandId = null);

public sealed record CbetResultResponse(
    CbetDecision Expected,
    bool Correct,
    decimal ReferenceFrequency,
    string RecommendedSize);

/// <summary>Quiz on real c-bet hands: where the spot comes from and what the hero did that day.</summary>
/// <param name="Remaining">Missed real spots left to fix, this one included.</param>
public sealed record RealCbetHandResponse(Guid HandId, DateTimeOffset PlayedAt, RealCbetAction Actual, int Remaining);

/// <summary>
/// C-bet drills: hero raised preflop, got called, and decides whether to continuation-bet on the flop.
/// The answer key uses the reference frequency for the board texture and positional advantage.
/// </summary>
public static class CbetEndpoints
{
    private const string NoRealCbetSpotLeft = "NO_REAL_CBET_SPOT_LEFT";

    public static IEndpointRouteBuilder MapCbetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/training/cbet").WithTags("Training");
        group.MapGet("/spot", GetSpot);
        group.MapGet("/real", GetRealSpotAsync).RequiresFeature(Feature.TrainingOwnHands);
        group.MapPost("/answers", Answer).AddEndpointFilter<AntiforgeryValidationFilter>();
        return endpoints;
    }

    private static Results<Ok<CbetSpotResponse>, ProblemHttpResult> GetSpot(string format = "sixMax")
    {
        if (!TableFormatQuery.TryParse(format, out var tableFormat) || tableFormat is not { } parsedFormat)
        {
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);
        }

        var spot = CbetDrill.Deal(Random.Shared, parsedFormat);

        return TypedResults.Ok(new CbetSpotResponse(
            spot.Format,
            spot.HeroPosition,
            spot.CallerPosition,
            spot.Hand.ToString(),
            [spot.First.ToString(), spot.Second.ToString()],
            spot.Flop.Select(c => c.ToString()).ToList(),
            Camel(spot.Texture),
            spot.IsInPosition,
            Camel(spot.RecommendedSize)));
    }

    private static async Task<Results<Ok<CbetResultResponse>, ProblemHttpResult, UnauthorizedHttpResult>> Answer(
        CbetAnswerRequest request,
        HttpContext context,
        ICbetTrainingStore store,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (request.Format is not { } format)
        {
            return ApiProblems.Validation("format", "Required.");
        }

        if (request.Texture is not { } textureStr || !Enum.TryParse<BoardTexture>(textureStr, ignoreCase: true, out var texture) || !Enum.IsDefined(texture))
        {
            return ApiProblems.Validation("texture", "Must be one of: Dry, SemiWet, Wet, Paired, Trips.");
        }

        if (request.IsInPosition is not { } isIp)
        {
            return ApiProblems.Validation("isInPosition", "Required.");
        }

        if (request.Answer is not { } answerStr || !Enum.TryParse<CbetDecision>(answerStr, ignoreCase: true, out var answer) || !Enum.IsDefined(answer))
        {
            return ApiProblems.Validation("answer", "Must be bet or check.");
        }

        var (frequency, size) = ReferenceCbetRanges.For(texture, isIp);

        // The expected answer is the majority play for this texture/position (deterministic).
        var expected = frequency >= 0.5m ? CbetDecision.Bet : CbetDecision.Check;
        var correct = answer == expected;

        await store.RecordAsync(userId, new CbetAttempt(format, texture, isIp, answer, correct, time.GetUtcNow(), request.SourceHandId), cancellationToken);

        return TypedResults.Ok(new CbetResultResponse(
            expected,
            correct,
            frequency,
            Camel(size)));
    }

    private static async Task<Results<Ok<CbetSpotResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetRealSpotAsync(
        HttpContext context,
        CbetTrainingService training,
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
            return ApiProblems.WithCode(StatusCodes.Status404NotFound, NoRealCbetSpotLeft, "No missed real c-bet spot left to train.");
        }

        var spot = real.Spot;
        return TypedResults.Ok(new CbetSpotResponse(
            spot.Format,
            spot.HeroPosition,
            spot.CallerPosition,
            spot.Hand.ToString(),
            [spot.First.ToString(), spot.Second.ToString()],
            spot.Flop.Select(c => c.ToString()).ToList(),
            Camel(spot.Texture),
            spot.IsInPosition,
            Camel(spot.RecommendedSize),
            new RealCbetHandResponse(real.HandId, real.PlayedAt, real.Actual, real.Remaining)));
    }

    private static string Camel<T>(T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
