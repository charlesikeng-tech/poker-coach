using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Subscriptions;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Billing;

internal sealed class BroadcastBannerConfiguration : IEntityTypeConfiguration<BroadcastBanner>
{
    public void Configure(EntityTypeBuilder<BroadcastBanner> builder)
    {
        builder.ToTable("broadcast_banners", "subscriptions");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Title).HasMaxLength(BroadcastBanner.TitleMaxLength).IsRequired();
        builder.Property(b => b.Message).HasMaxLength(BroadcastBanner.MessageMaxLength).IsRequired();
        builder.Property(b => b.Variant).IsRequired();
        builder.Property(b => b.TargetPlan);
        builder.Property(b => b.IsDismissable).IsRequired();
        builder.Property(b => b.StartsAt).IsRequired();
        builder.Property(b => b.ExpiresAt);
        builder.Property(b => b.IsActive).IsRequired();
        builder.Property(b => b.CreatedBy).IsRequired();
        builder.Property(b => b.CreatedAt).IsRequired();
        builder.Property(b => b.UpdatedAt).IsRequired();
    }
}

internal sealed class BannerDismissalConfiguration : IEntityTypeConfiguration<BannerDismissal>
{
    public void Configure(EntityTypeBuilder<BannerDismissal> builder)
    {
        builder.ToTable("banner_dismissals", "subscriptions");
        builder.HasKey(d => new { d.BannerId, d.UserId });
        builder.HasOne<BroadcastBanner>().WithMany().HasForeignKey(d => d.BannerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(d => d.UserId);
    }
}

internal sealed class BannerStore(PokerCoachDbContext db) : IBannerStore
{
    public async Task<IReadOnlyList<BannerView>> ListAllAsync(CancellationToken cancellationToken) =>
        await db.Set<BroadcastBanner>()
            .AsNoTracking()
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new BannerView(
                b.Id, b.Title, b.Message, b.Variant,
                b.TargetPlan, b.IsDismissable, b.StartsAt, b.ExpiresAt,
                b.IsActive, b.CreatedBy, b.CreatedAt, b.UpdatedAt))
            .ToListAsync(cancellationToken);

    public async Task<BroadcastBanner?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Set<BroadcastBanner>().FindAsync(new object?[] { id }, cancellationToken);

    public async Task SaveAsync(BroadcastBanner banner, CancellationToken cancellationToken)
    {
        if (db.Entry(banner).State == EntityState.Detached)
            db.Add(banner);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var banner = await db.Set<BroadcastBanner>().FindAsync(new object?[] { id }, cancellationToken);
        if (banner is null) return false;
        db.Remove(banner);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<BannerView>> ListActiveAsync(
        Plan userPlan,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var dismissed = db.Set<BannerDismissal>().Where(d => d.UserId == userId).Select(d => d.BannerId);

        return await db.Set<BroadcastBanner>()
            .AsNoTracking()
            .Where(b =>
                b.IsActive &&
                b.StartsAt <= now &&
                (b.ExpiresAt == null || b.ExpiresAt > now) &&
                (b.TargetPlan == null || (int)b.TargetPlan <= (int)userPlan) &&
                !dismissed.Contains(b.Id))
            .OrderBy(b => b.StartsAt)
            .Select(b => new BannerView(
                b.Id, b.Title, b.Message, b.Variant,
                b.TargetPlan, b.IsDismissable, b.StartsAt, b.ExpiresAt,
                b.IsActive, b.CreatedBy, b.CreatedAt, b.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task DismissAsync(Guid bannerId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var exists = await db.Set<BannerDismissal>()
            .AsNoTracking()
            .AnyAsync(d => d.BannerId == bannerId && d.UserId == userId, cancellationToken);

        if (exists) return;

        var dismissal = BannerDismissal.Create(bannerId, userId, now);
        db.Add(dismissal);
        await db.SaveChangesAsync(cancellationToken);
    }
}
