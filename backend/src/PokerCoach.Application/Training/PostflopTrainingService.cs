using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Training;

/// <summary>One answer given in a postflop barrel drill.</summary>
public sealed record PostflopAttempt(
    TableFormat Format,
    PostflopStreet Street,
    BoardTexture FlopTexture,
    TurnCardEffect TurnEffect,
    bool IsInPosition,
    BarrelDecision Answer,
    bool Correct,
    DateTimeOffset AnsweredAt);

public interface IPostflopTrainingStore
{
    Task RecordAsync(Guid userId, PostflopAttempt attempt, CancellationToken cancellationToken);

    Task<PostflopDrillProgress> GetProgressAsync(Guid userId, TableFormat format, CancellationToken cancellationToken);
}

/// <summary>Aggregated progress for the postflop drill.</summary>
public sealed record PostflopDrillProgress(int Attempts, int Correct, int Streak);
