using System.Security.Cryptography;

namespace PokerCoach.Domain.Identity;

/// <summary>
/// An opaque bearer token for the HUD desktop app. The raw token is shown once at creation;
/// only its SHA-256 hash is stored. One active token per user — issuing a new one revokes the previous.
/// </summary>
public sealed class HudToken
{
    public const int RawTokenBytes = 32;
    public const int HashLength = 64; // SHA-256 hex

    private HudToken()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>SHA-256 hex of the raw token. The raw value is never stored.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset LastUsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive => RevokedAt is null && ExpiresAt > DateTimeOffset.UtcNow;

    /// <summary>
    /// Creates a new token. Returns the entity and the raw token string (to show once to the user).
    /// </summary>
    public static (HudToken Token, string RawToken) Issue(Guid userId, TimeSpan lifetime, DateTimeOffset now)
    {
        var rawBytes = RandomNumberGenerator.GetBytes(RawTokenBytes);
        var raw = Convert.ToHexStringLower(rawBytes);
        var hash = HashRaw(raw);

        var token = new HudToken
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            TokenHash = hash,
            CreatedAt = now,
            ExpiresAt = now + lifetime,
            LastUsedAt = now,
        };

        return (token, raw);
    }

    public static string HashRaw(string rawToken)
    {
        var bytes = Convert.FromHexString(rawToken);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>Extends the expiration from now (sliding window).</summary>
    public void Touch(TimeSpan lifetime, DateTimeOffset now)
    {
        LastUsedAt = now;
        ExpiresAt = now + lifetime;
    }

    public void Revoke(DateTimeOffset now) => RevokedAt = now;
}
