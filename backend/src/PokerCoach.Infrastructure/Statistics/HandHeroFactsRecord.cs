using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Statistics;

/// <summary>
/// The hero's facts for one hand (<see cref="HeroHandFacts"/>), one row per hand. Derived data: it can be
/// dropped and recomputed from <c>poker.hands.details</c> at any time (ADR-0006).
/// </summary>
internal sealed class HandHeroFactsRecord
{
    public Guid HandId { get; set; }

    public Guid PokerAccountId { get; set; }

    public int FactsVersion { get; set; }

    public GameType GameType { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public int MaxSeats { get; set; }

    public string? HeroCards { get; set; }

    public Guid? TournamentId { get; set; }

    public long BigBlind { get; set; }

    public int Level { get; set; }

    public PokerPosition? Position { get; set; }

    public int PlayersDealt { get; set; }

    public decimal StackInBigBlinds { get; set; }

    public bool HadPreflopDecision { get; set; }

    public bool Vpip { get; set; }

    public bool Pfr { get; set; }

    public bool RfiOpportunity { get; set; }

    public bool Rfi { get; set; }

    public bool Limp { get; set; }

    public bool StealOpportunity { get; set; }

    public bool Steal { get; set; }

    public bool ThreeBetOpportunity { get; set; }

    public bool ThreeBet { get; set; }

    public bool FoldToThreeBetOpportunity { get; set; }

    public bool FoldToThreeBet { get; set; }

    public bool SawFlop { get; set; }

    public bool CbetFlopOpportunity { get; set; }

    public bool CbetFlop { get; set; }

    public bool WentToShowdown { get; set; }

    public bool WonAtShowdown { get; set; }

    public long NetChips { get; set; }

    public decimal NetBigBlinds { get; set; }

    public decimal? AllInEquity { get; set; }

    public decimal? AllInExpectedNetChips { get; set; }

    public bool FoldToCbetFlopOpportunity { get; set; }

    public bool FoldToCbetFlop { get; set; }

    public bool RaiseCbetFlop { get; set; }

    public bool CbetTurnOpportunity { get; set; }

    public bool CbetTurn { get; set; }

    public bool CheckRaiseFlopOpportunity { get; set; }

    public bool CheckRaiseFlop { get; set; }

    public bool WonWhenSawFlop { get; set; }

    public int PostflopAggressive { get; set; }

    public int PostflopDecisions { get; set; }

    public PokerPosition? FacingOpenFrom { get; set; }

    public bool FacingOpenCall { get; set; }

    public bool FacingOpenThreeBet { get; set; }

    public decimal? OpenToBigBlinds { get; set; }

    public bool OpenAllIn { get; set; }

    public decimal? FacingOpenToBigBlinds { get; set; }

    public decimal? FacingOpenEffectiveStack { get; set; }

    public decimal? ThreeBetToBigBlinds { get; set; }

    public bool ThreeBetAllIn { get; set; }

    public bool FoldToCbetTurnOpportunity { get; set; }

    public bool FoldToCbetTurn { get; set; }

    public bool DonkBetFlopOpportunity { get; set; }

    public bool DonkBetFlop { get; set; }

    public bool ProbeBetTurnOpportunity { get; set; }

    public bool ProbeBetTurn { get; set; }

    public PokerPosition? FacingThreeBetFrom { get; set; }

    public bool CallThreeBet { get; set; }

    public bool FourBet { get; set; }

    public bool SqueezeOpportunity { get; set; }

    public bool Squeeze { get; set; }

    public decimal? CbetFlopPotFraction { get; set; }

    public decimal? CbetTurnPotFraction { get; set; }

    public bool CbetRiverOpportunity { get; set; }

    public bool CbetRiver { get; set; }

    public bool FoldToCbetRiverOpportunity { get; set; }

    public bool FoldToCbetRiver { get; set; }

    public decimal? CbetRiverPotFraction { get; set; }

    public void Apply(HeroHandFacts facts, int version)
    {
        FactsVersion = version;
        Position = facts.Position;
        PlayersDealt = facts.PlayersDealt;
        StackInBigBlinds = facts.StackInBigBlinds;
        HadPreflopDecision = facts.HadPreflopDecision;
        Vpip = facts.Vpip;
        Pfr = facts.Pfr;
        RfiOpportunity = facts.RfiOpportunity;
        Rfi = facts.Rfi;
        Limp = facts.Limp;
        StealOpportunity = facts.StealOpportunity;
        Steal = facts.Steal;
        ThreeBetOpportunity = facts.ThreeBetOpportunity;
        ThreeBet = facts.ThreeBet;
        FoldToThreeBetOpportunity = facts.FoldToThreeBetOpportunity;
        FoldToThreeBet = facts.FoldToThreeBet;
        SawFlop = facts.SawFlop;
        CbetFlopOpportunity = facts.CbetFlopOpportunity;
        CbetFlop = facts.CbetFlop;
        WentToShowdown = facts.WentToShowdown;
        WonAtShowdown = facts.WonAtShowdown;
        NetChips = facts.NetChips;
        NetBigBlinds = facts.NetBigBlinds;
        AllInEquity = facts.AllInEquity;
        AllInExpectedNetChips = facts.AllInExpectedNetChips;
        FoldToCbetFlopOpportunity = facts.FoldToCbetFlopOpportunity;
        FoldToCbetFlop = facts.FoldToCbetFlop;
        RaiseCbetFlop = facts.RaiseCbetFlop;
        CbetTurnOpportunity = facts.CbetTurnOpportunity;
        CbetTurn = facts.CbetTurn;
        CheckRaiseFlopOpportunity = facts.CheckRaiseFlopOpportunity;
        CheckRaiseFlop = facts.CheckRaiseFlop;
        WonWhenSawFlop = facts.WonWhenSawFlop;
        PostflopAggressive = facts.PostflopAggressive;
        PostflopDecisions = facts.PostflopDecisions;
        FacingOpenFrom = facts.FacingOpenFrom;
        FacingOpenCall = facts.FacingOpenCall;
        FacingOpenThreeBet = facts.FacingOpenThreeBet;
        OpenToBigBlinds = facts.OpenToBigBlinds;
        OpenAllIn = facts.OpenAllIn;
        FacingOpenToBigBlinds = facts.FacingOpenToBigBlinds;
        FacingOpenEffectiveStack = facts.FacingOpenEffectiveStack;
        ThreeBetToBigBlinds = facts.ThreeBetToBigBlinds;
        ThreeBetAllIn = facts.ThreeBetAllIn;
        FoldToCbetTurnOpportunity = facts.FoldToCbetTurnOpportunity;
        FoldToCbetTurn = facts.FoldToCbetTurn;
        DonkBetFlopOpportunity = facts.DonkBetFlopOpportunity;
        DonkBetFlop = facts.DonkBetFlop;
        ProbeBetTurnOpportunity = facts.ProbeBetTurnOpportunity;
        ProbeBetTurn = facts.ProbeBetTurn;
        FacingThreeBetFrom = facts.FacingThreeBetFrom;
        CallThreeBet = facts.CallThreeBet;
        FourBet = facts.FourBet;
        SqueezeOpportunity = facts.SqueezeOpportunity;
        Squeeze = facts.Squeeze;
        CbetFlopPotFraction = facts.CbetFlopPotFraction;
        CbetTurnPotFraction = facts.CbetTurnPotFraction;
        CbetRiverOpportunity = facts.CbetRiverOpportunity;
        CbetRiver = facts.CbetRiver;
        FoldToCbetRiverOpportunity = facts.FoldToCbetRiverOpportunity;
        FoldToCbetRiver = facts.FoldToCbetRiver;
        CbetRiverPotFraction = facts.CbetRiverPotFraction;
    }

    public HeroHandFacts ToDomain() => new(
        Position,
        PlayersDealt,
        StackInBigBlinds,
        HadPreflopDecision,
        Vpip,
        Pfr,
        RfiOpportunity,
        Rfi,
        Limp,
        StealOpportunity,
        Steal,
        ThreeBetOpportunity,
        ThreeBet,
        FoldToThreeBetOpportunity,
        FoldToThreeBet,
        SawFlop,
        CbetFlopOpportunity,
        CbetFlop,
        WentToShowdown,
        WonAtShowdown,
        NetChips,
        NetBigBlinds,
        AllInEquity,
        AllInExpectedNetChips,
        FoldToCbetFlopOpportunity,
        FoldToCbetFlop,
        RaiseCbetFlop,
        CbetTurnOpportunity,
        CbetTurn,
        CheckRaiseFlopOpportunity,
        CheckRaiseFlop,
        WonWhenSawFlop,
        PostflopAggressive,
        PostflopDecisions,
        FacingOpenFrom,
        FacingOpenCall,
        FacingOpenThreeBet,
        OpenToBigBlinds,
        OpenAllIn,
        FacingOpenToBigBlinds,
        FacingOpenEffectiveStack,
        ThreeBetToBigBlinds,
        ThreeBetAllIn,
        FoldToCbetTurnOpportunity,
        FoldToCbetTurn,
        DonkBetFlopOpportunity,
        DonkBetFlop,
        ProbeBetTurnOpportunity,
        ProbeBetTurn,
        FacingThreeBetFrom,
        CallThreeBet,
        FourBet,
        SqueezeOpportunity,
        Squeeze,
        CbetFlopPotFraction,
        CbetTurnPotFraction,
        CbetRiverOpportunity,
        CbetRiver,
        FoldToCbetRiverOpportunity,
        FoldToCbetRiver,
        CbetRiverPotFraction);
}

internal sealed class HandHeroFactsConfiguration : IEntityTypeConfiguration<HandHeroFactsRecord>
{
    public void Configure(EntityTypeBuilder<HandHeroFactsRecord> builder)
    {
        builder.ToTable("hand_hero_facts", PokerSchema.Name);
        builder.HasKey(f => f.HandId);
        builder.Property(f => f.HandId).ValueGeneratedNever();
        builder.Property(f => f.Position).HasConversion<int?>();
        builder.Property(f => f.FacingOpenFrom).HasConversion<int?>();
        builder.Property(f => f.FacingThreeBetFrom).HasConversion<int?>();
        builder.Property(f => f.StackInBigBlinds).HasPrecision(10, 2);
        builder.Property(f => f.NetBigBlinds).HasPrecision(12, 2);
        builder.Property(f => f.AllInEquity).HasPrecision(5, 4);
        builder.Property(f => f.AllInExpectedNetChips).HasPrecision(14, 2);
        builder.Property(f => f.OpenToBigBlinds).HasPrecision(10, 2);
        builder.Property(f => f.FacingOpenToBigBlinds).HasPrecision(10, 2);
        builder.Property(f => f.FacingOpenEffectiveStack).HasPrecision(10, 2);
        builder.Property(f => f.ThreeBetToBigBlinds).HasPrecision(10, 2);
        builder.Property(f => f.CbetFlopPotFraction).HasPrecision(5, 4);
        builder.Property(f => f.CbetTurnPotFraction).HasPrecision(5, 4);
        builder.Property(f => f.CbetRiverPotFraction).HasPrecision(5, 4);
        builder.Property(f => f.GameType).HasConversion<short>().HasDefaultValue(GameType.Tournament).HasSentinel((GameType)0);
        builder.HasIndex(f => new { f.PokerAccountId, f.FactsVersion, f.GameType }).HasDatabaseName("ix_hand_hero_facts_account_version_game_type");
        builder.HasIndex(f => new { f.PokerAccountId, f.FactsVersion }).HasDatabaseName("ix_hand_hero_facts_poker_account_id_facts_version");
        builder.HasIndex(f => f.FactsVersion);
        builder.HasOne<HandRecord>().WithOne().HasForeignKey<HandHeroFactsRecord>(f => f.HandId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PokerAccountRecord>().WithMany().HasForeignKey(f => f.PokerAccountId).OnDelete(DeleteBehavior.Cascade);
    }
}
