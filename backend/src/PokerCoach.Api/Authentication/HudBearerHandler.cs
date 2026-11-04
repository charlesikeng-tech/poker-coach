using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using PokerCoach.Application.Identity;
using PokerCoach.Domain.Identity;

namespace PokerCoach.Api.Authentication;

/// <summary>
/// Authenticates HUD requests via <c>Authorization: Bearer {raw-token}</c>.
/// The raw token is hashed and looked up; valid tokens extend their sliding expiration.
/// </summary>
public sealed class HudBearerHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "HudBearer";

    /// <summary>Sliding expiration matching the initial lifetime.</summary>
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromDays(90);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var raw = header["Bearer ".Length..].Trim();
        if (raw.Length != HudToken.RawTokenBytes * 2)
        {
            return AuthenticateResult.Fail("Invalid token format.");
        }

        string hash;
        try
        {
            hash = HudToken.HashRaw(raw);
        }
        catch
        {
            return AuthenticateResult.Fail("Invalid token format.");
        }

        var store = Context.RequestServices.GetRequiredService<IHudTokenStore>();
        var token = await store.FindActiveByHashAsync(hash, Context.RequestAborted);
        if (token is null)
        {
            return AuthenticateResult.Fail("Token expired or revoked.");
        }

        // Sliding expiration.
        token.Touch(TokenLifetime, DateTimeOffset.UtcNow);
        await store.SaveChangesAsync(Context.RequestAborted);

        var claims = new[]
        {
            new Claim(AuthenticationSetup.UserIdClaim, token.UserId.ToString()),
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return AuthenticateResult.Success(ticket);
    }
}
