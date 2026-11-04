using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Coaching;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Coaching;

namespace PokerCoach.Api.Hud;

public sealed record HudNoteRequest(string StatsText);

public sealed record HudNoteResponse(string Note);

public static class HudEndpoints
{
    public static IEndpointRouteBuilder MapHudEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/hud").WithTags("HUD");

        group.MapPost("/ai-note", GenerateAiNoteAsync);

        return endpoints;
    }

    private static async Task<Results<Ok<HudNoteResponse>, ProblemHttpResult, UnauthorizedHttpResult>> GenerateAiNoteAsync(
        HudNoteRequest request,
        HttpContext context,
        AiUsageGuard guard,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.StatsText))
        {
            return ApiProblems.Validation("statsText", "Stats text is required.");
        }

        var outcome = await guard.RunAsync<HudNote>(
            userId,
            AiTask.HudNote,
            async (model, ct) => await model.GenerateHudNoteAsync(new HudNotePrompt(request.StatsText), ct),
            cancellationToken);

        if (outcome.Answer is { } answer)
        {
            return TypedResults.Ok(new HudNoteResponse(answer.Value.Note));
        }

        return CoachingEndpoints.Problem(outcome.Failure!.Value, "HUD_NOTE_FAILED");
    }
}
