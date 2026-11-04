using PokerCoach.Domain.Identity;

namespace PokerCoach.Application.Identity;

/// <summary>Persistence port for HUD bearer tokens.</summary>
public interface IHudTokenStore
{
    /// <summary>Finds the active (non-revoked, non-expired) token by its hash.</summary>
    Task<HudToken?> FindActiveByHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Revokes all active tokens for this user (called before issuing a new one).</summary>
    Task RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    Task AddAsync(HudToken token, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
