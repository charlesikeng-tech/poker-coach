using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Leaks;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Leaks;

internal static class LeaksSchema
{
    public const string Name = "leaks";
}

internal sealed class ReferenceOverrideConfiguration : IEntityTypeConfiguration<ReferenceOverride>
{
    public void Configure(EntityTypeBuilder<ReferenceOverride> builder)
    {
        builder.ToTable("reference_overrides", LeaksSchema.Name);
        builder.HasKey(o => new { o.UserId, o.Stat, o.Position, o.GameType, o.Format });
        builder.Property(o => o.Stat).HasConversion<string>().HasMaxLength(30);
        builder.Property(o => o.Position).HasConversion<string?>().HasMaxLength(20);
        builder.Property(o => o.GameType).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Format).HasConversion<string?>().HasMaxLength(20);
        builder.Property(o => o.MinRate).HasPrecision(5, 4);
        builder.Property(o => o.MaxRate).HasPrecision(5, 4);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <remarks>
/// Each method creates its own <see cref="PokerCoachDbContext"/> from the factory so that callers
/// can run queries in parallel (e.g. <c>PhaseStrategyService.MeasureAsync</c>) without violating
/// EF Core's single-thread-per-context rule.
/// </remarks>
internal sealed class ReferenceOverrideStore(IDbContextFactory<PokerCoachDbContext> factory) : IReferenceOverrideStore
{
    public async Task<IReadOnlyList<ReferenceOverride>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Set<ReferenceOverride>()
            .Where(o => o.UserId == userId)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReferenceOverride>> ListAsync(Guid userId, GameType gameType, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Set<ReferenceOverride>()
            .Where(o => o.UserId == userId && o.GameType == gameType)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public async Task SaveAsync(ReferenceOverride entry, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var existing = await db.Set<ReferenceOverride>()
            .FirstOrDefaultAsync(o => o.UserId == entry.UserId && o.Stat == entry.Stat && o.Position == entry.Position && o.GameType == entry.GameType && o.Format == entry.Format, cancellationToken);

        if (existing is not null)
        {
            existing.MinRate = entry.MinRate;
            existing.MaxRate = entry.MaxRate;
        }
        else
        {
            db.Add(entry);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid userId, LeakStat stat, PokerPosition? position, GameType gameType, TableFormat? format, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Set<ReferenceOverride>()
            .Where(o => o.UserId == userId && o.Stat == stat && o.Position == position && o.GameType == gameType && o.Format == format)
            .ExecuteDeleteAsync(cancellationToken) > 0;
    }

    public async Task<int> DeleteAllAsync(Guid userId, GameType gameType, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Set<ReferenceOverride>()
            .Where(o => o.UserId == userId && o.GameType == gameType)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
