using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Errors;
using PokerCoach.Api.Statistics;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Identity;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Api.Coaching;

/// <param name="ReportContext">The original coaching report text the question is about.</param>
/// <param name="ReportKind">One of the valid report kinds: "tournament-debrief", "week-review", etc.</param>
/// <param name="Question">The player's follow-up question (max 500 characters).</param>
/// <param name="Format">Table format for context; defaults to "sixMax".</param>
public sealed record CoachingQaRequest(
    string? ReportContext,
    string? ReportKind,
    string? Question,
    string? Language,
    string? Format = null);

public sealed record CoachingQaResponse(string Answer, string Model, DateTimeOffset CreatedAt);

public static class CoachingQaEndpoints
{
    private static readonly JsonSerializerOptions SseJsonOptions = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapCoachingQaEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/coaching/qa", AskAsync)
            .WithTags("Coaching")
            .AddEndpointFilter<AntiforgeryValidationFilter>()
            .RequireRateLimiting(CoachingEndpoints.AiRateLimitPolicy);

        endpoints.MapPost("/api/coaching/qa/stream", AskStreamAsync)
            .WithTags("Coaching")
            .AddEndpointFilter<AntiforgeryValidationFilter>()
            .RequireRateLimiting(CoachingEndpoints.AiRateLimitPolicy);

        return endpoints;
    }

    private static async Task AskStreamAsync(
        CoachingQaRequest request,
        HttpContext context,
        CoachingQaService qa,
        UserProfileService profiles,
        CancellationToken cancellationToken)
    {
        var (user, validationError) = await CoachingEndpoints.ResolveUserAsync(request.Language, context, profiles, cancellationToken);
        if (validationError is not null)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (user is not { } u)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (string.IsNullOrWhiteSpace(request.ReportContext)
            || request.ReportKind is not { } kind || !CoachingQaService.ValidReportKinds.Contains(kind)
            || string.IsNullOrWhiteSpace(request.Question)
            || request.Question.Length > CoachingQaService.MaxQuestionLength)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!TableFormatQuery.TryParse(request.Format ?? "sixMax", out var tableFormat) || tableFormat is not { } parsedFormat)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers.Connection = "keep-alive";

        await foreach (var evt in qa.AskStreamAsync(u.UserId, request.ReportContext, kind, request.Question, u.Language, u.StakesLevel, parsedFormat, cancellationToken))
        {
            var json = JsonSerializer.Serialize(evt, SseJsonOptions);
            await context.Response.WriteAsync($"data: {json}\n\n", cancellationToken);
            await context.Response.Body.FlushAsync(cancellationToken);
        }
    }

    private static async Task<Results<Ok<CoachingQaResponse>, ProblemHttpResult, UnauthorizedHttpResult>> AskAsync(
        CoachingQaRequest request,
        HttpContext context,
        CoachingQaService qa,
        UserProfileService profiles,
        CancellationToken cancellationToken)
    {
        var (user, validationError) = await CoachingEndpoints.ResolveUserAsync(request.Language, context, profiles, cancellationToken);
        if (validationError is not null) return validationError;
        if (user is not { } u) return TypedResults.Unauthorized();

        if (string.IsNullOrWhiteSpace(request.ReportContext))
        {
            return ApiProblems.Validation("reportContext", "Required.");
        }

        if (request.ReportKind is not { } kind || !CoachingQaService.ValidReportKinds.Contains(kind))
        {
            return ApiProblems.Validation("reportKind", $"Must be one of: {string.Join(", ", CoachingQaService.ValidReportKinds)}.");
        }

        if (string.IsNullOrWhiteSpace(request.Question))
        {
            return ApiProblems.Validation("question", "Required.");
        }

        if (request.Question.Length > CoachingQaService.MaxQuestionLength)
        {
            return ApiProblems.Validation("question", $"Must be at most {CoachingQaService.MaxQuestionLength} characters.");
        }

        if (!TableFormatQuery.TryParse(request.Format ?? "sixMax", out var tableFormat) || tableFormat is not { } parsedFormat)
        {
            return ApiProblems.Validation("format", TableFormatQuery.ValidationMessage);
        }

        var outcome = await qa.AskAsync(u.UserId, request.ReportContext, kind, request.Question, u.Language, u.StakesLevel, parsedFormat, cancellationToken);
        if (outcome.Answer is not { } answer)
        {
            return CoachingEndpoints.Problem(outcome.Failure!.Value, "QA_FAILED");
        }

        return TypedResults.Ok(new CoachingQaResponse(answer.Answer, outcome.Model!, outcome.CreatedAt!.Value));
    }
}
