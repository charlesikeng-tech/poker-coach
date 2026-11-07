using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tests.Leaks;

/// <summary>A store that returns no overrides: the system defaults always apply.</summary>
internal sealed class NullReferenceOverrideStore : IReferenceOverrideStore
{
    public Task<IReadOnlyList<ReferenceOverride>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ReferenceOverride>>([]);

    public Task<IReadOnlyList<ReferenceOverride>> ListAsync(Guid userId, GameType gameType, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ReferenceOverride>>([]);

    public Task SaveAsync(ReferenceOverride entry, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<bool> DeleteAsync(Guid userId, LeakStat stat, PokerPosition? position, GameType gameType, TableFormat? format, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    public Task<int> DeleteAllAsync(Guid userId, GameType gameType, CancellationToken cancellationToken) =>
        Task.FromResult(0);
}

/// <summary>Factory for a <see cref="ReferenceService"/> that always returns system defaults (no user overrides).</summary>
internal static class DefaultReferences
{
    public static ReferenceService Service() => new(new NullReferenceOverrideStore());
}
