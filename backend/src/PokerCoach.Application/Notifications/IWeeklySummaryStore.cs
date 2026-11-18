using PokerCoach.Domain.Notifications;

namespace PokerCoach.Application.Notifications;

public interface IWeeklySummaryStore
{
    Task<bool> ExistsAsync(Guid userId, DateOnly weekStart, CancellationToken cancellationToken);

    Task AddAsync(WeeklySummary summary, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
