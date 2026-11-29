using PokerCoach.Application.Public;

namespace PokerCoach.Api.Public;

public static class PublicStatsEndpoints
{
    public const string CorsPolicyName = "PublicStats";

    public static IEndpointRouteBuilder MapPublicStatsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/public/stats", GetStatsAsync)
            .AllowAnonymous()
            .RequireCors(CorsPolicyName)
            .WithTags("Public");

        return endpoints;
    }

    private static async Task<IResult> GetStatsAsync(
        IPublicStatsStore store,
        CancellationToken cancellationToken)
    {
        var stats = await store.GetAsync(cancellationToken);
        return TypedResults.Ok(stats);
    }
}
