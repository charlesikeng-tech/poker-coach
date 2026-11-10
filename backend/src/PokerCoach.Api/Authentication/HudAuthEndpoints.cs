using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Identity;
using PokerCoach.Domain.Identity;

namespace PokerCoach.Api.Authentication;

public static class HudAuthEndpoints
{
    public static IEndpointRouteBuilder MapHudAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth/hud").WithTags("HUD Authentication");

        group.MapGet("/callback", HudCallback);
        group.MapPost("/token", IssueTokenAsync).AllowAnonymous().RequireRateLimiting(LocalAccountEndpoints.RateLimitPolicy);
        group.MapPost("/revoke", RevokeAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapGet("/status", Status);

        return endpoints;
    }

    /// <summary>
    /// Landing page after Google sign-in for the HUD flow. The user is already authenticated via the
    /// session cookie (the Google redirect went through the normal login). This endpoint issues a HUD
    /// bearer token and presents it for the deep link or manual copy.
    /// </summary>
    private static async Task<Results<ContentHttpResult, UnauthorizedHttpResult>> HudCallback(
        HttpContext context,
        IHudTokenStore store,
        IUserAccountStore users)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var user = await users.FindByIdAsync(userId, context.RequestAborted);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var now = DateTimeOffset.UtcNow;
        await store.RevokeAllAsync(userId, now, context.RequestAborted);

        var (token, rawToken) = HudToken.Issue(userId, HudBearerHandler.TokenLifetime, now);
        await store.AddAsync(token, context.RequestAborted);

        var deepLink = $"nutsiq://auth?token={rawToken}";
        var displayName = System.Net.WebUtility.HtmlEncode(user.DisplayName);

        // Minimal self-contained HTML page — no external dependencies.
        var html = $$"""
            <!DOCTYPE html>
            <html lang="fr">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>NutsIQ HUD — Connexion</title>
              <style>
                *, *::before, *::after { box-sizing: border-box; margin: 0; padding: 0; }
                body { font-family: system-ui, -apple-system, sans-serif; background: #0d1117; color: #e6edf3; display: flex; align-items: center; justify-content: center; min-height: 100vh; }
                .card { background: #161b22; border: 1px solid #30363d; border-radius: 12px; padding: 2rem; max-width: 420px; text-align: center; }
                h1 { font-size: 1.25rem; margin-bottom: .5rem; }
                .name { color: #7ee787; }
                p { color: #8b949e; font-size: .875rem; margin-bottom: 1.25rem; }
                .btn { display: inline-block; padding: .75rem 1.5rem; border-radius: 8px; font-weight: 600; text-decoration: none; font-size: .875rem; cursor: pointer; }
                .btn-primary { background: #238636; color: #fff; border: none; margin-bottom: .75rem; }
                .btn-primary:hover { background: #2ea043; }
                .btn-copy { background: transparent; color: #8b949e; border: 1px solid #30363d; }
                .btn-copy:hover { color: #e6edf3; border-color: #8b949e; }
                .toast { display: none; color: #7ee787; font-size: .75rem; margin-top: .75rem; }
              </style>
            </head>
            <body>
              <div class="card">
                <h1>Connecté en tant que <span class="name">{{displayName}}</span></h1>
                <p>Clique sur le bouton pour ouvrir le HUD, ou copie le token manuellement.</p>
                <a class="btn btn-primary" href="{{deepLink}}">Ouvrir NutsIQ HUD</a><br/>
                <button class="btn btn-copy" onclick="copy()">Copier le token</button>
                <div class="toast" id="toast">✓ Token copié</div>
              </div>
              <script>
                function copy() {
                  navigator.clipboard.writeText('{{rawToken}}').then(() => {
                    const t = document.getElementById('toast');
                    t.style.display = 'block';
                    setTimeout(() => t.style.display = 'none', 2000);
                  });
                }
                // Auto-open the deep link.
                setTimeout(() => window.location.href = '{{deepLink}}', 300);
              </script>
            </body>
            </html>
            """;

        return TypedResults.Content(html, "text/html");
    }

    /// <summary>Revokes the caller's HUD token (logout from HUD or from the web account settings).</summary>
    private static async Task<Results<NoContent, UnauthorizedHttpResult>> RevokeAsync(
        HttpContext context,
        IHudTokenStore store)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        await store.RevokeAllAsync(userId, DateTimeOffset.UtcNow, context.RequestAborted);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Direct email/password login for the HUD desktop app. Issues a HUD bearer token without a cookie session.
    /// Rate-limited by IP, no Turnstile (Electron cannot render it).
    /// </summary>
    private static async Task<Results<Ok<HudTokenResponse>, ProblemHttpResult>> IssueTokenAsync(
        HudLoginRequest request,
        LocalAccountService accounts,
        IHudTokenStore store,
        IUserAccountStore users,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return ApiProblems.WithCode(StatusCodes.Status400BadRequest, "INVALID_CREDENTIALS", "Email and password are required.");
        }

        var outcome = await accounts.SignInAsync(request.Email, request.Password, cancellationToken);
        if (outcome.User is not { } user)
        {
            return outcome.Failure switch
            {
                LocalSignInFailure.EmailNotConfirmed => ApiProblems.WithCode(StatusCodes.Status403Forbidden, "EMAIL_NOT_CONFIRMED", "Confirm your email address first."),
                LocalSignInFailure.Locked => ApiProblems.WithCode(StatusCodes.Status429TooManyRequests, "ACCOUNT_LOCKED", "Too many failed attempts. Try again later."),
                _ => ApiProblems.WithCode(StatusCodes.Status401Unauthorized, "INVALID_CREDENTIALS", "Wrong email or password."),
            };
        }

        var now = DateTimeOffset.UtcNow;
        await store.RevokeAllAsync(user.Id, now, cancellationToken);

        var (token, rawToken) = HudToken.Issue(user.Id, HudBearerHandler.TokenLifetime, now);
        await store.AddAsync(token, cancellationToken);

        return TypedResults.Ok(new HudTokenResponse(rawToken, user.Id, user.DisplayName));
    }

    /// <summary>Health check: the HUD calls this on startup to verify the token is still valid.</summary>
    private static async Task<Results<Ok<HudStatusResponse>, UnauthorizedHttpResult>> Status(
        HttpContext context,
        IUserAccountStore users,
        CancellationToken cancellationToken)
    {
        if (!context.User.TryGetUserId(out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var user = await users.FindByIdAsync(userId, cancellationToken);
        return TypedResults.Ok(new HudStatusResponse(userId, user?.DisplayName, user?.Email));
    }
}

public sealed record HudLoginRequest(string? Email, string? Password);

public sealed record HudTokenResponse(string Token, Guid UserId, string? DisplayName);

public sealed record HudStatusResponse(Guid UserId, string? DisplayName, string? Email);
