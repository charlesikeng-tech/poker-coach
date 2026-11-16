using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Subscriptions;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Billing;

internal sealed class FeatureFlagConfiguration : IEntityTypeConfiguration<FeatureFlag>
{
    public void Configure(EntityTypeBuilder<FeatureFlag> builder)
    {
        builder.ToTable("feature_flags", "subscriptions");
        builder.HasKey(f => f.Name);
        builder.Property(f => f.Name).HasMaxLength(FeatureFlag.NameMaxLength).IsRequired();
        builder.Property(f => f.Description).HasMaxLength(FeatureFlag.DescriptionMaxLength).IsRequired();
    }
}

internal sealed class FeatureFlagOverrideConfiguration : IEntityTypeConfiguration<FeatureFlagOverride>
{
    public void Configure(EntityTypeBuilder<FeatureFlagOverride> builder)
    {
        builder.ToTable("feature_flag_overrides", "subscriptions");
        builder.HasKey(o => new { o.FlagName, o.UserId });
        builder.Property(o => o.FlagName).HasMaxLength(FeatureFlag.NameMaxLength).IsRequired();
        builder.HasOne<FeatureFlag>().WithMany().HasForeignKey(o => o.FlagName).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(o => o.UserId);
    }
}

internal sealed class FeatureFlagStore(PokerCoachDbContext db) : IFeatureFlagStore
{
    public async Task<IReadOnlyList<FeatureFlagView>> ListAsync(CancellationToken cancellationToken) =>
        await (from f in db.Set<FeatureFlag>().AsNoTracking()
               let count = db.Set<FeatureFlagOverride>().Count(o => o.FlagName == f.Name)
               orderby f.Name
               select new FeatureFlagView(f.Name, f.EnabledGlobally, f.Description, f.UpdatedAt, count))
            .ToListAsync(cancellationToken);

    public async Task<FeatureFlag?> FindAsync(string name, CancellationToken cancellationToken) =>
        await db.Set<FeatureFlag>().FindAsync(new object?[] { name }, cancellationToken);

    public async Task SaveAsync(FeatureFlag flag, CancellationToken cancellationToken)
    {
        if (db.Entry(flag).State == EntityState.Detached)
            db.Add(flag);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(string name, CancellationToken cancellationToken)
    {
        var flag = await db.Set<FeatureFlag>().FindAsync(new object?[] { name }, cancellationToken);
        if (flag is null) return false;
        db.Remove(flag);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<FeatureFlagOverrideView>> ListOverridesAsync(
        string flagName,
        CancellationToken cancellationToken) =>
        await (from o in db.Set<FeatureFlagOverride>().AsNoTracking()
               where o.FlagName == flagName
               join user in db.Set<User>() on o.UserId equals user.Id into users
               from user in users.DefaultIfEmpty()
               orderby o.SetAt descending
               select new FeatureFlagOverrideView(o.FlagName, o.UserId, user != null ? user.Email : null, o.Enabled, o.SetAt))
            .ToListAsync(cancellationToken);

    public async Task<FeatureFlagOverride?> FindOverrideAsync(string flagName, Guid userId, CancellationToken cancellationToken) =>
        await db.Set<FeatureFlagOverride>().FindAsync(new object?[] { flagName, userId }, cancellationToken);

    public async Task SaveOverrideAsync(FeatureFlagOverride over, CancellationToken cancellationToken)
    {
        if (db.Entry(over).State == EntityState.Detached)
            db.Add(over);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteOverrideAsync(string flagName, Guid userId, CancellationToken cancellationToken)
    {
        var over = await db.Set<FeatureFlagOverride>()
            .FindAsync(new object?[] { flagName, userId }, cancellationToken);
        if (over is null) return false;
        db.Remove(over);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> IsEnabledAsync(string flagName, Guid userId, CancellationToken cancellationToken)
    {
        var overrideEnabled = await db.Set<FeatureFlagOverride>()
            .AsNoTracking()
            .Where(o => o.FlagName == flagName && o.UserId == userId)
            .Select(o => (bool?)o.Enabled)
            .FirstOrDefaultAsync(cancellationToken);

        if (overrideEnabled is { } value) return value;

        var globalEnabled = await db.Set<FeatureFlag>()
            .AsNoTracking()
            .Where(f => f.Name == flagName)
            .Select(f => (bool?)f.EnabledGlobally)
            .FirstOrDefaultAsync(cancellationToken);

        return globalEnabled ?? false;
    }
}
