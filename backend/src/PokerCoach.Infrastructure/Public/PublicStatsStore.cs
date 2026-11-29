using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PokerCoach.Application.Public;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Public;

internal sealed class PublicStatsStore(PokerCoachDbContext db, IMemoryCache cache) : IPublicStatsStore
{
    private const string CacheKey = "public:stats";

    public async Task<PublicStats> GetAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out PublicStats? cached) && cached is not null)
            return cached;

        var handsAnalyzed = await db.Database
            .SqlQueryRaw<long>("SELECT COUNT(*)::bigint AS \"Value\" FROM poker.hands")
            .SingleAsync(cancellationToken);

        var stats = new PublicStats(handsAnalyzed);
        cache.Set(CacheKey, stats, TimeSpan.FromMinutes(5));
        return stats;
    }
}
