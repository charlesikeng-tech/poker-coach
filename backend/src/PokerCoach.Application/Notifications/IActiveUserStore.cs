namespace PokerCoach.Application.Notifications;

/// <summary>Lists user IDs eligible for the weekly summary: active, with email, opted in.</summary>
public interface IActiveUserStore
{
    /// <summary>Returns IDs of active users with an email and <see cref="Domain.Identity.User.EmailWeeklySummary"/> enabled.</summary>
    Task<IReadOnlyList<Guid>> ListActiveUserIdsAsync(CancellationToken cancellationToken);
}
