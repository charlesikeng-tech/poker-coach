using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Subscriptions;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Billing;

internal sealed class CreditAdjustmentConfiguration : IEntityTypeConfiguration<CreditAdjustment>
{
    public void Configure(EntityTypeBuilder<CreditAdjustment> builder)
    {
        builder.ToTable("credit_adjustments", "subscriptions");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Reason).HasMaxLength(CreditAdjustment.ReasonMaxLength).IsRequired();

        // The admin author is kept for the record; the row stays when the admin account is deleted.
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.UserId);
    }
}

internal sealed class CreditAdjustmentStore(PokerCoachDbContext db) : ICreditAdjustmentStore
{
    public async Task SaveAsync(CreditAdjustment adjustment, CancellationToken cancellationToken)
    {
        db.Add(adjustment);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CreditAdjustmentView>> ListByUserAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        await db.Set<CreditAdjustment>().AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.AdjustedAt)
            .Select(a => new CreditAdjustmentView(a.Id, a.Amount, a.Reason, a.AdjustedBy, a.AdjustedAt))
            .ToListAsync(cancellationToken);

    public async Task<int> BalanceAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Set<CreditAdjustment>()
            .Where(a => a.UserId == userId)
            .SumAsync(a => a.Amount, cancellationToken);

    public async Task<IReadOnlyList<CreditAdjustmentExportView>> ListAllAsync(CancellationToken cancellationToken) =>
        await (from a in db.Set<CreditAdjustment>().AsNoTracking()
               join u in db.Set<User>() on a.UserId equals u.Id into users
               from u in users.DefaultIfEmpty()
               orderby a.AdjustedAt descending
               select new CreditAdjustmentExportView(
                   a.Id,
                   a.AdjustedAt,
                   a.UserId,
                   u != null ? u.Email : null,
                   a.Amount,
                   a.Reason,
                   a.AdjustedBy))
            .Take(50_000)
            .ToListAsync(cancellationToken);
}
