using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;

namespace PokerCoach.Application.Training;

/// <summary>One answer given in a c-bet drill, as stored.</summary>
public sealed record CbetAttempt(TableFormat Format, BoardTexture Texture, bool IsInPosition, CbetDecision Answer, bool Correct, DateTimeOffset AnsweredAt);

public interface ICbetTrainingStore
{
    Task RecordAsync(Guid userId, CbetAttempt attempt, CancellationToken cancellationToken);
}
