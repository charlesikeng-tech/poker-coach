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
        });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }
}
