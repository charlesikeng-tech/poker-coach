using PokerCoach.Api.Authentication;

namespace PokerCoach.Api.Admin;

/// <summary>
/// When impersonating, blocks all non-safe HTTP methods except the stop-impersonation endpoint.
/// This ensures read-only mode is enforced server-side.
/// </summary>
public sealed class ImpersonationReadOnlyMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> SafeMethods = ["GET", "HEAD", "OPTIONS"];
    private const string StopPath = "/api/admin/impersonate/stop";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.IsImpersonating()
            && !SafeMethods.Contains(context.Request.Method)
            && !string.Equals(context.Request.Path.Value, StopPath, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { code = "IMPERSONATION_READONLY" });
            return;
        }

        await next(context);
    }
}
