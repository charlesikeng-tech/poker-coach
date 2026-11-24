namespace PokerCoach.Application.Hands;

public sealed record HandBookmarkSummary(
    Guid HandId,
    string? Note,
    string[]? Tags,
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

    Task AddAsync(Guid userId, Guid handId, string? note, string[]? tags, CancellationToken cancellationToken);

    Task RemoveAsync(Guid userId, Guid handId, CancellationToken cancellationToken);

    Task UpdateNoteAsync(Guid userId, Guid handId, string? note, CancellationToken cancellationToken);

    Task UpdateTagsAsync(Guid userId, Guid handId, string[]? tags, CancellationToken cancellationToken);

    Task<IReadOnlyList<HandBookmarkSummary>> ListAsync(Guid userId, int page, int pageSize, string? tag, CancellationToken cancellationToken);

    Task<int> CountAsync(Guid userId, string? tag, CancellationToken cancellationToken);
}
