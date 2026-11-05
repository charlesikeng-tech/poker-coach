using PokerCoach.Application.Coaching;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.IntegrationTests.Evaluation;

/// <summary>
/// Evaluation set for tournament and cash debriefs (ADR-0012): 5 realistic cases covering MTT,
/// rebuy, SNG, bounty, and cash game debriefs in multiple languages and stakes.
///
/// Run manually: <c>dotnet test --filter "Category=Evaluation"</c>
/// Requires: NUTSIQ_ANTHROPIC_KEY environment variable.
/// </summary>
[Trait("Category", "Evaluation")]
public sealed class DebriefEvalTests : IClassFixture<EvalFixture>
{
    private readonly EvalFixture fixture;

    public DebriefEvalTests(EvalFixture fixture) => this.fixture = fixture;

    public static TheoryData<string, DebriefPrompt, bool, string[], string[]> Cases => new()
    {
        // ── 1. Standard MTT deep run — FR ──
        {
            "mtt-deep-run-fr",
            new DebriefPrompt(
                "fr",
                "Tournament: buy-in 10.00 EUR, field 450 players, type MTT, speed turbo. 180 hands played. "
                + "Result: 12th place, prize 45.00 EUR (ROI +350 %). "
                + "Key stats this session: VPIP 22 %, PFR 18 %, 3-bet 7 %, steal 34 %, c-bet flop 62 %. "
                + "Long-term confirmed leaks: Steal too low (28 % vs reference 32 %–42 %). "
                + "The player reached the final two tables and was eliminated with AKo vs QQ all-in preflop.",
                [
                    ("M1", "6-max, level 14, ante 200. Hero (BTN) holds As Kd, stack 14 BB. Hero shoves. BB calls with Qc Qh. Board: 7h 4s 2d 9c 3s. Hero loses. Pot: 28 BB."),
                    ("M2", "6-max, level 10, ante 100. Hero (CO) holds Jd Td, stack 25 BB. Hero raises to 2.2 BB. BTN 3-bets to 6 BB. Hero calls. Flop: Jh 6s 3c. Hero checks. BTN bets 4.5 BB. Hero calls. Turn: 2d. Hero checks. BTN checks. River: Ts. Hero bets 8 BB. BTN folds. Pot won: 21 BB."),
                    ("M3", "6-max, level 8, ante 50. Hero (SB) holds 8h 7h, stack 30 BB. CO raises to 2.2 BB. BTN folds. Hero calls. BB folds. Flop: 9h 6d 2h. Hero checks. CO bets 2.5 BB. Hero raises to 7 BB. CO folds. Pot won: 9.4 BB."),
                ],
                TournamentSubFormat.Mtt,
                false,
                StakesLevel.Low),
            false,  // isCash
            ["AK", "shove"],  // must reference the elimination hand
            ["bubble", "ICM", "steal"]  // should discuss strategic concepts
        },

        // ── 2. Rebuy MTT early bust — EN ──
        {
            "rebuy-early-bust-en",
            new DebriefPrompt(
                "en",
                "Tournament: buy-in 20.00 EUR, field 800 players, type rebuy MTT, speed regular. 45 hands played. "
                + "Result: 650th place, prize 0.00 EUR (ROI -100 %). "
                + "Key stats this session: VPIP 35 %, PFR 22 %, 3-bet 4 %, c-bet flop 75 %. "
                + "Long-term confirmed leaks: VPIP too high (30 % vs reference 18 %–25 %), Limp too high (8 % vs reference 0 %–3 %). "
                + "The player busted during the rebuy period after two failed bluffs on wet boards.",
                [
                    ("M1", "6-max, level 3, no ante. Hero (CO) holds 9s 8s, stack 80 BB. Hero raises to 2.5 BB. BTN calls. Flop: Kh 7s 4s. Hero bets 3.5 BB. BTN calls. Turn: 2d. Hero bets 8 BB. BTN raises to 20 BB. Hero shoves. BTN calls with Kd Qd. River: Jc. Hero loses. Pot: 160 BB."),
                ],
                TournamentSubFormat.RebuyMtt,
                false,
                StakesLevel.Low),
            false,
            ["bluff"],
            ["rebuy", "chip EV"]  // should reference rebuy-specific concepts
        },

        // ── 3. SNG win — FR — small field, ICM-heavy ──
        {
            "sng-win-fr",
            new DebriefPrompt(
                "fr",
                "Tournament: buy-in 5.00 EUR, field 6 players, type SNG, speed hyper-turbo. 52 hands played. "
                + "Result: 1st place, prize 18.00 EUR (ROI +260 %). "
                + "Key stats this session: VPIP 28 %, PFR 24 %, steal 45 %, fold to 3-bet 55 %. "
                + "No confirmed leaks on 52 hands (too small). "
                + "Heads-up lasted 12 hands; Hero won the final hand with a well-timed shove.",
                [
                    ("M1", "Heads-up, level 18, ante 300. Hero (BTN/SB) holds Ad 5c, stack 8 BB. Hero shoves. BB folds. Pot won: 2.5 BB."),
                    ("M2", "Heads-up, level 19, ante 400. Hero (BB) holds Kh Jh, stack 10 BB. BTN/SB shoves 6 BB. Hero calls. BTN/SB shows 7d 6d. Board: 2s 9h Ks 4c 8d. Hero wins. Final hand."),
                ],
                TournamentSubFormat.Sng,
                false,
                StakesLevel.Low),
            false,
            ["SNG", "heads-up"],
            ["ICM", "shove", "push"]
        },

        // ── 4. PKO bounty tournament — EN — bounty dynamics ──
        {
            "pko-bounty-en",
            new DebriefPrompt(
                "en",
                "Tournament: buy-in 15.00 EUR (7.50 prize pool + 7.50 bounty), field 300 players, type MTT, speed turbo. 120 hands played. "
                + "Result: 35th place, prize 22.00 EUR + 30.00 EUR bounties collected (ROI +247 %). "
                + "Key stats this session: VPIP 25 %, PFR 20 %, 3-bet 8 %, steal 38 %, c-bet flop 58 %. "
                + "Long-term confirmed leaks: fold to 3-bet too high (65 % vs reference 45 %–60 %). "
                + "The player collected 4 bounties, mostly from calling wider against short stacks.",
                [
                    ("M1", "6-max, level 9, ante 75. Hero (BB) holds Ah Td, stack 22 BB. CO (6 BB, bounty 12 EUR) shoves. Folds to Hero. Hero calls. CO shows 5s 5d. Board: Ad 8c 3h 7s 2d. Hero wins + bounty."),
                    ("M2", "6-max, level 12, ante 150. Hero (CO) holds Qs Qd, stack 18 BB. Hero raises to 2.2 BB. BTN 3-bets to 6 BB. Hero shoves. BTN calls with As Kh. Board: 7h 4s 2c Js 3d. Hero wins. Pot: 36 BB."),
                ],
                TournamentSubFormat.Mtt,
                true,  // isBounty
                StakesLevel.Low),
            false,
            ["bounty"],
            ["bounty", "call", "equity"]
        },

        // ── 5. Cash game session — FR — the debrief uses DebriefCashSessionAsync ──
        {
            "cash-session-fr",
            new DebriefPrompt(
                "fr",
                "Cash game session: NL25 (0.10€/0.25€), 6-max, 320 hands, duration 2h15. "
                + "Result: +12.50 EUR (+5 BB/100). "
                + "Key stats this session: VPIP 24 %, PFR 20 %, 3-bet 7 %, c-bet flop 65 %, WTSD 28 %, W$SD 55 %. "
                + "Long-term confirmed leaks: c-bet turn too low (30 % vs reference 40 %–55 %). "
                + "Notable: won a big pot with a river value bet and lost a set-over-set cooler.",
                [
                    ("M1", "6-max, no ante. Hero (CO) holds Kh Kd, stack 100 BB. Hero raises to 3 BB. BTN calls. Flop: Ks 8d 4c. Hero bets 4 BB. BTN calls. Turn: 7h. Hero bets 10 BB. BTN calls. River: 2s. Hero bets 22 BB. BTN calls. Hero wins with set of kings. Pot: 78 BB."),
                    ("M2", "6-max, no ante. Hero (BTN) holds 9s 9h, stack 100 BB. HJ raises to 3 BB. Hero calls. Flop: 9d Jh Jc. HJ bets 4 BB. Hero raises to 12 BB. HJ 3-bets to 28 BB. Hero shoves. HJ calls with Jd Ts. Board: 9d Jh Jc 5c 3h. Hero loses. Pot: 200 BB."),
                ],
                TournamentSubFormat.Mtt,  // sub-format is irrelevant for cash
                false,
                StakesLevel.Low),
            true,  // isCash
            ["BB/100"],
            ["value", "c-bet"]
        },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Debrief_meets_quality_requirements(
        string name, DebriefPrompt prompt, bool isCash, string[] mustContain, string[] shouldContainAny)
    {
        if (!fixture.IsConfigured)
            Assert.Skip("NUTSIQ_ANTHROPIC_KEY not set — skipping evaluation.");

        var result = isCash
            ? await fixture.Model.DebriefCashSessionAsync(prompt, TestContext.Current.CancellationToken)
            : await fixture.Model.DebriefTournamentAsync(prompt, TestContext.Current.CancellationToken);

        // Structural validation
        EvalAssert.ValidDebrief(result.Value);

        // Moments: each Ref should match one of our M1, M2, M3 refs
        var validRefs = prompt.Moments.Select(m => m.Ref).ToHashSet(StringComparer.Ordinal);
        foreach (var moment in result.Value.Moments)
        {
            Assert.Contains(moment.Ref, validRefs);
            EvalAssert.NotEmpty(moment.Note, $"{name}:moment:{moment.Ref}");
            Assert.True(
                moment.Verdict is MomentVerdict.WellPlayed or MomentVerdict.Mistake or MomentVerdict.Variance or MomentVerdict.Standard,
                $"Unexpected verdict: {moment.Verdict}.");
        }

        // Key-point coverage
        var fullText = result.Value.Headline + " " + result.Value.Story + " "
            + string.Join(" ", result.Value.Moments.Select(m => m.Note))
            + " " + string.Join(" ", result.Value.Strengths)
            + " " + string.Join(" ", result.Value.WorkOn);
        EvalAssert.ContainsAll(fullText, mustContain, $"{name}:mustContain");
        EvalAssert.ContainsAny(fullText, shouldContainAny, $"{name}:shouldContainAny");

        // Token usage
        Assert.True(result.Usage.InputTokens > 0);
        Assert.True(result.Usage.OutputTokens > 0);
    }
}
