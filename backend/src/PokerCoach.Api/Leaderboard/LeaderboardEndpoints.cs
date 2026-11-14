using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Application.Leaderboard;

namespace PokerCoach.Api.Leaderboard;

public sealed record LeaderboardEntryResponse(
    int Rank,
    string Alias,
    bool IsYou,
    int DrillAttempts,
    int DrillCorrect,
    decimal Accuracy);

public sealed record LeaderboardResponse(
    IReadOnlyList<LeaderboardEntryResponse> Entries,
    LeaderboardEntryResponse? You,
    int TotalPlayers);

public static class LeaderboardEndpoints
{
    public static IEndpointRouteBuilder MapLeaderboardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/leaderboard", GetAsync)
            .WithTags("Leaderboard");
        return endpoints;
    }

    private static async Task<Results<Ok<LeaderboardResponse>, UnauthorizedHttpResult>> GetAsync(
        HttpContext context,
        LeaderboardService service,
        int? days,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var periodDays = days is > 0 and <= 365 ? days.Value : LeaderboardService.DefaultPeriodDays;
        var result = await service.GetAsync(userId, periodDays, cancellationToken);

        return TypedResults.Ok(new LeaderboardResponse(
            result.Entries.Select(ToResponse).ToList(),
            result.You is { } you ? ToResponse(you) : null,
            result.TotalPlayers));
    }

    private static LeaderboardEntryResponse ToResponse(LeaderboardEntry e) =>
        new(e.Rank, e.Alias, e.IsYou, e.DrillAttempts, e.DrillCorrect,
            e.DrillAttempts > 0 ? Math.Round((decimal)e.DrillCorrect / e.DrillAttempts * 100, 1) : 0m);
}
