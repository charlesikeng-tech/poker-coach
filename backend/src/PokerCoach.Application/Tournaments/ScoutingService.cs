using PokerCoach.Application.Hands;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Tournaments;

/// <summary>One opponent seen in a tournament, with their global aggregate stats.</summary>
public sealed record ScoutedOpponent(
    Guid? Id,
    string Name,
    OpponentStats Stats,
    PlayerType Type,
    ClassificationConfidence Confidence);

/// <summary>Archetype distribution across a tournament's opponents.</summary>
public sealed record TableComposition(
    int Total,
    int Nit,
    int Tag,
    int Lag,
    int CallingStation,
    int Maniac,
    int Shark,
    int Unknown);

/// <summary>Scouting report for a tournament: opponents encountered and table composition.</summary>
public sealed record ScoutingReport(
    IReadOnlyList<ScoutedOpponent> Opponents,
    TableComposition Composition);

/// <summary>Reads tournament scouting data from the hand store.</summary>
public interface IScoutingStore
{
    /// <summary>Distinct non-hero player names from the hands of a tournament owned by the user.</summary>
    Task<IReadOnlyList<string>> GetTournamentOpponentNamesAsync(Guid userId, Guid tournamentId, CancellationToken cancellationToken);

    /// <summary>Returns the dominant table format for a tournament, or null if the tournament doesn't belong to the user.</summary>
    Task<TableFormat?> GetTournamentFormatAsync(Guid userId, Guid tournamentId, CancellationToken cancellationToken);
}

/// <summary>Builds a scouting report for a tournament: who was at the table, their tendencies, the table composition.</summary>
public sealed class ScoutingService(
    IScoutingStore scoutingStore,
    IOpponentStatsReader opponentStatsReader)
{
    public async Task<ScoutingReport?> GetAsync(Guid userId, Guid tournamentId, CancellationToken cancellationToken)
    {
        // Lightweight ownership check + format — no hand loading.
        var format = await scoutingStore.GetTournamentFormatAsync(userId, tournamentId, cancellationToken);
        if (format is null)
        {
            return null;
        }

        var opponentNames = await scoutingStore.GetTournamentOpponentNamesAsync(userId, tournamentId, cancellationToken);
        if (opponentNames.Count == 0)
        {
            return new ScoutingReport([], new TableComposition(0, 0, 0, 0, 0, 0, 0, 0));
        }

        var stats = await opponentStatsReader.GetByUserAsync(userId, opponentNames, cancellationToken);
        var opponents = opponentNames
            .Select(name =>
            {
                var s = stats.GetValueOrDefault(name);
                var type = s?.Classify(format.Value) ?? PlayerType.Unknown;
                var confidence = s?.Confidence ?? ClassificationConfidence.None;
                return new ScoutedOpponent(null, name, s ?? EmptyStats, type, confidence);
            })
            .OrderByDescending(o => o.Stats.Hands)
            .ToList();

        var composition = new TableComposition(
            opponents.Count,
            opponents.Count(o => o.Type == PlayerType.Nit),
            opponents.Count(o => o.Type == PlayerType.Tag),
            opponents.Count(o => o.Type == PlayerType.Lag),
            opponents.Count(o => o.Type == PlayerType.CallingStation),
            opponents.Count(o => o.Type == PlayerType.Maniac),
            opponents.Count(o => o.Type == PlayerType.Shark),
            opponents.Count(o => o.Type == PlayerType.Unknown));

        return new ScoutingReport(opponents, composition);
    }

    private static readonly OpponentStats EmptyStats = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
}
