using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Domain.Identity;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Hud;

/// <summary>
/// Opponent stats collected by the HUD sidecar, stored separately from import-derived stats.
/// Counters are cumulative totals (snapshot replacement on sync), not additive deltas.
/// </summary>
internal sealed class HudOpponentStatsRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string OpponentName { get; set; } = string.Empty;

    /// <summary>Room where the opponent was observed; "unknown" for legacy rows.</summary>
    public string Room { get; set; } = "unknown";

    public int Hands { get; set; }

    public int Vpip { get; set; }

    public int Pfr { get; set; }

    public int RfiOpportunity { get; set; }

    public int Rfi { get; set; }

    public int StealOpportunity { get; set; }

    public int Steal { get; set; }

    public int ThreeBetOpportunity { get; set; }

    public int ThreeBet { get; set; }

    public int FoldToThreeBetOpportunity { get; set; }

    public int FoldToThreeBet { get; set; }

    public int SawFlop { get; set; }

    public int CbetFlopOpportunity { get; set; }

    public int CbetFlop { get; set; }

    public int FoldToCbetFlopOpportunity { get; set; }

    public int FoldToCbetFlop { get; set; }

    public int WentToShowdown { get; set; }

    public int WonAtShowdown { get; set; }

    public int PostflopAggressive { get; set; }

    public int PostflopDecisions { get; set; }

    public int SqueezeOpportunity { get; set; }

    public int Squeeze { get; set; }

    public int CbetTurnOpportunity { get; set; }

    public int CbetTurn { get; set; }

    public int FoldToCbetTurnOpportunity { get; set; }

    public int FoldToCbetTurn { get; set; }

    public int CheckRaiseFlopOpportunity { get; set; }

    public int CheckRaiseFlop { get; set; }

    public int DonkBetFlopOpportunity { get; set; }

    public int DonkBetFlop { get; set; }

    public int ProbeBetTurnOpportunity { get; set; }

    public int ProbeBetTurn { get; set; }

    /// <summary>MaxSeats of the format where this opponent has been seen the most. Null for legacy rows.</summary>
    public int? PredominantMaxSeats { get; set; }

    public DateTimeOffset SyncedAt { get; set; }
}

internal sealed class HudOpponentStatsConfiguration : IEntityTypeConfiguration<HudOpponentStatsRecord>
{
    public void Configure(EntityTypeBuilder<HudOpponentStatsRecord> builder)
    {
        builder.ToTable("hud_opponent_stats", PokerSchema.Name);
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.OpponentName).HasMaxLength(100).IsRequired();
        builder.Property(h => h.Room).HasMaxLength(50).HasDefaultValue("unknown").IsRequired();
        builder.HasIndex(h => new { h.UserId, h.OpponentName, h.Room })
            .IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(h => h.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
