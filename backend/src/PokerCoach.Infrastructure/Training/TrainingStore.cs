using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Training;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Training;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Training;

internal static class TrainingSchema
{
    public const string Name = "training";
}

/// <summary>One answer in an open-or-fold drill. Kept with the reference version it was checked against.</summary>
internal sealed class OpeningAttemptRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public TableFormat Format { get; set; }

    public StackBand Band { get; set; }

    public PokerPosition Position { get; set; }

    /// <summary>Starting hand in text form: "AKs".</summary>
    public string Hand { get; set; } = string.Empty;

    /// <summary>Stack of a push/fold drill, whose answer depends on it; null for the other bands.</summary>
    public int? PushStack { get; set; }

    /// <summary>Defence drills: the seat that shoved; null for opening drills.</summary>
    public PokerPosition? Shover { get; set; }

    /// <summary>Quiz on real hands: the hand the spot comes from. Not a foreign key: deleting a hand (or
    /// re-importing it) must not erase the player's training record.</summary>
    public Guid? SourceHandId { get; set; }

    public DrillAnswer Answer { get; set; }

    public bool Correct { get; set; }

    public int ReferenceVersion { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class OpeningAttemptConfiguration : IEntityTypeConfiguration<OpeningAttemptRecord>
{
    public void Configure(EntityTypeBuilder<OpeningAttemptRecord> builder)
    {
        builder.ToTable("opening_attempts", TrainingSchema.Name);
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Format).HasConversion<int>();
        builder.Property(a => a.Band).HasConversion<int>();
        builder.Property(a => a.Position).HasConversion<int>();
        builder.Property(a => a.Shover).HasConversion<int?>();
        builder.Property(a => a.Answer).HasConversion<int>();
        builder.Property(a => a.Hand).HasMaxLength(3).IsRequired();
        // Reads are "this user's latest attempts at a format".
        builder.HasIndex(a => new { a.UserId, a.Format, a.CreatedAt });
        // The quiz asks "which real hands did this user already fix?".
        builder.HasIndex(a => new { a.UserId, a.SourceHandId }).HasFilter("source_hand_id IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// FSRS memory state for one drill combo (user × format × band × position × hand, plus push_stack/shover
/// for drills whose answer depends on them). Created lazily on first answer; no backfill.
/// </summary>
internal sealed class DrillCardRecord
{
    public Guid UserId { get; set; }

    public TableFormat Format { get; set; }

    public StackBand Band { get; set; }

    public PokerPosition Position { get; set; }

    /// <summary>Starting hand: "AKs".</summary>
    public string Hand { get; set; } = string.Empty;

    /// <summary>Push/fold: stack in BB. Sentinel 0 when not a push drill (valid push stacks are 5–14).</summary>
    public int PushStack { get; set; }

    /// <summary>Defence: the shover as int. Sentinel -1 when not a defence drill (PokerPosition values are ≥ 0).</summary>
    public int Shover { get; set; } = NullShover;

    internal const int NullShover = -1;

    // ── FSRS state ──

    public double Stability { get; set; }

    public double Difficulty { get; set; }

    public DateTimeOffset DueAt { get; set; }

    public CardState CardState { get; set; }

    public int Reps { get; set; }

    public int Lapses { get; set; }

    public DateTimeOffset? LastReviewAt { get; set; }
}

internal sealed class DrillCardConfiguration : IEntityTypeConfiguration<DrillCardRecord>
{
    public void Configure(EntityTypeBuilder<DrillCardRecord> builder)
    {
        builder.ToTable("drill_cards", TrainingSchema.Name);
        builder.HasKey(c => new { c.UserId, c.Format, c.Band, c.Position, c.Hand, c.PushStack, c.Shover });
        builder.Property(c => c.Format).HasConversion<int>();
        builder.Property(c => c.Band).HasConversion<int>();
        builder.Property(c => c.Position).HasConversion<int>();
        builder.Property(c => c.CardState).HasConversion<int>();
        builder.Property(c => c.Hand).HasMaxLength(3).IsRequired();
        // "What's due for this user/format/band?" — the main read path.
        builder.HasIndex(c => new { c.UserId, c.Format, c.Band, c.DueAt });
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TrainingStore(PokerCoachDbContext db) : ITrainingStore
{
    public async Task RecordAsync(Guid userId, DrillAttempt attempt, int referenceVersion, CancellationToken cancellationToken)
    {
        db.Add(new OpeningAttemptRecord
        {
            Id = Guid.CreateVersion7(attempt.AnsweredAt),
            UserId = userId,
            Format = attempt.Item.Format,
            Band = attempt.Item.Band,
            Position = attempt.Item.Position,
            Hand = attempt.Item.Hand.ToString(),
            PushStack = attempt.Item.PushStack,
            Shover = attempt.Item.Shover,
            SourceHandId = attempt.SourceHandId,
            Answer = attempt.Answer,
            Correct = attempt.Correct,
            ReferenceVersion = referenceVersion,
            CreatedAt = attempt.AnsweredAt,
        });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    /// <summary>Latest answer per real hand: a hand fixed once stays fixed, a miss brings it back.</summary>
    public async Task<IReadOnlyDictionary<Guid, bool>> RealHandOutcomesAsync(Guid userId, TableFormat format, CancellationToken cancellationToken)
    {
        var rows = await db.Set<OpeningAttemptRecord>().AsNoTracking()
            .Where(a => a.UserId == userId && a.Format == format && a.SourceHandId != null)
            .Select(a => new { HandId = a.SourceHandId!.Value, a.Correct, a.CreatedAt })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(r => r.HandId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).First().Correct);
    }

    public async Task<(int Attempts, int Correct)> CountSinceAsync(Guid userId, DateTimeOffset since, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        // Every drill counts toward the weekly goal: range drills, sizing drills (ADR-0020) and c-bet drills.
        var outcomes = db.Set<OpeningAttemptRecord>().AsNoTracking()
            .Where(a => a.UserId == userId && a.CreatedAt >= since && (until == null || a.CreatedAt < until))
            .Select(a => a.Correct)
            .Concat(db.Set<SizingAttemptRecord>().AsNoTracking()
                .Where(a => a.UserId == userId && a.CreatedAt >= since && (until == null || a.CreatedAt < until))
                .Select(a => a.Correct))
            .Concat(db.Set<CbetAttemptRecord>().AsNoTracking()
                .Where(a => a.UserId == userId && a.CreatedAt >= since && (until == null || a.CreatedAt < until))
                .Select(a => a.Correct));
        var counts = await outcomes
            .GroupBy(_ => 1)
            .Select(g => new { Attempts = g.Count(), Correct = g.Count(correct => correct) })
            .SingleOrDefaultAsync(cancellationToken);
        return counts is null ? (0, 0) : (counts.Attempts, counts.Correct);
    }

    /// <summary>Attempts checked against another reference version are left out: their answer key changed.</summary>
    public async Task<IReadOnlyList<DrillAttempt>> RecentAsync(Guid userId, TableFormat format, DrillMode mode, int count, CancellationToken cancellationToken)
    {
        var defence = mode == DrillMode.Defence;
        var rows = await db.Set<OpeningAttemptRecord>().AsNoTracking()
            .Where(a => a.UserId == userId && a.Format == format && a.ReferenceVersion == ReferenceOpeningRanges.Version)
            .Where(a => (a.Shover != null) == defence)
            .OrderByDescending(a => a.CreatedAt)
            .Take(count)
            .Select(a => new { a.Band, a.Position, a.Hand, a.PushStack, a.Shover, a.Answer, a.Correct, a.CreatedAt })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => (Row: r, Hand: RangeNotation.Parse(r.Hand)))
            .Where(x => x.Hand.Count == 1)
            .Select(x => new DrillAttempt(new DrillItem(format, x.Row.Band, x.Row.Position, x.Hand.Single(), x.Row.PushStack, x.Row.Shover), x.Row.Answer, x.Row.Correct, x.Row.CreatedAt))
            .ToList();
    }

    // ── FSRS drill cards ──

    public async Task<FsrsCard?> LoadCardAsync(Guid userId, DrillItem item, CancellationToken cancellationToken)
    {
        var (hand, pushStack, shover) = ToCardKey(item);
        var r = await db.Set<DrillCardRecord>().AsNoTracking()
            .Where(c => c.UserId == userId
                && c.Format == item.Format && c.Band == item.Band
                && c.Position == item.Position && c.Hand == hand
                && c.PushStack == pushStack && c.Shover == shover)
            .SingleOrDefaultAsync(cancellationToken);

        return r is null
            ? null
            : new FsrsCard(r.CardState, r.Stability, r.Difficulty, r.DueAt, r.Reps, r.Lapses, r.LastReviewAt);
    }

    public async Task SaveCardAsync(Guid userId, DrillItem item, FsrsCard card, CancellationToken cancellationToken)
    {
        var (hand, pushStack, shover) = ToCardKey(item);
        var r = await db.Set<DrillCardRecord>()
            .Where(c => c.UserId == userId
                && c.Format == item.Format && c.Band == item.Band
                && c.Position == item.Position && c.Hand == hand
                && c.PushStack == pushStack && c.Shover == shover)
            .SingleOrDefaultAsync(cancellationToken);

        if (r is null)
        {
            r = new DrillCardRecord
            {
                UserId = userId,
                Format = item.Format,
                Band = item.Band,
                Position = item.Position,
                Hand = hand,
                PushStack = pushStack,
                Shover = shover,
            };
            db.Add(r);
        }

        r.Stability = card.Stability;
        r.Difficulty = card.Difficulty;
        r.DueAt = card.DueAt;
        r.CardState = card.State;
        r.Reps = card.Reps;
        r.Lapses = card.Lapses;
        r.LastReviewAt = card.LastReviewAt;

        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task<IReadOnlyList<DrillItem>> DueCardsAsync(Guid userId, TableFormat format, StackBand band, DrillMode mode, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var defence = mode == DrillMode.Defence;
        var rows = await db.Set<DrillCardRecord>().AsNoTracking()
            .Where(c => c.UserId == userId && c.Format == format && c.Band == band
                && c.DueAt <= now
                && (c.Shover != DrillCardRecord.NullShover) == defence)
            .OrderBy(c => c.DueAt) // Most overdue first.
            .Take(limit)
            .Select(c => new { c.Band, c.Position, c.Hand, c.PushStack, c.Shover })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => (Row: r, Hand: RangeNotation.Parse(r.Hand)))
            .Where(x => x.Hand.Count == 1)
            .Select(x => new DrillItem(format, x.Row.Band, x.Row.Position, x.Hand.Single(),
                x.Row.PushStack == 0 ? null : x.Row.PushStack,
                x.Row.Shover == DrillCardRecord.NullShover ? null : (PokerPosition)x.Row.Shover))
            .ToList();
    }

    public async Task<DrillCardStats> CardStatsAsync(Guid userId, TableFormat format, DrillMode mode, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var defence = mode == DrillMode.Defence;
        var cards = db.Set<DrillCardRecord>().AsNoTracking()
            .Where(c => c.UserId == userId && c.Format == format
                && (c.Shover != DrillCardRecord.NullShover) == defence);

        var total = await cards.CountAsync(cancellationToken);
        if (total == 0)
        {
            return new DrillCardStats(0, 0, 0);
        }

        var due = await cards.CountAsync(c => c.DueAt <= now, cancellationToken);
        var learned = await cards.CountAsync(c => c.CardState == CardState.Review, cancellationToken);
        return new DrillCardStats(due, learned, total);
    }

    private static (string Hand, int PushStack, int Shover) ToCardKey(DrillItem item) =>
        (item.Hand.ToString(), item.PushStack ?? 0, item.Shover is { } s ? (int)s : DrillCardRecord.NullShover);
}
