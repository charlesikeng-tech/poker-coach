using PokerCoach.Application.Coaching;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;

namespace PokerCoach.IntegrationTests.Evaluation;

/// <summary>
/// Evaluation set for leak explanations (ADR-0008): 12 realistic cases covering positions, stats,
/// directions, game types, stakes and languages. Each case sends a real prompt to the Anthropic API,
/// validates structural quality, encoding, poker vocabulary, and expected key-point coverage.
///
/// Run manually: <c>dotnet test --filter "Category=Evaluation"</c>
/// Requires: NUTSIQ_ANTHROPIC_KEY environment variable.
/// </summary>
[Trait("Category", "Evaluation")]
public sealed class LeakExplanationEvalTests : IClassFixture<EvalFixture>
{
    private readonly EvalFixture fixture;

    public LeakExplanationEvalTests(EvalFixture fixture) => this.fixture = fixture;

    public static TheoryData<string, ExplanationPrompt, string[], string[]> Cases => new()
    {
        // ── 1. RFI BTN too low — FR — the classic confirmed leak ──
        {
            "rfi-btn-too-low-fr",
            new ExplanationPrompt(
                "fr",
                "Statistic: Rfi from BTN, 6-max tables. Player's rate: 20 % over 300 situations "
                + "(95 % interval 15.5 %–24.5 %). Reference for solid regulars at these stakes: 35 %–52 %. "
                + "Direction: too low; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.Low),
            ["BTN", "open", "range"],
            ["fold"]  // should mention folding too much
        },

        // ── 2. RFI CO too low — EN — cutoff position ──
        {
            "rfi-co-too-low-en",
            new ExplanationPrompt(
                "en",
                "Statistic: Rfi from CO, 6-max tables. Player's rate: 18 % over 250 situations "
                + "(95 % interval 13 %–23 %). Reference for solid regulars at these stakes: 25 %–38 %. "
                + "Direction: too low; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.Low),
            ["CO", "open"],
            ["range"]
        },

        // ── 3. VPIP too high — FR — global, overly loose ──
        {
            "vpip-global-too-high-fr",
            new ExplanationPrompt(
                "fr",
                "Statistic: Vpip (global), 6-max tables. Player's rate: 32 % over 1200 situations "
                + "(95 % interval 29.4 %–34.6 %). Reference for solid regulars at these stakes: 18 %–25 %. "
                + "Direction: too high; confidence: confirmed. Only hands with 15+ big blinds are counted. "
                + "Breakdown by position: UTG 22 %, HJ 25 %, CO 35 %, BTN 42 %, SB 38 %, BB 40 %.",
                [],
                GameType.Tournament,
                StakesLevel.Low),
            ["VPIP"],
            ["fold", "tight"]  // should advise tightening up
        },

        // ── 4. 3-bet too low — EN — global ──
        {
            "3bet-global-too-low-en",
            new ExplanationPrompt(
                "en",
                "Statistic: ThreeBet (global), 6-max tables. Player's rate: 3.5 % over 800 situations "
                + "(95 % interval 2.2 %–4.8 %). Reference for solid regulars at these stakes: 6 %–10 %. "
                + "Direction: too low; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.Mid),
            ["3-bet"],
            ["value", "bluff"]  // should discuss 3-bet composition
        },

        // ── 5. C-bet flop too high — FR — overbluffing postflop ──
        {
            "cbet-flop-too-high-fr",
            new ExplanationPrompt(
                "fr",
                "Statistic: CbetFlop (global), 6-max tables. Player's rate: 82 % over 400 situations "
                + "(95 % interval 78.2 %–85.8 %). Reference for solid regulars at these stakes: 50 %–70 %. "
                + "Direction: too high; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.Low),
            ["c-bet", "flop"],
            ["check"]  // should advise checking more
        },

        // ── 6. Fold to 3-bet too high — EN — cash game ──
        {
            "f3bet-too-high-cash-en",
            new ExplanationPrompt(
                "en",
                "Statistic: FoldToThreeBet (global), 6-max tables. Player's rate: 78 % over 200 situations "
                + "(95 % interval 72.3 %–83.7 %). Reference for solid regulars at these stakes: 45 %–60 %. "
                + "Direction: too high; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.CashGame,
                StakesLevel.Low),
            ["fold", "3-bet"],
            ["4-bet", "call"]  // should advise defending more
        },

        // ── 7. Steal too low — ES — Spanish language ──
        {
            "steal-too-low-es",
            new ExplanationPrompt(
                "es",
                "Statistic: Steal (global), 6-max tables. Player's rate: 18 % over 500 situations "
                + "(95 % interval 14.6 %–21.4 %). Reference for solid regulars at these stakes: 28 %–42 %. "
                + "Direction: too low; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.Low),
            ["steal"],
            ["blind"]  // should discuss blind stealing
        },

        // ── 8. Limp too high — FR — classic micro-stakes leak ──
        {
            "limp-too-high-fr",
            new ExplanationPrompt(
                "fr",
                "Statistic: Limp (global), 6-max tables. Player's rate: 12 % over 600 situations "
                + "(95 % interval 9.4 %–14.6 %). Reference for solid regulars at these stakes: 0 %–3 %. "
                + "Direction: too high; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.Low),
            ["limp"],
            ["raise", "open"]  // should advise raising instead of limping
        },

        // ── 9. WTSD too high — EN — showdown-bound player ──
        {
            "wtsd-too-high-en",
            new ExplanationPrompt(
                "en",
                "Statistic: WentToShowdown (global), 6-max tables. Player's rate: 38 % over 350 situations "
                + "(95 % interval 32.9 %–43.1 %). Reference for solid regulars at these stakes: 22 %–30 %. "
                + "Direction: too high; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.CashGame,
                StakesLevel.Mid),
            ["WTSD", "showdown"],
            ["fold"]  // should advise folding more
        },

        // ── 10. Check-raise flop too low — FR — passive postflop ──
        {
            "checkraise-too-low-fr",
            new ExplanationPrompt(
                "fr",
                "Statistic: CheckRaiseFlop (global), 6-max tables. Player's rate: 2 % over 250 situations "
                + "(95 % interval 0.3 %–3.7 %). Reference for solid regulars at these stakes: 6 %–12 %. "
                + "Direction: too low; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.Low),
            ["check-raise", "flop"],
            ["value", "bluff"]
        },

        // ── 11. RFI UTG too high — EN — high stakes, over-opening ──
        {
            "rfi-utg-too-high-en",
            new ExplanationPrompt(
                "en",
                "Statistic: Rfi from UTG, 6-max tables. Player's rate: 28 % over 400 situations "
                + "(95 % interval 23.6 %–32.4 %). Reference for solid regulars at these stakes: 12 %–18 %. "
                + "Direction: too high; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [],
                GameType.Tournament,
                StakesLevel.High),
            ["UTG", "open"],
            ["tight", "range"]
        },

        // ── 12. Postflop aggression too low — FR — with example hands ──
        {
            "aggression-too-low-with-hands-fr",
            new ExplanationPrompt(
                "fr",
                "Statistic: PostflopAggression (global), 6-max tables. Player's rate: 28 % over 500 situations "
                + "(95 % interval 24.1 %–31.9 %). Reference for solid regulars at these stakes: 40 %–55 %. "
                + "Direction: too low; confidence: confirmed. Only hands with 15+ big blinds are counted.",
                [
                    ("H1", "6-max, level 8, ante 50. Hero (CO) holds Ah Kd, stack 32 BB. Folds to Hero. Hero raises to 2.2 BB. BB calls. Flop: Ks 7d 2c. BB checks. Hero checks. Turn: 5h. BB bets 3 BB. Hero calls."),
                    ("H2", "6-max, level 12, ante 100. Hero (BTN) holds Qd Jd, stack 18 BB. Folds to Hero. Hero raises to 2 BB. SB folds. BB calls. Flop: Jh 6s 3c. BB checks. Hero checks. Turn: 9h. BB bets 4 BB. Hero calls."),
                ],
                GameType.Tournament,
                StakesLevel.Low),
            ["aggression", "bet"],
            ["c-bet", "value"]  // should advise betting more on favorable boards
        },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Leak_explanation_meets_quality_requirements(
        string name, ExplanationPrompt prompt, string[] mustContain, string[] shouldContainAny)
    {
        if (!fixture.IsConfigured)
            Assert.Skip("NUTSIQ_ANTHROPIC_KEY not set — skipping evaluation.");

        var result = await fixture.Model.ExplainAsync(prompt, TestContext.Current.CancellationToken);

        // Structural validation
        EvalAssert.ValidLeakExplanation(result.Value);

        // Key-point coverage
        var fullText = result.Value.Summary + " " + result.Value.WhyItCosts + " "
            + string.Join(" ", result.Value.Actions.SelectMany(a => new[] { a.Spot, a.Advice, a.Why }));
        EvalAssert.ContainsAll(fullText, mustContain, $"{name}:mustContain");
        EvalAssert.ContainsAny(fullText, shouldContainAny, $"{name}:shouldContainAny");

        // Token usage sanity (we're billed something)
        Assert.True(result.Usage.InputTokens > 0, "Input tokens should be > 0.");
        Assert.True(result.Usage.OutputTokens > 0, "Output tokens should be > 0.");
    }
}
