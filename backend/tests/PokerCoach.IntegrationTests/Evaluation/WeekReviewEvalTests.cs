using PokerCoach.Application.Coaching;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.IntegrationTests.Evaluation;

/// <summary>
/// Evaluation set for weekly reviews (ADR-0012): 4 realistic cases covering MTT and cash,
/// mid-week checks and end-of-week reviews, different languages and progress profiles.
///
/// Run manually: <c>dotnet test --filter "Category=Evaluation"</c>
/// Requires: NUTSIQ_ANTHROPIC_KEY environment variable.
/// </summary>
[Trait("Category", "Evaluation")]
public sealed class WeekReviewEvalTests : IClassFixture<EvalFixture>
{
    private readonly EvalFixture fixture;

    public WeekReviewEvalTests(EvalFixture fixture) => this.fixture = fixture;

    public static TheoryData<string, WeekReviewPrompt, string[], string[]> Cases => new()
    {
        // ── 1. MTT full week with improvement — FR ──
        {
            "mtt-week-complete-progress-fr",
            new WeekReviewPrompt(
                "fr",
                "The week is over: review it as a whole.\n"
                + "Volume: 850 hands at 6-max tables (15+ BB), 12 tournaments.\n"
                + "Results (12 tournaments with a known result): profit +45.00, ROI 22.5 %, 5 paid of 12 entries. "
                + "A week of tournaments is mostly variance: never judge the player's level or the plan from the money.\n"
                + "Training-room drills this week: 45 answers, 32 right; weekly goal 30.\n\n"
                + "The week's priorities, chosen on Monday from the leaks of the previous 90 days, and how they moved on this week's hands:\n"
                + "- P1: Rfi from BTN, too low. Baseline 22 %, reference 35 %–52 %. This week: 35 % over 60 spots: improved.\n"
                + "- P2: Steal (global), too low. Baseline 25 %, reference 28 %–42 %. This week: 30 % over 80 spots: improved.\n"
                + "- P3: CbetFlop (global), too high. Baseline 78 %, reference 50 %–70 %. This week: 72 % over 50 spots: improving but still above reference.\n",
                GameType.Tournament,
                null,
                StakesLevel.Low),
            ["P1", "P2", "P3"],  // must reference all priorities
            ["BTN", "steal", "c-bet"]  // should name the stats
        },

        // ── 2. MTT mid-week check, no improvement — EN ──
        {
            "mtt-midweek-stagnant-en",
            new WeekReviewPrompt(
                "en",
                "The week is in progress (day 4 of 7): this is a mid-week check, not a verdict.\n"
                + "Volume: 320 hands at 6-max tables (15+ BB), 5 tournaments.\n"
                + "Results (5 tournaments with a known result): profit -50.00, ROI -50 %, 1 paid of 5 entries. "
                + "A week of tournaments is mostly variance: never judge the player's level or the plan from the money.\n"
                + "Training-room drills this week: 8 answers, 5 right; weekly goal 30.\n\n"
                + "The week's priorities, chosen on Monday from the leaks of the previous 90 days, and how they moved on this week's hands:\n"
                + "- P1: Vpip (global), too high. Baseline 30 %, reference 18 %–25 %. This week: 32 % over 120 spots: not improved.\n"
                + "- P2: Limp (global), too high. Baseline 10 %, reference 0 %–3 %. This week: 9 % over 120 spots: not improved.\n"
                + "- P3: FoldToThreeBet (global), too high. Baseline 70 %, reference 45 %–60 %. This week: 68 % over 25 spots: not improved.\n",
                GameType.Tournament,
                null,
                StakesLevel.Low),
            ["P1", "P2", "P3"],
            ["VPIP", "limp", "drill"]  // should encourage drills given low attempt count
        },

        // ── 3. Cash game full week — FR ──
        {
            "cash-week-complete-fr",
            new WeekReviewPrompt(
                "fr",
                "The week is over: review it as a whole.\n"
                + "Volume: 2400 cash game hands at 6-max tables (15+ BB).\n"
                + "Results: 2400 hands, BB/100 3.50, net +21.00 €. "
                + "Cash results over a single week are a small sample: note the volume but do not judge the player's level from the money.\n"
                + "Training-room drills this week: 25 answers, 18 right; weekly goal 20.\n\n"
                + "The week's priorities, chosen on Monday from the leaks of the previous 90 days, and how they moved on this week's hands:\n"
                + "- P1: ThreeBet (global), too low. Baseline 4 %, reference 6 %–10 %. This week: 6.5 % over 200 spots: improved.\n"
                + "- P2: CheckRaiseFlop (global), too low. Baseline 3 %, reference 6 %–12 %. This week: 5 % over 80 spots: improving but still below reference.\n",
                GameType.CashGame,
                null,
                StakesLevel.Low),
            ["P1", "P2"],
            ["3-bet", "check-raise"]
        },

        // ── 4. SNG week — ES — Spanish language ──
        {
            "sng-week-es",
            new WeekReviewPrompt(
                "es",
                "The week is over: review it as a whole.\n"
                + "Volume: 420 hands at 6-max tables (15+ BB), 8 tournaments.\n"
                + "Results (8 tournaments with a known result): profit +15.00, ROI 37.5 %, 4 paid of 8 entries. "
                + "A week of tournaments is mostly variance: never judge the player's level or the plan from the money.\n"
                + "Training-room drills this week: 35 answers, 28 right; weekly goal 30.\n\n"
                + "The week's priorities, chosen on Monday from the leaks of the previous 90 days, and how they moved on this week's hands:\n"
                + "- P1: Steal (global), too low. Baseline 20 %, reference 28 %–42 %. This week: 32 % over 50 spots: improved.\n"
                + "- P2: PostflopAggression (global), too low. Baseline 30 %, reference 40 %–55 %. This week: 42 % over 70 spots: improved.\n",
                GameType.Tournament,
                TournamentSubFormat.Sng,
                StakesLevel.Low),
            ["P1", "P2"],
            ["steal", "aggression"]
        },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Week_review_meets_quality_requirements(
        string name, WeekReviewPrompt prompt, string[] mustContain, string[] shouldContainAny)
    {
        if (!fixture.IsConfigured)
            Assert.Skip("NUTSIQ_ANTHROPIC_KEY not set — skipping evaluation.");

        var result = await fixture.Model.ReviewWeekAsync(prompt, TestContext.Current.CancellationToken);

        // Structural validation
        EvalAssert.ValidWeekReview(result.Value);

        // Each priority ref in the prompt should have a corresponding note
        var priorityRefs = mustContain.Where(s => s.StartsWith('P')).ToList();
        foreach (var pRef in priorityRefs)
        {
            Assert.Contains(result.Value.Priorities, p => p.Ref == pRef);
        }

        // Key-point coverage
        var fullText = result.Value.Headline + " " + result.Value.Summary + " "
            + string.Join(" ", result.Value.Priorities.Select(p => p.Note))
            + " " + string.Join(" ", result.Value.NextSteps);
        EvalAssert.ContainsAll(fullText, mustContain, $"{name}:mustContain");
        EvalAssert.ContainsAny(fullText, shouldContainAny, $"{name}:shouldContainAny");

        // Token usage
        Assert.True(result.Usage.InputTokens > 0);
        Assert.True(result.Usage.OutputTokens > 0);
    }
}
