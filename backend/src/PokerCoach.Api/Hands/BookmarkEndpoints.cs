using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Authentication;
using PokerCoach.Application.Hands;

namespace PokerCoach.Api.Hands;

public sealed record BookmarkRequest(string? Note);

public sealed record BookmarkStatusResponse(bool Bookmarked);

public sealed record BookmarkListResponse(
    IReadOnlyList<HandBookmarkSummary> Items,
    int Page,
    int PageSize,
    int TotalCount);

public static class BookmarkEndpoints
{
    public static IEndpointRouteBuilder MapBookmarkEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/hands/{id:guid}/bookmark", GetStatusAsync).WithTags("Bookmarks");
        endpoints.MapPut("/api/hands/{id:guid}/bookmark", AddAsync).WithTags("Bookmarks");
        endpoints.MapDelete("/api/hands/{id:guid}/bookmark", RemoveAsync).WithTags("Bookmarks");
        endpoints.MapGet("/api/bookmarks", ListAsync).WithTags("Bookmarks");
        return endpoints;
    }

    private static async Task<Results<Ok<BookmarkStatusResponse>, UnauthorizedHttpResult>> GetStatusAsync(
        Guid id,
        HttpContext context,
        IHandBookmarkStore bookmarks,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        var exists = await bookmarks.ExistsAsync(userId, id, cancellationToken);
        return TypedResults.Ok(new BookmarkStatusResponse(exists));
    }

    private static async Task<Results<Ok<BookmarkStatusResponse>, UnauthorizedHttpResult>> AddAsync(
        Guid id,
        BookmarkRequest? request,
        HttpContext context,
        IHandBookmarkStore bookmarks,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        if (!await bookmarks.ExistsAsync(userId, id, cancellationToken))
            await bookmarks.AddAsync(userId, id, request?.Note, cancellationToken);
        else if (request?.Note is not null)
            await bookmarks.UpdateNoteAsync(userId, id, request.Note, cancellationToken);

        return TypedResults.Ok(new BookmarkStatusResponse(true));
    }

    private static async Task<Results<Ok<BookmarkStatusResponse>, UnauthorizedHttpResult>> RemoveAsync(
        Guid id,
        HttpContext context,
        IHandBookmarkStore bookmarks,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        await bookmarks.RemoveAsync(userId, id, cancellationToken);
        return TypedResults.Ok(new BookmarkStatusResponse(false));
    }

    private static async Task<Results<Ok<BookmarkListResponse>, UnauthorizedHttpResult>> ListAsync(
        int? page,
        int? pageSize,
        HttpContext context,
        IHandBookmarkStore bookmarks,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
            return TypedResults.Unauthorized();

        var p = Math.Max(1, page ?? 1);
        var ps = Math.Clamp(pageSize ?? 20, 1, 100);
        var items = await bookmarks.ListAsync(userId, p, ps, cancellationToken);
        var total = await bookmarks.CountAsync(userId, cancellationToken);
        return TypedResults.Ok(new BookmarkListResponse(items, p, ps, total));
    }
}
