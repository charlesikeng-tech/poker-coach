using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Infrastructure.Coaching;

/// <summary>Partial: exposes the prompt catalog for the admin prompt viewer (read-only, no model calls).</summary>
internal sealed partial class AnthropicCoachingModel
{
    /// <summary>All named prompt blocks, grouped by category. The order matches the admin UI listing.</summary>
    internal static IReadOnlyList<(string Name, string Category, string Text)> GetPromptBlocks() =>
    [
        // Shared
        ("Voice", "shared", Voice),
        ("BountySnippet", "shared", BountySnippet),

        // Context builders (evaluated at low/6-max for the catalog text)
        ("MttContext", "context", MttContext(StakesLevel.Low)),
        ("RebuyMttContext", "context", RebuyMttContext(StakesLevel.Low)),
        ("SngContext", "context", SngContext(StakesLevel.Low)),
        ("SpinContext", "context", SpinContext(StakesLevel.Low)),
        ("CashContext", "context", CashContext(StakesLevel.Low)),

        // Tone overlays
        ("LeakTone", "tone", LeakTone),
        ("DebriefTone", "tone", DebriefTone),
        ("ReviewTone", "tone", ReviewTone),
        ("MonthlyTone", "tone", MonthlyTone),
        ("BankrollTone", "tone", BankrollTone),
        ("ScoutingTone", "tone", ScoutingTone),

        // Rules
        ("LeakRules", "rules", LeakRules),
        ("DebriefRules", "rules", DebriefRules),
        ("ReviewRules", "rules", ReviewRules),
        ("MonthlyReportRules", "rules", MonthlyReportRules),
        ("StrategyPlanRules", "rules", StrategyPlanRules),
        ("PlayerProfileBody", "rules", PlayerProfileBody),

        // Fields / output instructions
        ("LeakFields", "fields", LeakFields),
        ("DebriefFields", "fields", DebriefFields),
        ("ReviewFields", "fields", ReviewFields),
        ("MonthlyReportFields", "fields", MonthlyReportFields),

        // Few-shot examples
        ("BankrollExample", "example", BankrollExample),
        ("OpponentCoachingExample", "example", OpponentCoachingExample),
        ("PlayerProfileExample", "example", PlayerProfileExample),
    ];

    /// <summary>Assembles the full system instructions for a task, exactly as they would be sent to the model.</summary>
    internal static string? AssembleInstructions(string taskName, StakesLevel stakes, TableFormat format) => taskName switch
    {
        "leak_explanation" => LeakInstructions(stakes, GameType.Tournament, format),
        "tournament_debrief" => TournamentDebriefInstructions(TournamentSubFormat.Mtt, false, stakes, format),
        "cash_debrief" => CashDebriefInstructions(stakes, format),
        "spin_session_debrief" => SpinSessionDebriefInstructions(stakes, format),
        "week_review" => ReviewInstructions(stakes, GameType.Tournament, null, format),
        "bankroll_coach" => BankrollCoachInstructions(stakes, GameType.Tournament, format),
        "monthly_report" => MonthlyReportInstructions(stakes, GameType.Tournament, format),
        "tournament_selection" => TournamentSelectionInstructions(stakes, format),
        "strategy_plan" => TournamentStrategyPlanInstructions(stakes, format),
        "player_profile" => PlayerProfileInstructions(stakes, GameType.Tournament, format),
        "hand_commentary" => HandCommentaryInstructions(stakes, format),
        "opponent_coaching" => OpponentCoachingInstructions(stakes, format),
        "phase_strategy" => PhaseStrategyInstructions(stakes, format),
        "hud_note" => HudNoteInstructions("en"),
        "hud_exploit_tips" => HudExploitTipsInstructions("en"),
        _ => null,
    };

    internal static StakesLevel ParseStakes(string value) => value switch
    {
        "mid" => StakesLevel.Mid,
        "high" => StakesLevel.High,
        _ => StakesLevel.Low,
    };

    internal static TableFormat ParseFormat(string value) => value switch
    {
        "heads_up" => TableFormat.HeadsUp,
        "super_short_handed" => TableFormat.SuperShortHanded,
        "full_ring" => TableFormat.FullRing,
        _ => TableFormat.SixMax,
    };
}
