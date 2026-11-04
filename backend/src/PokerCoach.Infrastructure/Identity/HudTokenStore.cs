using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Identity;
using PokerCoach.Domain.Identity;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Identity;

internal sealed class HudTokenStore(PokerCoachDbContext db) : IHudTokenStore
{
    public Task<HudToken?> FindActiveByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.Set<HudToken>()
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash && t.RevokedAt == null && t.ExpiresAt > DateTimeOffset.UtcNow, cancellationToken);

    public async Task RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Set<HudToken>()
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

    public async Task AddAsync(HudToken token, CancellationToken cancellationToken)
    {
        db.Add(token);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
