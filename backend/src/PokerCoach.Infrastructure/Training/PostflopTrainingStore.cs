using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Training;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Training;

internal sealed class PostflopAttemptRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public TableFormat Format { get; set; }

    public PostflopStreet Street { get; set; }

    public BoardTexture FlopTexture { get; set; }

    public TurnCardEffect TurnEffect { get; set; }

    public bool IsInPosition { get; set; }

    public BarrelDecision Answer { get; set; }

    public bool Correct { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Quiz on real hands: the hand this attempt judges; null for random drill spots.</summary>
    public Guid? SourceHandId { get; set; }
}

internal sealed class PostflopAttemptConfiguration : IEntityTypeConfiguration<PostflopAttemptRecord>
{
    public void Configure(EntityTypeBuilder<PostflopAttemptRecord> builder)
    {
        builder.ToTable("postflop_attempts", TrainingSchema.Name);
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Format).HasConversion<int>();
        builder.Property(a => a.Street).HasConversion<int>();
        builder.Property(a => a.FlopTexture).HasConversion<int>();
        builder.Property(a => a.TurnEffect).HasConversion<int>();
        builder.Property(a => a.Answer).HasConversion<int>();
        builder.HasIndex(a => new { a.UserId, a.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PostflopTrainingStore(PokerCoachDbContext db) : IPostflopTrainingStore
{
    public async Task RecordAsync(Guid userId, PostflopAttempt attempt, CancellationToken cancellationToken)
    {
        db.Add(new PostflopAttemptRecord
        {
            Id = Guid.CreateVersion7(attempt.AnsweredAt),
            UserId = userId,
            Format = attempt.Format,
            Street = attempt.Street,
            FlopTexture = attempt.FlopTexture,
            TurnEffect = attempt.TurnEffect,
            IsInPosition = attempt.IsInPosition,
            Answer = attempt.Answer,
            Correct = attempt.Correct,
            CreatedAt = attempt.AnsweredAt,
            SourceHandId = attempt.SourceHandId,
        });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task<PostflopDrillProgress> GetProgressAsync(Guid userId, TableFormat format, CancellationToken cancellationToken)
    {
        var attempts = await db.Set<PostflopAttemptRecord>()
            .Where(a => a.UserId == userId && a.Format == format)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => a.Correct)
            .Take(500)
            .ToListAsync(cancellationToken);

        if (attempts.Count == 0)
        {
            return new PostflopDrillProgress(0, 0, 0);
        }

        var correct = attempts.Count(c => c);
        var streak = 0;
        foreach (var c in attempts)
        {
            if (c) streak++;
            else break;
        }

        return new PostflopDrillProgress(attempts.Count, correct, streak);
    }

    public async Task<IReadOnlyDictionary<Guid, bool>> RealHandOutcomesAsync(Guid userId, TableFormat format, CancellationToken cancellationToken)
    {
        return await db.Set<PostflopAttemptRecord>()
            .Where(a => a.UserId == userId && a.Format == format && a.SourceHandId != null)
            .GroupBy(a => a.SourceHandId!.Value)
            .Select(g => new { HandId = g.Key, Correct = g.OrderByDescending(a => a.CreatedAt).First().Correct })
            .ToDictionaryAsync(x => x.HandId, x => x.Correct, cancellationToken);
    }
}
