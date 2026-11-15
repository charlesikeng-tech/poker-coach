using Microsoft.EntityFrameworkCore;
using PokerCoach.Application.Identity;
using PokerCoach.Domain.Identity;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Identity;

internal sealed class CoachInvitationStore(PokerCoachDbContext db) : ICoachInvitationStore
{
    public async Task AddAsync(CoachInvitation invitation, CancellationToken cancellationToken)
    {
        db.Add(invitation);
        await Task.CompletedTask;
    }

    public Task<CoachInvitation?> FindAsync(Guid invitationId, CancellationToken cancellationToken) =>
        db.Set<CoachInvitation>().FirstOrDefaultAsync(i => i.Id == invitationId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, CoachInvitation>> FindByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0) return new Dictionary<Guid, CoachInvitation>();
        var list = await db.Set<CoachInvitation>()
            .Where(i => ids.Contains(i.Id))
            .ToListAsync(cancellationToken);
        return list.ToDictionary(i => i.Id);
    }

    public async Task<IReadOnlyList<CoachInvitation>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken) =>
        await db.Set<CoachInvitation>()
            .Where(i => i.StudentId == studentId && i.RevokedAt == null)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
