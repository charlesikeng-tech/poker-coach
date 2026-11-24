using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Hands;
using PokerCoach.Domain.Identity;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Hands;

internal sealed class HandBookmarkRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid HandId { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class HandBookmarkConfiguration : IEntityTypeConfiguration<HandBookmarkRecord>
{
    public void Configure(EntityTypeBuilder<HandBookmarkRecord> builder)
    {
        builder.ToTable("hand_bookmarks", PokerSchema.Name);
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Note).HasMaxLength(500);
        builder.HasIndex(b => new { b.UserId, b.HandId }).IsUnique();
        builder.HasIndex(b => new { b.UserId, b.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HandRecord>().WithMany().HasForeignKey(b => b.HandId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class HandBookmarkStore(PokerCoachDbContext db) : IHandBookmarkStore
{
    public Task<bool> ExistsAsync(Guid userId, Guid handId, CancellationToken cancellationToken) =>
        db.Set<HandBookmarkRecord>().AnyAsync(b => b.UserId == userId && b.HandId == handId, cancellationToken);

    public async Task AddAsync(Guid userId, Guid handId, string? note, CancellationToken cancellationToken)
    {
        db.Add(new HandBookmarkRecord
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            HandId = handId,
            Note = note?.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(Guid userId, Guid handId, CancellationToken cancellationToken)
    {
        await db.Set<HandBookmarkRecord>()
            .Where(b => b.UserId == userId && b.HandId == handId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task UpdateNoteAsync(Guid userId, Guid handId, string? note, CancellationToken cancellationToken)
    {
        await db.Set<HandBookmarkRecord>()
            .Where(b => b.UserId == userId && b.HandId == handId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Note, note == null ? null : note.Trim()), cancellationToken);
    }

    public async Task<IReadOnlyList<HandBookmarkSummary>> ListAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        await (from bm in db.Set<HandBookmarkRecord>().AsNoTracking()
               join h in db.Set<HandRecord>().AsNoTracking() on bm.HandId equals h.Id
               from t in db.Set<TournamentRecord>().Where(t => t.Id == h.TournamentId).DefaultIfEmpty()
               where bm.UserId == userId
               orderby bm.CreatedAt descending
               select new HandBookmarkSummary(
                   bm.HandId,
                   bm.Note,
                   bm.CreatedAt,
                   h.StartedAt,
                   t != null ? t.Name : null,
                   h.HeroCards,
                   h.SmallBlind,
                   h.BigBlind,
                   h.MaxSeats))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

    public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Set<HandBookmarkRecord>().CountAsync(b => b.UserId == userId, cancellationToken);
}
