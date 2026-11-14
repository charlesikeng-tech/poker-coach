using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Training;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Training;

/// <summary>
/// One answer in a c-bet drill. Its own table: the spot is a texture/position pair, not a hand/seat like opening drills.
/// </summary>
internal sealed class CbetAttemptRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public TableFormat Format { get; set; }

    public BoardTexture Texture { get; set; }

    public bool IsInPosition { get; set; }

    public CbetDecision Answer { get; set; }

    public bool Correct { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Quiz on real hands: the hand this attempt judges; null for random drill spots.</summary>
    public Guid? SourceHandId { get; set; }
}

internal sealed class CbetAttemptConfiguration : IEntityTypeConfiguration<CbetAttemptRecord>
{
    public void Configure(EntityTypeBuilder<CbetAttemptRecord> builder)
    {
        builder.ToTable("cbet_attempts", TrainingSchema.Name);
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Format).HasConversion<int>();
        builder.Property(a => a.Texture).HasConversion<int>();
        builder.Property(a => a.Answer).HasConversion<int>();
        // "This user's c-bet attempts since date X" — the weekly progress count.
        builder.HasIndex(a => new { a.UserId, a.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CbetTrainingStore(PokerCoachDbContext db) : ICbetTrainingStore
{
    public async Task RecordAsync(Guid userId, CbetAttempt attempt, CancellationToken cancellationToken)
    {
        db.Add(new CbetAttemptRecord
        {
            Id = Guid.CreateVersion7(attempt.AnsweredAt),
            UserId = userId,
            Format = attempt.Format,
            Texture = attempt.Texture,
            IsInPosition = attempt.IsInPosition,
            Answer = attempt.Answer,
            Correct = attempt.Correct,
            CreatedAt = attempt.AnsweredAt,
            SourceHandId = attempt.SourceHandId,
        });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task<IReadOnlyDictionary<Guid, bool>> RealHandOutcomesAsync(Guid userId, TableFormat format, CancellationToken cancellationToken)
    {
        // Latest attempt per source hand: right means the player fixed it.
        return await db.Set<CbetAttemptRecord>()
            .Where(a => a.UserId == userId && a.Format == format && a.SourceHandId != null)
            .GroupBy(a => a.SourceHandId!.Value)
            .Select(g => new { HandId = g.Key, Correct = g.OrderByDescending(a => a.CreatedAt).First().Correct })
            .ToDictionaryAsync(x => x.HandId, x => x.Correct, cancellationToken);
    }
}
