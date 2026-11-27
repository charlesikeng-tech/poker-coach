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

/// <summary>Reads distinct opponent names for a tournament from the hand store.</summary>
public interface IScoutingStore
{
    /// <summary>Distinct non-hero player names from the hands of a tournament owned by the user.</summary>
    Task<IReadOnlyList<string>> GetTournamentOpponentNamesAsync(Guid userId, Guid tournamentId, CancellationToken cancellationToken);
}

/// <summary>Builds a scouting report for a tournament: who was at the table, their tendencies, the table composition.</summary>
public sealed class ScoutingService(
    IScoutingStore scoutingStore,
    IOpponentStatsReader opponentStatsReader,
    TournamentDetailService tournamentDetailService)
{
    public async Task<ScoutingReport?> GetAsync(Guid userId, Guid tournamentId, CancellationToken cancellationToken)
    {
        // Verify the tournament exists and belongs to the user.
        var detail = await tournamentDetailService.GetAsync(userId, tournamentId, cancellationToken);
        if (detail is null)
        {
            return null;
        }

        var opponentNames = await scoutingStore.GetTournamentOpponentNamesAsync(userId, tournamentId, cancellationToken);
        if (opponentNames.Count == 0)
        {
            return new ScoutingReport([], new TableComposition(0, 0, 0, 0, 0, 0, 0, 0));
        }

        var stats = await opponentStatsReader.GetByUserAsync(userId, opponentNames, cancellationToken);

        var format = detail.Format;
        var opponents = opponentNames
            .Select(name =>
            {
                var s = stats.GetValueOrDefault(name);
                var type = s?.Classify(format) ?? PlayerType.Unknown;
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
