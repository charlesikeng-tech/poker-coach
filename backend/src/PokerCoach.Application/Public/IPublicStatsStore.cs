namespace PokerCoach.Application.Public;

public sealed record PublicStats(long HandsAnalyzed);

public interface IPublicStatsStore
{
    Task<PublicStats> GetAsync(CancellationToken cancellationToken);
}
