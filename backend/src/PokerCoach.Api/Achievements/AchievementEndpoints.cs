using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Application.Achievements;

namespace PokerCoach.Api.Achievements;

public sealed record AchievementSnapshotResponse(
    int Tournaments,
    int Hands,
    decimal Profit,
    decimal? Roi,
    decimal? ItmRate,
    int CashHands,
    decimal? CashBbPer100,
    int DrillAttempts,
    int DrillCorrect,
    int DrillStreak,
    int DebriefCount,
    int BookmarkCount);

public static class AchievementEndpoints
{
    public static void MapAchievementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/achievements/snapshot", GetSnapshotAsync)
            .WithTags("Achievements")
            .RequireAuthorization();
    }

    private static async Task<Results<Ok<AchievementSnapshotResponse>, UnauthorizedHttpResult>> GetSnapshotAsync(
        HttpContext context,
        AchievementSnapshotService service,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var snapshot = await service.GetAsync(userId, cancellationToken);

        return TypedResults.Ok(new AchievementSnapshotResponse(
            snapshot.Tournaments,
            snapshot.Hands,
            snapshot.Profit,
            snapshot.Roi,
            snapshot.ItmRate,
            snapshot.CashHands,
            snapshot.CashBbPer100,
            snapshot.DrillAttempts,
            snapshot.DrillCorrect,
            snapshot.DrillStreak,
            snapshot.DebriefCount,
            snapshot.BookmarkCount));
    }
}
