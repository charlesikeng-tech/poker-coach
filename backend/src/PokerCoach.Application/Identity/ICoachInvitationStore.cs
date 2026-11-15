using PokerCoach.Domain.Identity;

namespace PokerCoach.Application.Identity;

public interface ICoachInvitationStore
{
    Task AddAsync(CoachInvitation invitation, CancellationToken cancellationToken);

    Task<CoachInvitation?> FindAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>Loads multiple invitations by id in a single query. Missing ids are absent from the result.</summary>
    Task<IReadOnlyDictionary<Guid, CoachInvitation>> FindByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<CoachInvitation>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
