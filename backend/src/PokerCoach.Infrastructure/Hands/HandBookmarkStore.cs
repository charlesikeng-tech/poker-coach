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

    public string? Tags { get; set; }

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
        builder.Property(b => b.Tags).HasMaxLength(200);
        builder.HasIndex(b => new { b.UserId, b.HandId }).IsUnique();
        builder.HasIndex(b => new { b.UserId, b.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HandRecord>().WithMany().HasForeignKey(b => b.HandId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed record BookmarkRaw(
    Guid HandId,
    string? Note,
    string? Tags,
    DateTimeOffset CreatedAt,
    DateTimeOffset HandStartedAt,
    string? TournamentName,
    string? HeroCards,
    long SmallBlind,
    long BigBlind,
    int MaxSeats);

internal sealed class HandBookmarkStore(PokerCoachDbContext db) : IHandBookmarkStore
{
    public Task<bool> ExistsAsync(Guid userId, Guid handId, CancellationToken cancellationToken) =>
        db.Set<HandBookmarkRecord>().AnyAsync(b => b.UserId == userId && b.HandId == handId, cancellationToken);

    public async Task AddAsync(Guid userId, Guid handId, string? note, string[]? tags, CancellationToken cancellationToken)
    {
        db.Add(new HandBookmarkRecord
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            HandId = handId,
            Note = note?.Trim(),
            Tags = tags != null && tags.Length > 0 ? string.Join(",", tags) : null,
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

    public async Task UpdateTagsAsync(Guid userId, Guid handId, string[]? tags, CancellationToken cancellationToken)
    {
        var tagsValue = tags != null && tags.Length > 0 ? string.Join(",", tags) : null;
        await db.Set<HandBookmarkRecord>()
            .Where(b => b.UserId == userId && b.HandId == handId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Tags, tagsValue), cancellationToken);
    }

    public async Task<IReadOnlyList<HandBookmarkSummary>> ListAsync(
        Guid userId,
        int page,
        int pageSize,
        string? tag,
        CancellationToken cancellationToken)
    {
        var query = from bm in db.Set<HandBookmarkRecord>().AsNoTracking()
                    join h in db.Set<HandRecord>().AsNoTracking() on bm.HandId equals h.Id
                    from t in db.Set<TournamentRecord>().Where(t => t.Id == h.TournamentId).DefaultIfEmpty()
                    where bm.UserId == userId
                    orderby bm.CreatedAt descending
                    select new BookmarkRaw(
                        bm.HandId,
                        bm.Note,
                        bm.Tags,
                        bm.CreatedAt,
                        h.StartedAt,
                        t != null ? t.Name : null,
                        h.HeroCards,
                        h.SmallBlind,
                        h.BigBlind,
                        h.MaxSeats);

        if (tag != null)
            query = query.Where(r => r.Tags != null && r.Tags.Contains(tag));

        var raws = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return raws.Select(r => new HandBookmarkSummary(
            r.HandId,
            r.Note,
            r.Tags != null ? r.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries) : null,
            r.CreatedAt,
            r.HandStartedAt,
            r.TournamentName,
            r.HeroCards,
            r.SmallBlind,
            r.BigBlind,
            r.MaxSeats)).ToList();
    }

    public Task<int> CountAsync(Guid userId, string? tag, CancellationToken cancellationToken)
    {
        var query = db.Set<HandBookmarkRecord>().Where(b => b.UserId == userId);
        if (tag != null)
            query = query.Where(b => b.Tags != null && b.Tags.Contains(tag));
        return query.CountAsync(cancellationToken);
    }
}
