using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Api.Tournaments;

public sealed record VarianceResponse(
    int Sample,
    decimal MeanRoiPercent,
    decimal StdDevPerTournament,
    int BreakevenTournaments,
    decimal ProfitProbability500);

public static class VarianceEndpoints
{
    public static IEndpointRouteBuilder MapVarianceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/tournaments/variance", GetAsync)
            .WithTags("Tournaments");
        return endpoints;
    }

    private static async Task<Results<Ok<VarianceResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GetAsync(
        HttpContext context,
        ITournamentReadStore tournaments,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var facts = await tournaments.ListAsync(userId, null, null, cancellationToken);
        var results = facts
            .Select(f =>
            {
                var buyIn = f.PrizePoolBuyIn is { } pp && f.Fee is { } fee ? pp + (f.BountyBuyIn ?? 0m) + fee
                    : f.BuyInExcludingFee is { } excl && f.Fee is { } hf ? excl + hf
                    : (decimal?)null;
                var result = TournamentResult.Compute(buyIn, f.Entries, f.RebuyCost, f.AddonCost);
                return result;
            })
            .Where(r => r is { Status: TournamentResultStatus.Known, TotalBuyIn: not null, Profit: not null })
            .Select(r => (Cost: r.TotalBuyIn!.Value, Profit: r.Profit!.Value));

        var stats = VarianceAnalysis.Compute(results);
        if (stats is null)
        {
            return TypedResults.Problem(
                title: "Insufficient data",
                detail: $"At least {VarianceAnalysis.MinSample} tournaments with known results are needed.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        return TypedResults.Ok(new VarianceResponse(
            stats.Sample,
            stats.MeanRoiPercent,
            stats.StdDevPerTournament,
            stats.BreakevenTournaments,
            stats.ProfitProbability500));
    }
}
