using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Training;

/// <summary>One answer given in a postflop barrel drill.</summary>
/// <param name="SourceHandId">Quiz on real hands: the hand the spot comes from; null for random spots.</param>
public sealed record PostflopAttempt(
    TableFormat Format,
    PostflopStreet Street,
    BoardTexture FlopTexture,
    TurnCardEffect TurnEffect,
    bool IsInPosition,
    BarrelDecision Answer,
    bool Correct,
    DateTimeOffset AnsweredAt,
    Guid? SourceHandId = null);

public interface IPostflopTrainingStore
{
    Task RecordAsync(Guid userId, PostflopAttempt attempt, CancellationToken cancellationToken);

    Task<PostflopDrillProgress> GetProgressAsync(Guid userId, TableFormat format, CancellationToken cancellationToken);

    /// <summary>Real hands already asked in the barrel quiz, with whether the latest answer was right.</summary>
    Task<IReadOnlyDictionary<Guid, bool>> RealHandOutcomesAsync(Guid userId, TableFormat format, CancellationToken cancellationToken);
}

/// <summary>Aggregated progress for the postflop drill.</summary>
public sealed record PostflopDrillProgress(int Attempts, int Correct, int Streak);

/// <param name="Actual">What the hero did that day.</param>
/// <param name="Remaining">Missed real barrel spots left to fix, this one included.</param>
public sealed record RealBarrelDrill(PostflopSpot Spot, Guid HandId, DateTimeOffset PlayedAt, RealBarrelAction Actual, int Remaining);

/// <summary>
/// Postflop barrel trainer: serves real hands where the player's barrel decision deviated from the reference.
/// </summary>
public sealed class PostflopBarrelTrainingService(IPostflopTrainingStore store, IRealSpotStore? realSpots = null, TimeProvider? time = null, Random? random = null)
{
    /// <summary>Real spots looked at: recent play.</summary>
    public const int RealSpotDays = 90;

    internal const int RealSpotPool = 30;

    /// <summary>
    /// A spot from the player's own hands where his barrel decision differed from the reference,
    /// not yet fixed. Null when none is left.
    /// </summary>
    public async Task<RealBarrelDrill?> NextRealAsync(Guid userId, TableFormat format, CancellationToken cancellationToken)
    {
        if (realSpots is null || time is null)
        {
            return null;
        }

        var rng = random ?? Random.Shared;
        var since = time.GetUtcNow().AddDays(-RealSpotDays);
        var rows = await realSpots.ListBarrelSpotsAsync(userId, format, since, HeroHandFacts.Version, cancellationToken);
        var outcomes = await store.RealHandOutcomesAsync(userId, format, cancellationToken);
        var missed = rows
            .Select(r => RealBarrelSpots.From(r))
            .OfType<RealBarrelSpot>()
            .Where(s => s.Missed && !outcomes.GetValueOrDefault(s.HandId))
            .OrderByDescending(s => s.PlayedAt)
            .ToList();

        if (missed.Count == 0)
        {
            return null;
        }

        var pick = missed[rng.Next(Math.Min(missed.Count, RealSpotPool))];
        return new RealBarrelDrill(
            pick.Spot,
            pick.HandId,
            pick.PlayedAt,
            pick.Actual,
            missed.Count);
    }
}
