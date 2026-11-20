using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Domain.Identity;

namespace PokerCoach.Infrastructure.Coaching;

internal static class CoachingSchema
{
    public const string Name = "coaching";
}

/// <summary>A generated explanation, reused while its fingerprint (leak, rate, references, language) holds.</summary>
internal sealed class LeakExplanationRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string Fingerprint { get; set; } = string.Empty;

    public string Language { get; set; } = string.Empty;

    /// <summary>The explanation and the example hand labels, as JSON.</summary>
    public string Payload { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A generated report (debrief, weekly review): the latest one per user, kind, subject and language.</summary>
internal sealed class CoachingReportRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string Kind { get; set; } = string.Empty;

    /// <summary>What it is about: a tournament id, a week's Monday (ISO date).</summary>
    public string Subject { get; set; } = string.Empty;

    public string Language { get; set; } = string.Empty;

    public string Fingerprint { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

internal enum AiUsageStatus
{
    /// <summary>Checked and reserved; the provider call is in flight (or was abandoned, see ADR-0017).</summary>
    Reserved,

    /// <summary>The call succeeded: real cost recorded, credits charged.</summary>
    Billed,

    /// <summary>The call failed: what the provider billed is recorded (the reserved ceiling when unknown), no credits.</summary>
    Failed,
}

/// <summary>One model call, from its reservation to its settlement: the ledger behind credits, limits and the budget.</summary>
internal sealed class ModelUsageRecord
{
    public Guid Id { get; set; }

    /// <summary>Null once the user is deleted: spend must still count in the month's budget.</summary>
    public Guid? UserId { get; set; }

    public string Purpose { get; set; } = string.Empty;

    public AiUsageStatus Status { get; set; }

    /// <summary>Credits charged: the task's price while reserved or billed, zero once failed.</summary>
    public int Credits { get; set; }

    /// <summary>Worst-case cost reserved before the call; counted in the budget until settled.</summary>
    public decimal ReservedCostUsd { get; set; }

    /// <summary>Empty while reserved.</summary>
    public string Model { get; set; } = string.Empty;

    public int InputTokens { get; set; }

    public int OutputTokens { get; set; }

    public int CacheWriteTokens { get; set; }

    public int CacheReadTokens { get; set; }

    /// <summary>Real cost once settled; the reserved ceiling when the provider's billing is unknown.</summary>
    public decimal CostUsd { get; set; }

    /// <summary>False when the call failed without the provider saying what it billed.</summary>
    public bool UsageKnown { get; set; }

    /// <summary>Purchased credits consumed by this reservation; refunded on failure.</summary>
    public int PurchasedCreditsReserved { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? SettledAt { get; set; }
}

/// <summary>Current purchased credits balance per user. Decremented on reservation, refunded on failure, incremented on purchase.</summary>
internal sealed class UserCreditBalanceRecord
{
    public Guid UserId { get; set; }

    public int Balance { get; set; }
}

/// <summary>One-time credit purchase, keyed by Stripe event ID for idempotency.</summary>
internal sealed class CreditPurchaseRecord
{
    public string StripeEventId { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    public int Credits { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A fact extracted from a coaching interaction, stored for future context injection.</summary>
internal sealed class CoachingMemoryRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>The extracted fact (1–2 sentences).</summary>
    public string Fact { get; set; } = string.Empty;

    /// <summary>Which coaching interaction produced it (e.g. "coaching-qa").</summary>
    public string SourceKind { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class CoachingMemoryConfiguration : IEntityTypeConfiguration<CoachingMemoryRecord>
{
    public void Configure(EntityTypeBuilder<CoachingMemoryRecord> builder)
    {
        builder.ToTable("memories", CoachingSchema.Name);
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Fact).HasMaxLength(512).IsRequired();
        builder.Property(m => m.SourceKind).HasMaxLength(32).IsRequired();
        builder.HasIndex(m => new { m.UserId, m.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LeakExplanationConfiguration : IEntityTypeConfiguration<LeakExplanationRecord>
{
    public void Configure(EntityTypeBuilder<LeakExplanationRecord> builder)
    {
        builder.ToTable("leak_explanations", CoachingSchema.Name);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Fingerprint).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(e => e.Language).HasMaxLength(8).IsRequired();
        builder.Property(e => e.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.Model).HasMaxLength(64).IsRequired();
        builder.HasIndex(e => new { e.UserId, e.Fingerprint }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CoachingReportConfiguration : IEntityTypeConfiguration<CoachingReportRecord>
{
    public void Configure(EntityTypeBuilder<CoachingReportRecord> builder)
    {
        builder.ToTable("reports", CoachingSchema.Name);
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasMaxLength(32).IsRequired();
        builder.Property(r => r.Subject).HasMaxLength(64).IsRequired();
        builder.Property(r => r.Language).HasMaxLength(8).IsRequired();
        builder.Property(r => r.Fingerprint).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(r => r.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(r => r.Model).HasMaxLength(64).IsRequired();

        // One report per subject and language: generating again replaces it (upsert on this key).
        builder.HasIndex(r => new { r.UserId, r.Kind, r.Subject, r.Language }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ModelUsageConfiguration : IEntityTypeConfiguration<ModelUsageRecord>
{
    public void Configure(EntityTypeBuilder<ModelUsageRecord> builder)
    {
        builder.ToTable("model_usage", CoachingSchema.Name);
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Purpose).HasMaxLength(32).IsRequired();
        builder.Property(u => u.Model).HasMaxLength(64).IsRequired();
        builder.Property(u => u.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(u => u.CostUsd).HasPrecision(12, 6);
        builder.Property(u => u.ReservedCostUsd).HasPrecision(12, 6);
        builder.HasIndex(u => u.CreatedAt);
        builder.HasIndex(u => new { u.UserId, u.Purpose, u.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(u => u.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class UserCreditBalanceConfiguration : IEntityTypeConfiguration<UserCreditBalanceRecord>
{
    public void Configure(EntityTypeBuilder<UserCreditBalanceRecord> builder)
    {
        builder.ToTable("user_credit_balances", CoachingSchema.Name);
        builder.HasKey(b => b.UserId);
        builder.Property(b => b.UserId).ValueGeneratedNever();
        builder.HasOne<User>().WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CreditPurchaseConfiguration : IEntityTypeConfiguration<CreditPurchaseRecord>
{
    public void Configure(EntityTypeBuilder<CreditPurchaseRecord> builder)
    {
        builder.ToTable("credit_purchases", CoachingSchema.Name);
        builder.HasKey(p => p.StripeEventId);
        builder.Property(p => p.StripeEventId).HasMaxLength(64);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
