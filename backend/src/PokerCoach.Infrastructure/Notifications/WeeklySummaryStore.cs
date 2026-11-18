using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Notifications;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Notifications;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Notifications;

internal sealed class WeeklySummaryConfiguration : IEntityTypeConfiguration<WeeklySummary>
{
    public void Configure(EntityTypeBuilder<WeeklySummary> builder)
    {
        builder.ToTable("weekly_summaries", NotificationsSchema.Name);
        builder.HasKey(s => new { s.UserId, s.WeekStart });
        builder.Property(s => s.SentAt).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WeeklySummaryStore(PokerCoachDbContext db) : IWeeklySummaryStore
{
    public Task<bool> ExistsAsync(Guid userId, DateOnly weekStart, CancellationToken cancellationToken) =>
        db.Set<WeeklySummary>().AnyAsync(s => s.UserId == userId && s.WeekStart == weekStart, cancellationToken);

    public Task AddAsync(WeeklySummary summary, CancellationToken cancellationToken)
    {
        db.Add(summary);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class ActiveUserStore(PokerCoachDbContext db) : IActiveUserStore
{
    public async Task<IReadOnlyList<Guid>> ListActiveUserIdsAsync(CancellationToken cancellationToken) =>
        await db.Set<User>()
            .Where(u => u.Status == UserStatus.Active && u.Email != null && u.EmailWeeklySummary)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
}
