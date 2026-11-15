using PokerCoach.Domain.Poker.Analysis;

namespace PokerCoach.Application.Hud;

public sealed record HudOpponentListItem(
    string OpponentName,
    string Room,
    int Hands,
    PlayerType Type,
    decimal VpipRate,
    decimal PfrRate,
    decimal ThreeBetRate,
    DateTimeOffset SyncedAt);

public sealed record HudOpponentListResult(IReadOnlyList<HudOpponentListItem> Items, int TotalCount);

public sealed record HudOpponentDetail(
    string OpponentName,
    string Room,
    OpponentStats Stats,
    PlayerType Type,
    DateTimeOffset SyncedAt);

public interface IHudOpponentReader
{
    Task<HudOpponentListResult> ListAsync(Guid userId, string? search, int page, int pageSize, CancellationToken cancellationToken);
    Task<HudOpponentDetail?> GetByNameAsync(Guid userId, string opponentName, CancellationToken cancellationToken);
}
