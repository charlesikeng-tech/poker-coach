using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Errors;
using PokerCoach.Domain.Poker;

namespace PokerCoach.Api.Poker;

/// <param name="Stacks">Chip count per player (2–10).</param>
/// <param name="Payouts">Prize per finishing position, index 0 = 1st place.</param>
/// <param name="HeroIndex">Hero's index in the stacks array (0-based).</param>
public sealed record BubbleFactorRequest(IReadOnlyList<decimal> Stacks, IReadOnlyList<decimal> Payouts, int HeroIndex);

public sealed record BubbleFactorResponse(
    decimal Factor,
    decimal IcmEquity,
    decimal IcmIfDoubleUp,
    decimal ChipEvMultiplier);

public static class BubbleFactorEndpoints
{
    public static IEndpointRouteBuilder MapBubbleFactorEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/tools/bubble-factor", Calculate)
            .AllowAnonymous()
            .WithTags("Tools");
        return app;
    }

    private static Results<Ok<BubbleFactorResponse>, ProblemHttpResult> Calculate(BubbleFactorRequest request)
    {
        var n = request.Stacks.Count;
        if (n < 2 || n > IcmCalculator.MaxPlayers)
        {
            return TypedResults.Problem(
                title: "Invalid player count",
                detail: $"Between 2 and {IcmCalculator.MaxPlayers} players are required.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        if (request.Payouts.Count == 0 || request.Payouts.Count > n)
        {
            return TypedResults.Problem(
                title: "Invalid payout structure",
                detail: "Payouts must have between 1 and the number of players entries.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        if (request.Stacks.Any(s => s <= 0) || request.Payouts.Any(p => p < 0))
        {
            return TypedResults.Problem(
                title: "Invalid values",
                detail: "Stacks must be positive. Payouts must be non-negative.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        if (request.HeroIndex < 0 || request.HeroIndex >= n)
        {
            return TypedResults.Problem(
                title: "Invalid hero index",
                detail: $"Hero index must be between 0 and {n - 1}.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        var result = BubbleFactor.Compute(
            [.. request.Stacks],
            [.. request.Payouts],
            request.HeroIndex);

        return TypedResults.Ok(new BubbleFactorResponse(
            result.Factor,
            result.IcmEquity,
            result.IcmIfDoubleUp,
            result.ChipEvMultiplier));
    }
}
