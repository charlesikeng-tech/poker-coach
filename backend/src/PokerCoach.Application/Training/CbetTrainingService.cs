using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Training;

/// <summary>One answer given in a c-bet drill, as stored.</summary>
/// <param name="SourceHandId">Quiz on real hands: the hand the spot comes from; null for random spots.</param>
public sealed record CbetAttempt(TableFormat Format, BoardTexture Texture, bool IsInPosition, CbetDecision Answer, bool Correct, DateTimeOffset AnsweredAt, Guid? SourceHandId = null);

public interface ICbetTrainingStore
{
    Task RecordAsync(Guid userId, CbetAttempt attempt, CancellationToken cancellationToken);

    /// <summary>Real hands already asked in the c-bet quiz, with whether the latest answer was right.</summary>
    Task<IReadOnlyDictionary<Guid, bool>> RealHandOutcomesAsync(Guid userId, TableFormat format, CancellationToken cancellationToken);
}

/// <param name="Actual">What the hero did that day.</param>
/// <param name="Remaining">Missed real spots left to fix, this one included.</param>
public sealed record RealCbetDrill(CbetSpot Spot, Guid HandId, DateTimeOffset PlayedAt, RealCbetAction Actual, int Remaining);

/// <summary>
/// C-bet trainer: deals random c-bet spots or serves real hands where the player deviated from the reference.
/// </summary>
public sealed class CbetTrainingService(ICbetTrainingStore store, IRealSpotStore? realSpots = null, TimeProvider? time = null, Random? random = null)
{
    /// <summary>Real spots looked at: recent play, the player's current habits.</summary>
    public const int RealSpotDays = 90;

    internal const int RealSpotPool = 30;

    /// <summary>
    /// A spot from the player's own hands where his c-bet decision differed from the reference,
    /// not yet fixed (answered right in the quiz). Null when none is left.
    /// </summary>
    public async Task<RealCbetDrill?> NextRealAsync(Guid userId, TableFormat format, CancellationToken cancellationToken)
    {
        if (realSpots is null || time is null)
        {
            return null;
        }

        var rng = random ?? Random.Shared;
        var since = time.GetUtcNow().AddDays(-RealSpotDays);
        var rows = await realSpots.ListCbetSpotsAsync(userId, format, since, HeroHandFacts.Version, cancellationToken);
        var outcomes = await store.RealHandOutcomesAsync(userId, format, cancellationToken);
        var missed = rows
            .Select(r => RealCbetSpots.From(r))
            .OfType<RealCbetSpot>()
            .Where(s => s.Missed && !outcomes.GetValueOrDefault(s.HandId))
            .OrderByDescending(s => s.PlayedAt)
            .ToList();

        if (missed.Count == 0)
        {
            return null;
        }

        var pick = missed[rng.Next(Math.Min(missed.Count, RealSpotPool))];
        return new RealCbetDrill(
            pick.Spot,
            pick.HandId,
            pick.PlayedAt,
            pick.Actual,
            missed.Count);
    }
}
