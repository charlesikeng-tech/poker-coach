namespace PokerCoach.Application.Hands;

public sealed record HandBookmarkSummary(
    Guid HandId,
    string? Note,
    DateTimeOffset CreatedAt,
    DateTimeOffset HandStartedAt,
    string? TournamentName,
    string? HeroCards,
    long SmallBlind,
    long BigBlind,
    int MaxSeats);

public interface IHandBookmarkStore
{
    Task<bool> ExistsAsync(Guid userId, Guid handId, CancellationToken cancellationToken);

    Task AddAsync(Guid userId, Guid handId, string? note, CancellationToken cancellationToken);

    Task RemoveAsync(Guid userId, Guid handId, CancellationToken cancellationToken);

    Task UpdateNoteAsync(Guid userId, Guid handId, string? note, CancellationToken cancellationToken);

    Task<IReadOnlyList<HandBookmarkSummary>> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);

    Task<int> CountAsync(Guid userId, CancellationToken cancellationToken);
}
