using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;

namespace PokerCoach.Application.Leaks;

/// <summary>
/// A user's override of one reference range. Overrides apply across all stakes levels: the user
/// decides their own target ranges independently of the system defaults per stakes.
/// </summary>
public sealed class ReferenceOverride
{
    public Guid UserId { get; init; }

    public LeakStat Stat { get; init; }

    /// <summary>Null for the global (all-positions) reference.</summary>
    public PokerPosition? Position { get; init; }

    public GameType GameType { get; init; }

    public decimal MinRate { get; set; }

    public decimal MaxRate { get; set; }
}

public interface IReferenceOverrideStore
{
    /// <summary>All overrides for the user, both game types.</summary>
    Task<IReadOnlyList<ReferenceOverride>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>All overrides for the user and game type.</summary>
    Task<IReadOnlyList<ReferenceOverride>> ListAsync(Guid userId, GameType gameType, CancellationToken cancellationToken);

    /// <summary>Upsert one override (insert or update).</summary>
    Task SaveAsync(ReferenceOverride entry, CancellationToken cancellationToken);

    /// <summary>Delete one override. Returns true if it existed.</summary>
    Task<bool> DeleteAsync(Guid userId, LeakStat stat, PokerPosition? position, GameType gameType, CancellationToken cancellationToken);

    /// <summary>Delete all overrides for the user and game type.</summary>
    Task<int> DeleteAllAsync(Guid userId, GameType gameType, CancellationToken cancellationToken);
}
