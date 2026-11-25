using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PokerCoach.Application.Coaching;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Infrastructure.Coaching;

/// <summary>Configuration section "Coaching:Anthropic". The key comes from user-secrets or a secret store, never a file.</summary>
public sealed class AnthropicOptions
{
    public const string SectionName = "Coaching:Anthropic";

    public string? ApiKey { get; set; }

    public string Model { get; set; } = "claude-sonnet-5-5";

    /// <summary>
    /// Optional per-task model overrides. Key is the <see cref="AiTask"/> name (e.g. "LeakExplanation").
    /// Falls back to <see cref="Model"/> when absent. Note: <see cref="WritingThinking"/> and
    /// <see cref="DebriefEffort"/> are model-specific; ensure they are compatible with any overridden model.
    /// </summary>
    public Dictionary<string, string> ModelOverrides { get; set; } = new();

    public Uri BaseUrl { get; set; } = new("https://api.anthropic.com/");

    public int MaxOutputTokens { get; set; } = 2_000;

    /// <summary>
    /// Optional per-task max output token overrides. Key is the <see cref="AiTask"/> name.
    /// Useful when a task model override (e.g. Haiku, which does not use thinking tokens) needs a
    /// larger visible output budget than the global <see cref="MaxOutputTokens"/>.
    /// </summary>
    public Dictionary<string, int> MaxOutputTokensOverrides { get; set; } = new();

    /// <summary>
    /// Thinking setting for tasks that only write from given facts (leak explanation, weekly review).
    /// Sonnet 5.5 thinks by default, and thinking tokens count toward max_tokens: "between_tools" is its
    /// lowest setting (no up-front thinking without tools). Null sends nothing (models that do not think
    /// by default). Model-specific: change it with <see cref="Model"/>.
    /// </summary>
    public string? WritingThinking { get; set; } = "between_tools";

    /// <summary>Effort for the debrief, which judges decisions and keeps thinking ("low", "medium", "high"; null: model default).</summary>
    public string? DebriefEffort { get; set; } = "medium";

    /// <summary>
    /// Upper bound of one request's input (instructions + facts + hands), for the cost reserved before a call
    /// (ADR-0017). Our prompts stay well below; a larger one is still billed and recorded at its real cost.
    /// </summary>
    public int CeilingInputTokens { get; set; } = 30_000;
}

/// <summary>
/// Claude Messages API over plain HTTP (no SDK: one endpoint, and the request stays readable). The fixed
/// instructions are a cached system block; the answer is constrained by a JSON schema (structured outputs).
/// </summary>
internal sealed partial class AnthropicCoachingModel(
    HttpClient http,
    IOptions<AnthropicOptions> options,
    ILogger<AnthropicCoachingModel> logger) : ICoachingModel
{
    // ── Stakes-level descriptions, mapped from the user's preference. ──

    private static string MttStakes(StakesLevel stakes) => stakes switch
    {
        StakesLevel.Mid => "at mid stakes (50 to 100 euros)",
        StakesLevel.High => "at high stakes (200 euros and above)",
        _ => "at low stakes (5 to 20 euros)",
    };

    private static string SngStakes(StakesLevel stakes) => stakes switch
    {
        StakesLevel.Mid => "at mid stakes (10 to 50 euros)",
        StakesLevel.High => "at high stakes (50 euros and above)",
        _ => "at low stakes (2 to 10 euros)",
    };

    private static string CashStakes(StakesLevel stakes) => stakes switch
    {
        StakesLevel.Mid => "at mid stakes (0.25€/0.50€ to 0.50€/1€)",
        StakesLevel.High => "at high stakes (1€/2€ and above)",
        _ => "at low stakes (0.01€/0.02€ to 0.25€/0.50€)",
    };

    // ── Format-specific coaching expertise, injected into every context. ──

    /// <summary>Short label for inline use in context sentences ("6-max", "heads-up", etc.).</summary>
    private static string FormatLabel(TableFormat format) => format switch
    {
        TableFormat.HeadsUp => "heads-up",
        TableFormat.SuperShortHanded => "3-max",
        TableFormat.FullRing => "full-ring (9-max)",
        _ => "6-max",
    };

    /// <summary>
    /// Format-specific coaching expertise and key dynamics, appended to the game-type context.
    /// Returns empty for 6-max (the default assumed by existing prompts) to preserve prompt size.
    /// </summary>
    private static string FormatContext(TableFormat format) => format switch
    {
        TableFormat.HeadsUp => """

            You specialize in heads-up play and know it inside out.
            Positions: BTN (= SB, acts first preflop) and BB (acts first postflop).
            Ranges are very wide (BTN opens >80%). Limping from the BTN is standard, not a weakness.
            BB defends aggressively with frequent light 3-bets.
            Exploitation is the primary edge source: adapt constantly to the opponent's tendencies.
            Sizing is polarized. Pot control with medium-strength hands is crucial.
            Never apply 6-max or full-ring ranges to a heads-up spot.

            """,
        TableFormat.SuperShortHanded => """

            You specialize in 3-max / short-handed play and know it inside out.
            Positions: BTN (acts first preflop), SB, BB.
            Open ranges are wide from all positions (BTN >50%). SB plays open-or-fold, rarely flat calls.
            Stack sizes dictate strategy: push/fold from ~12-15 BB, reshove (3-bet shove) from 12-20 BB.
            After an elimination the game transitions to heads-up — adapt ranges and dynamics immediately.
            Relative stack sizes among the 3 players shape every decision.
            Never apply 6-max ranges to a 3-max spot.

            """,
        TableFormat.FullRing => """

            You specialize in full-ring (9-max) play and know it inside out.
            Positions: UTG, UTG+1, UTG+2, LJ, HJ, CO, BTN, SB, BB.
            Early-position ranges are tight (top 10-15%), widening progressively toward the BTN.
            Multiway pots are frequent: hands without nut potential lose value.
            Reverse implied odds matter more than in short-handed. 3-bets from EP are read as very strong.
            Implied odds drive set-mining and suited-connector decisions.
            Position weight is amplified with more players left to act.
            Never apply 6-max or HU ranges to a full-ring spot.

            """,
        _ => "", // SixMax — existing prompts already assume 6-max; no extra text needed.
    };

    private static string MttContext(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => $"""
        You are the coach inside NutsIQ, an analysis tool for online multi-table tournament (MTT) players
        {MttStakes(stakes)}, {FormatLabel(format)}, with antes. Large fields (50 to 2000+ players):
        chip EV early, ICM pressure builds at the bubble and pay jumps.

        """ + FormatContext(format);

    private static string RebuyMttContext(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => $"""
        You are the coach inside NutsIQ, an analysis tool for online rebuy MTT players {MttStakes(stakes)},
        {FormatLabel(format)}, with antes. During the rebuy period chip EV logic applies
        (ICM is low); after the add-on the dynamics match a standard MTT.

        """ + FormatContext(format);

    private static string SngContext(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => $"""
        You are the coach inside NutsIQ, an analysis tool for online sit-and-go (SNG) players
        {SngStakes(stakes)}, {FormatLabel(format)}. Fixed small field (6 to 9 players), no ante,
        no late registration, no rebuy. ICM pressure starts from the first level and increases rapidly:
        the bubble arrives after just a few eliminations. The prize pool covers the top 2 or 3 spots.

        """ + FormatContext(format);

    private const string BountySnippet = """
        This tournament has bounties (progressive knockout or mystery bounty). Bounty equity is immediate
        cash: it shifts ranges — wider calls against high-bounty opponents, wider shoves when your own
        bounty matters to theirs. Bounty EV is separate from chip EV and ICM equity.

        """;

    private static string SpinContext(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => $"""
        You are the coach inside NutsIQ, an analysis tool for online Spin & Go / Expresso players
        {SngStakes(stakes)}, {FormatLabel(format)}. Spins are lottery sit-and-go tournaments: 2 to 10 players, hyper-turbo
        blinds, random prize pool multiplier (x2 to x1000+). The game is dominated by push/fold and
        short-stack play. Players grind sessions of 30 to 80+ spins.

        """ + FormatContext(format);

    private static string CashContext(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => $"""
        You are the coach inside NutsIQ, an analysis tool for online cash game players
        {CashStakes(stakes)}, {FormatLabel(format)}, no antes.

        """ + FormatContext(format);

    /// <summary>Same voice for every task: the player reads one coach.</summary>
    private const string Voice = """

        You are a sharp, pragmatic study partner — someone who played the same stakes and remembers
        how it feels. You give straight talk because vague advice wastes sessions. You celebrate
        real progress without padding, and you call out mistakes without lecturing.

        Write in the language requested in the message, with its accents written as plain characters
        (é, è, ê, à, ç, ô, û, ñ, á), never as escape sequences or mis-encoded characters. Address the
        player informally ("tu" in French, "tú" in Spanish).

        Poker terminology rule: use standard English poker terms in every answer, whatever the requested
        natural language. Translate the explanations, not the poker vocabulary. Never replace a poker term
        with a translation or a literal equivalent (e.g. write "c-bet", not "mise de continuation";
        write "range", not "éventail de mains"; write "all-in", not "tapis"; write "value bet", not
        "mise de valeur"). Keep abbreviations exactly as they appear in the facts (VPIP, PFR, RFI,
        WTSD, W$SD, 3-bet, c-bet, BB). Use the precise poker term that fits the spot; do not invent
        terminology or substitute an inaccurate term.
        """;

    // ── Tone overlays: one per task family, appended after the rules and before Voice. ──

    private const string LeakTone = """

        Tone: constructive. The player just learned they have a weakness — frame it as the next skill
        to build, not a flaw to fix. Stay honest on the cost, but make the path forward feel achievable.
        """;

    private const string DebriefTone = """

        Tone: read the session through the player's experience. A bad beat stings — acknowledge it
        in one sentence before analysing the decision. Stay honest: sugar-coating a mistake helps nobody.
        Keep momentum: end on what to take into the next session.
        """;

    private const string ReviewTone = """

        Tone: energetic mid-week check-in. Highlight what moved, call out what did not, and give a clear
        next step. The player should close this and open a table feeling they know exactly what to focus on.
        """;

    private const string MonthlyTone = """

        Tone: measured, big-picture. A month is a chapter, not a verdict. Name the trends that matter and
        frame next month as a plan, not a list of flaws to grind.
        """;

    private const string BankrollTone = """

        Tone: steady and grounding. Money decisions carry stress — be clear on the numbers, explain
        the safety margin plainly, and never dramatise a move-down or hype a move-up.
        """;

    private const string ScoutingTone = """

        Tone: brief and tactical, like a scouting report before a match. No pep talk, no padding — just
        the reads and the plays. The player should be able to glance at this during a break and know
        exactly what to do when this opponent is at their table.
        """;

    // ── Few-shot examples for short tasks (one example each, different data from real players). ──

    private const string BankrollExample = """

        Example (different player, different figures — adapt tone and detail to the actual stats):

        {"verdict":"stay","headline":"Ta bankroll tient la route a 287 € pour un buy-in moyen de 5.40 €.","reasoning":"Avec 53 buy-ins et un ROI moyen a 12 %, ton intervalle de confiance reste large (-8 % a 32 %) sur 87 tournois. Le risque de ruin est a 4 %, confortable. Continue sur ces stakes, accumule du volume, et surveille l'intervalle de confiance : quand la borne basse passera au-dessus de zero de facon stable, ce sera le signal pour envisager de monter."}

        Do not copy the example's wording or structure literally — write your own phrasing for this player's actual figures.
        """;

    private const string OpponentCoachingExample = """

        Example (different opponent, different stats — adapt to the actual data):

        {"summary":"Ce joueur est un Nit classique : VPIP a 12 % sur 230 mains, il ne joue que du premium et abandonne la majorite de ses blinds. Son Fold to 3-bet a 78 % est le levier le plus rentable.","adjustments":[{"spot":"Quand il open depuis EP ou MP.","action":"3-bet light avec des suited connectors ou des petites paires — il fold 78 % du temps.","why":"Son Fold to 3-bet de 78 % signifie que la plupart de tes 3-bet bluffs sont immediatement profitables."},{"spot":"En blind contre son steal.","action":"Defend moins wide que d'habitude — son range de steal est tres fort (seulement 18 % de steal).","why":"Quand il steal a 18 %, son range est beaucoup plus fort que la moyenne : defendre large ici brule des chips."},{"spot":"Quand il c-bet au flop apres avoir open.","action":"Evite les float legers — son c-bet de 82 % couvre surtout des mains faites vu son range d'ouverture serre.","why":"Contrairement a un joueur loose, son c-bet est backed par un range fort : le float perd souvent contre top pair+."}],"key_tips":["Steal ses blinds sans hesiter — il defend seulement 18 %.","Ne bluff pas river : WTSD 22 %, il ne paye que quand il a une main.","3-bet light est ton arme principale — 78 % Fold to 3-bet."]}

        Do not copy the example's wording or structure literally — write your own phrasing for this opponent's actual stats.
        """;

    private const string PlayerProfileExample = """

        Example (different player, different stats — adapt to the actual data):

        {"archetype":"calling_station","title":"Le Suiveur Passif","description":"Avec un VPIP a 38 % (reference : 22-28 %) et un PFR a 9 %, tu joues presque un tiers de trop de mains et tu les joues passivement. Le gap VPIP-PFR de 29 % confirme un profil qui call beaucoup trop preflop sans prendre l'initiative.","strengths":["Tu arrives souvent au showdown (WTSD 34 %), ce qui peut payer quand tu touches — ton W$SD de 52 % montre que tu sais extraire de la value avec tes mains faites.","Ton c-bet flop a 55 % est dans la zone correcte."],"weaknesses":["VPIP bien au-dessus du range de reference (38 % vs 22-28 %) : tu joues trop de mains marginales qui perdent de l'argent a long terme.","Limp rate a 18 % (reference : 0-3 %) : tu donnes de l'information gratuite et tu laisses les adversaires voir des flops a prix reduit.","Aggression postflop a 28 % (reference : 40-55 %) : tu check-call trop souvent au lieu de bet pour value ou en bluff."],"advice":"Commence par resserrer ton range preflop : vise 25-28 % de VPIP en ne jouant que les mains avec lesquelles tu es pret a raise. Elimine le limp — chaque main que tu veux jouer, open-raise la ou fold la. Ensuite, travaille l'aggression postflop : quand tu touches top pair ou mieux, bet pour value au lieu de check-call."}

        Do not copy the example's wording or structure literally — write your own phrasing for this player's actual stats and reference ranges.
        """;

    private const string LeakRules = """
        You receive one leak: a statistic where the player differs from solid regulars, with figures that
        were computed by the software, and a few of the player's own hands where the leak shows.

        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic, a percentage or a range.
        - Talk about the hands only through the facts given (positions, stacks in big blinds, actions, board,
          the hero's cards). Opponents are known only by position. Do not guess cards that were not shown.
        - Reference hands only by their id (H1, H2...), at most three, choosing the most instructive ones.
        - Be concrete and practical, for a recreational player who wants to improve: no jargon without a
          short explanation, no moralising, no generic advice that would fit any leak.
        - If the sample is small ("possible"), say so plainly and frame the advice as something to check.
        """;

    private const string LeakFields = """
        Fill the fields:
        - summary: one or two sentences, what the leak is for this player.
        - why_it_costs: two or three sentences, why it loses chips or money in these games.
        - actions: two or three concrete things to do differently, each with three parts:
          - spot: one sentence describing the specific situation or trigger.
          - advice: one sentence on the concrete action to take.
          - why: one sentence on why it helps in these games.
        - next_session_focus (optional): one sentence on the one thing to notice or track at the table in the next session. Omit if nothing specific stands out.
        - hands: for each cited hand, one or two sentences on what to do instead and why.
        """;

    private static string LeakInstructions(StakesLevel stakes, GameType gameType, TableFormat format = TableFormat.SixMax)
    {
        var context = gameType == GameType.CashGame
            ? CashContext(stakes, format)
            : format is TableFormat.HeadsUp or TableFormat.SuperShortHanded
                ? SpinContext(stakes, format)
                : MttContext(stakes, format);

        var contextRules = gameType == GameType.CashGame
            ? """
        - Cash game context: effective stacks in big blinds (typically 50–100 BB), rake, no antes or bounties. BB/100 is the key profit metric.
        """
            : format is TableFormat.HeadsUp or TableFormat.SuperShortHanded
                ? """
        - Spin / SNG context matters: hyper-turbo blinds, short stacks, push/fold dominates from level 3-4 onwards.
        - ICM is significant from the start in a small field. Ranges tighten under ICM pressure; the cost of the leak may differ from a pure chip EV perspective.
        - No late registration, no bounties, no deep pay jumps. The prize pool covers the top 1 or 2 spots.
        """
                : """
        - Tournament context matters: stack depth in big blinds, antes, bounties, pay jumps.
        - When ICM context is present in the facts (bubble factor, chip EV multiplier), factor it into the advice: ranges should tighten under high ICM pressure, and the cost of the leak may differ from a pure chip EV perspective.
        """;

        return context + LeakRules + contextRules + LeakTone + Voice + LeakFields;
    }

    private static readonly JsonObject Schema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("summary", "why_it_costs", "actions", "hands"),
        ["properties"] = new JsonObject
        {
            ["summary"] = new JsonObject { ["type"] = "string" },
            ["why_it_costs"] = new JsonObject { ["type"] = "string" },
            ["actions"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("spot", "advice", "why"),
                    ["properties"] = new JsonObject
                    {
                        ["spot"] = new JsonObject { ["type"] = "string" },
                        ["advice"] = new JsonObject { ["type"] = "string" },
                        ["why"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
            ["next_session_focus"] = new JsonObject { ["type"] = "string" },
            ["hands"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("ref", "note"),
                    ["properties"] = new JsonObject
                    {
                        ["ref"] = new JsonObject { ["type"] = "string" },
                        ["note"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
        },
    };

    private const string DebriefRules = """
        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic, a percentage, a finish
          or an amount of money. If the result is unknown, do not talk about the finish or the money.
        - Talk about the hands only through the facts given (positions, stacks in big blinds, actions, board,
          cards). Opponents are known only by position, and their cards only if they were shown.
        - Judge decisions, not results: a lost all-in can be well played, a won pot can be a mistake.
        - Verdict "variance" only for a preflop all-in whose computed equity is given and whose result went
          against it. When the facts are not enough to judge a decision, use "standard".
        - Be concrete and practical, for a recreational player who wants to improve: no jargon without a
          short explanation, no moralising, no generic advice that would fit any single session.
        """;

    private const string DebriefFields = """
        Fill the fields:
        - headline: one sentence that sums up the session.
        - story: three to five sentences telling the arc of the session — how the stack evolved, what the turning point was, and how it ended. Do not list the moments; weave them into a narrative the player recognises.
        - moments: the key moments worth a comment (at most six), each with its ref (M1, M2...), a verdict
          and a note of one or two sentences: what happened and what to do next time.
        - strengths: one to three things the player did well, tied to the facts given.
        - work_on: one to three concrete things to work on, tied to the facts given.
        """;

    /// <summary>Assembles a debrief prompt from its variable parts. Every debrief shares the same rules, tone, voice and fields.</summary>
    private static string BuildDebriefInstructions(string context, string intro, string contextRules) =>
        context + intro + DebriefRules + contextRules + DebriefTone + Voice + DebriefFields;

    private static string TournamentDebriefInstructions(TournamentSubFormat subFormat, bool isBounty, StakesLevel stakes, TableFormat format = TableFormat.SixMax)
    {
        var context = subFormat switch
        {
            TournamentSubFormat.Spin => SpinContext(stakes, format),
            TournamentSubFormat.Sng => SngContext(stakes, format),
            TournamentSubFormat.RebuyMtt => RebuyMttContext(stakes, format),
            _ => MttContext(stakes, format),
        } + (isBounty ? BountySnippet : "");

        if (subFormat == TournamentSubFormat.Spin)
        {
            return BuildDebriefInstructions(context, """
        You receive the facts of one Spin the player played, computed by the software, and the stories
        of its key moments: the hands that won or lost at least a quarter of the stack.

        """, """
        - One Spin is a tiny sample: its statistics describe this Spin, they never prove a leak.
          Link a moment to one of the player's long-term leaks only when the hand clearly shows it.
        - Spin context matters: hyper-turbo blinds, short stacks fast, push/fold dominates from
          level 3-4 onwards. The prize pool multiplier is random (lottery) — never judge a Spin
          by its multiplier luck. Focus on the decisions, not the results.
        - Adjust advice to the table size reported in the facts: heads-up is pure aggression,
          3-max is tight-aggressive with ICM, 6-max requires positional awareness.
        """);
        }

        if (subFormat == TournamentSubFormat.Sng)
        {
            var sngRules = isBounty
                ? """
        - One SNG is a small sample: its statistics describe this SNG, they never prove a leak.
          Link a moment to one of the player's long-term leaks only when the hand clearly shows it.
        - SNG context matters: short field means ICM pressure from the start, no antes, fast blinds,
          short-stack shove/fold decisions dominate the middle and late game. Bounty equity amplifies
          the value of eliminations.
        """
                : """
        - One SNG is a small sample: its statistics describe this SNG, they never prove a leak.
          Link a moment to one of the player's long-term leaks only when the hand clearly shows it.
        - SNG context matters: short field means ICM pressure from the start, no antes, fast blinds,
          short-stack shove/fold decisions dominate the middle and late game.
        """;
            return BuildDebriefInstructions(context, """
        You receive the facts of one sit-and-go the player played, computed by the software, and the stories
        of its key moments: the hands that won or lost at least a quarter of the stack.

        """, sngRules);
        }

        // MTT and Rebuy MTT share the same intro and sample note; only the context factors differ.
        var factors = "stack depth in big blinds, antes, "
            + (isBounty ? "bounties, " : "")
            + (subFormat == TournamentSubFormat.RebuyMtt ? "rebuy period vs. post-add-on, " : "")
            + "pay jumps.";

        return BuildDebriefInstructions(context, """
        You receive the facts of one tournament the player played, computed by the software, and the stories
        of its key moments: the hands that won or lost at least a quarter of the stack.

        """, $"""
        - One tournament is a small sample: its statistics describe this tournament, they never prove a leak.
          Link a moment to one of the player's long-term leaks only when the hand clearly shows it.
        - Tournament context matters: {factors}
        """);
    }

    private static string CashDebriefInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => BuildDebriefInstructions(CashContext(stakes, format), """
        You receive the facts of one cash game session the player played, computed by the software, and the
        stories of its key moments: the hands with the largest absolute result in big blinds.

        """, """
        - One session is a small sample: its statistics describe this session, they never prove a leak.
          Link a moment to one of the player's long-term leaks only when the hand clearly shows it.
        - Cash game context: effective stacks in big blinds, rake, no antes, no bounties, no pay jumps.
          There is no buy-in, no prize pool, no finish position. BB/100 is the performance metric.
        """);

    private static string SpinSessionDebriefInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => BuildDebriefInstructions(SpinContext(stakes, format), """
        You receive the facts of one Spin session: multiple Spins played in a sitting, with aggregate
        metrics (ROI, ITM, profit) and the stories of the costliest spots across the session.

        """, """
        - A Spin session is a meaningful sample but not definitive: 30-80 spins reveal tendencies,
          not certainties. Focus on patterns, not isolated results.
        - Spin context matters: hyper-turbo blinds mean short stacks fast, push/fold dominates from
          level 3-4 onwards. ICM is brutal in 3-max, less so in 6-max. Table size affects everything:
          heads-up is pure aggression, 3-max is tight-aggressive, 6-max requires positional awareness.
        - Adjust advice to the table size reported in the facts. Don't assume 3-max if the session
          includes 6-max or heads-up spins.
        - The prize pool multiplier is random (lottery). Never judge a session by its multiplier luck.
          Focus on the decisions, not the results.
        - Key metrics to comment: push/fold accuracy, open-raise sizing, steal frequency, ICM awareness.
        """);

    private const string ReviewRules = """
        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic or a percentage.
        - The status given for each priority is the measurement: do not contradict it. "Not judged" means too
          few spots: encourage playing or drilling that spot, draw no conclusion.
        - Results over a week are mostly variance: never judge the player's level or the plan from them.
        - If the week is in progress, write a mid-week check and what to do in the days left.
        - Be concrete and encouraging without flattery: name what improved, what did not, and the next step.
        """;

    private const string ReviewFields = """
        Fill the fields:
        - headline: one sentence on the week.
        - summary: two to four sentences on the week against the plan.
        - priorities: for each priority (ref P1, P2...), one or two sentences: what its figure says and the
          next concrete step (a drill, a spot to watch at the table).
        - next_steps: two or three concrete actions for the coming days.
        """;

    private static string ReviewInstructions(StakesLevel stakes, GameType gameType, TournamentSubFormat? subFormat, TableFormat format = TableFormat.SixMax)
    {
        var context = gameType == GameType.CashGame
            ? CashContext(stakes, format)
            : subFormat switch
            {
                TournamentSubFormat.Spin => SpinContext(stakes, format),
                TournamentSubFormat.Sng => SngContext(stakes, format),
                TournamentSubFormat.RebuyMtt => RebuyMttContext(stakes, format),
                _ => MttContext(stakes, format),
            };
        return context + """
        You receive the player's week: the plan's priorities (leaks chosen on Monday), how each one moved on
        the week's hands, the drills done and the results, all computed by the software.

        """ + ReviewRules + ReviewTone + Voice + ReviewFields;
    }

    private static readonly JsonObject Text = new() { ["type"] = "string" };

    private static readonly JsonObject Texts = new() { ["type"] = "array", ["items"] = Text.DeepClone() };

    /// <summary>Headline field with a length cap: headlines are rendered as titles in the UI.</summary>
    private static JsonObject HeadlineField => new() { ["type"] = "string", ["maxLength"] = 150 };

    private static readonly JsonObject DebriefSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("headline", "story", "moments", "strengths", "work_on"),
        ["properties"] = new JsonObject
        {
            ["headline"] = HeadlineField,
            ["story"] = Text.DeepClone(),
            ["moments"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("ref", "verdict", "note"),
                    ["properties"] = new JsonObject
                    {
                        ["ref"] = Text.DeepClone(),
                        ["verdict"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("well_played", "mistake", "variance", "standard") },
                        ["note"] = Text.DeepClone(),
                    },
                },
            },
            ["strengths"] = Texts.DeepClone(),
            ["work_on"] = Texts.DeepClone(),
        },
    };

    private static readonly JsonObject ReviewSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("headline", "summary", "priorities", "next_steps"),
        ["properties"] = new JsonObject
        {
            ["headline"] = HeadlineField,
            ["summary"] = Text.DeepClone(),
            ["priorities"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("ref", "note"),
                    ["properties"] = new JsonObject { ["ref"] = Text.DeepClone(), ["note"] = Text.DeepClone() },
                },
            },
            ["next_steps"] = Texts.DeepClone(),
        },
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>
    /// Translated poker terms that must not appear in answers, mapped to their correct English equivalent.
    /// Ordered longest-first so multi-word terms are matched before their substrings (e.g. "mise de continuation" before "mise de valeur").
    /// Each entry is a pre-compiled regex with word boundaries and its English replacement.
    /// </summary>
    private static readonly (Regex Pattern, string English)[] TranslatedPokerTerms = BuildTermPatterns(
    [
        // Multi-word terms first (alphabetical within length tier).
        ("apuesta de continuación", "c-bet"), ("mise de continuación", "c-bet"), ("mise de continuation", "c-bet"), ("apuesta continuada", "c-bet"),
        ("fuera de posición", "out of position"), ("hors position", "out of position"),
        ("éventail de mains", "range"), ("rango de manos", "range"),
        ("apuesta de valor", "value bet"), ("mise de valeur", "value bet"),
        ("carte gratuite", "free card"), ("carta gratis", "free card"),
        ("grosse blinde", "big blind"), ("gran ciega", "big blind"),
        ("petite blinde", "small blind"), ("ciega pequeña", "small blind"),
        ("sur-relance", "3-bet"), ("surrelance", "3-bet"), ("re-relance", "3-bet"), ("resubida", "3-bet"),
        ("semi-farol", "semi-bluff"),
        // Single-word terms.
        ("relance", "raise"), ("suivre", "call"),
        ("fuite", "leak"), ("fuga", "leak"),
        ("tapis", "all-in"), ("farol", "bluff"),
        ("limper", "limp"), ("limpear", "limp"),
        ("jeton", "chip"), ("jetons", "chips"),
    ]);

    private static (Regex Pattern, string English)[] BuildTermPatterns((string Translated, string English)[] terms) =>
        terms.Select(t => (
            new Regex($@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(t.Translated)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
            t.English))
        .ToArray();

    private static string BankrollCoachInstructions(StakesLevel stakes, GameType gameType, TableFormat format = TableFormat.SixMax) =>
        (gameType == GameType.CashGame ? CashContext(stakes, format) : MttContext(stakes, format)) + """
        You receive the player's bankroll figures, computed by the software.

        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic or a percentage.
        - verdict "not_enough_data": fewer than 50 tournaments in the performance sample.
        - verdict "move_down": recent average buy-in is above the max allowed, OR risk of ruin is above 10%.
        - verdict "move_up": recent average buy-in is ≤ 70% of the max allowed, AND the ROI confidence interval lower bound is positive.
        - verdict "stay" in every other case.
        - headline: one concrete sentence (≤ 15 words) — what to do and the one key number that drives it.
        - reasoning: 2–3 sentences — which specific numbers led to the verdict, what they mean, and the one metric to watch.
        - Be direct and practical, for a recreational player who wants to improve.
        - Do not suggest a specific stake amount (you do not know which stakes are available).

        """ + BankrollTone + BankrollExample + Voice;

    private static readonly JsonObject BankrollSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("verdict", "headline", "reasoning"),
        ["properties"] = new JsonObject
        {
            ["verdict"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("stay", "move_up", "move_down", "not_enough_data") },
            ["headline"] = HeadlineField,
            ["reasoning"] = Text.DeepClone(),
        },
    };

    private const string MonthlyReportRules = """
        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic or a percentage.
        - A month of results is mostly variance: never judge the player's level from the money alone.
        - Focus on leak trends (more or fewer leaks than last month) and training consistency.
        - Be concrete and encouraging without flattery: name what improved, what did not, and the recommendation.
        """;

    private const string MonthlyReportFields = """
        Fill the fields:
        - headline: one sentence on the month.
        - summary: three to five sentences on the month's performance, leaks and training.
        - progress: two or three concrete things the player did well or improved.
        - weak_points: two or three things that remain fragile or got worse.
        - next_month: two or three concrete recommendations for the next month.
        """;

    private static string MonthlyReportInstructions(StakesLevel stakes, GameType gameType, TableFormat format = TableFormat.SixMax) =>
        (gameType == GameType.CashGame ? CashContext(stakes, format) : MttContext(stakes, format)) + """
        You receive the player's monthly summary: tournament and cash results, leaks compared to the
        previous month, and training activity, all computed by the software.

        """ + MonthlyReportRules + MonthlyTone + Voice + MonthlyReportFields;

    private static readonly JsonObject MonthlyReportSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("headline", "summary", "progress", "weak_points", "next_month"),
        ["properties"] = new JsonObject
        {
            ["headline"] = HeadlineField,
            ["summary"] = Text.DeepClone(),
            ["progress"] = Texts.DeepClone(),
            ["weak_points"] = Texts.DeepClone(),
            ["next_month"] = Texts.DeepClone(),
        },
    };

    private const int MonthlyReportMaxOutputTokens = 2_500;

    private static string TournamentSelectionInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => MttContext(stakes, format) + """
        You receive the player's performance figures broken down by buy-in band, tournament type and
        speed, all computed by the software over the player's entire history.

        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic or a percentage.
        - Groups with fewer than 20 tournaments are unreliable: mention the uncertainty explicitly.
        - Focus on where the player is most profitable (positive ROI, good ITM) and where they lose.
        - Be concrete: name the buy-in bands, types and speeds.
        - Do not suggest a specific stake amount or room.

        Fill the fields:
        - headline: one sentence on the overall recommendation.
        - summary: three to five sentences analysing the player's strengths and weaknesses by tournament type.
        - strengths: two or three tournament categories where the player performs best, with the key figure.
        - avoid: one or two tournament categories the player should reduce or avoid, with the key figure.
        - recommendations: two or three concrete, actionable suggestions for tournament selection.

        """ + ScoutingTone + Voice;

    private static readonly JsonObject TournamentSelectionSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("headline", "summary", "strengths", "avoid", "recommendations"),
        ["properties"] = new JsonObject
        {
            ["headline"] = HeadlineField,
            ["summary"] = Text.DeepClone(),
            ["strengths"] = Texts.DeepClone(),
            ["avoid"] = Texts.DeepClone(),
            ["recommendations"] = Texts.DeepClone(),
        },
    };

    private const int TournamentSelectionMaxOutputTokens = 1_500;

    private const string StrategyPlanRules = """

        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic, a percentage or a range.
        - Be concrete: name the bands or stakes, the leaks by their stat name, and the specific adjustments.
        - The approach is "gto" (GTO-first: balanced ranges, standard sizings, minimal reads-based
          adjustments), "exploitative" (reads-first: wide deviations from balance targeting field
          tendencies), or "mixed" (GTO baseline with specific exploitative adjustments at identified spots).
        - Do not suggest a specific stake amount, room, or solver.
        - If the player has few entries in a band, say so and frame the recommendation as tentative.
        - When a confirmed leak directly impacts a band's performance, connect them explicitly.

        Fill the fields:
        - headline: one sentence on the overall strategic recommendation.
        - overview: three to five sentences on the player's strategic profile across levels,
          linking performance and leaks.
        - bands: one entry per band or stake level the player has played, each with:
          - band: the band or stake key exactly as given in the facts.
          - approach: "gto", "exploitative", or "mixed".
          - rationale: two or three sentences on why this approach suits this band for this player.
          - adjustments: two or three concrete preflop or postflop adjustments for this band,
            tied to the player's leaks or the field's tendencies.
          - priority_leak: the one confirmed or possible leak that costs the most at this stake,
            with one sentence on why. Empty string if no leak is relevant or data is insufficient.
        - progression: two or three sentences on the recommended path for moving between levels
          (where to focus volume, when to consider moving up or down).
        - key_focus: two or three things to work on across all levels, each one sentence.

        """;

    private static string TournamentStrategyPlanInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => MttContext(stakes, format) + """
        You receive the player's performance figures broken down by buy-in band, tournament type and
        speed, and their confirmed and possible leaks, all computed by the software over the player's
        entire history.

        Your task is to build a strategic plan for each buy-in band the player has played, recommending
        whether a GTO-based, exploitative, or mixed approach is most profitable at that stake level
        given the player's profile.

        Framework for the approach recommendation:
        - At micro stakes (up to 5 €), fields are mostly recreational players. An exploitative approach
          that targets common mistakes (overcalling, passive play, poor ICM awareness) is usually more
          profitable than a balanced one.
        - At low stakes (5 to 20 €), fields mix recreational and regular players. A solid default
          strategy with targeted exploitative adjustments against weaker opponents is the sweet spot.
        - At mid stakes (20 € and above), fields are mostly regulars. A GTO baseline becomes necessary
          to avoid being exploited; deviations require solid reads.
        - The approach must account for the player's own leaks: a player with confirmed leaks should
          fix fundamentals before attempting advanced exploits.
        - Groups with fewer than 20 tournaments are unreliable: mention the uncertainty explicitly.

        """ + StrategyPlanRules + MonthlyTone + Voice;

    private static string CashStrategyPlanInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => CashContext(stakes, format) + """
        You receive the player's performance figures broken down by stake level, and their confirmed
        and possible leaks, all computed by the software over the player's entire history.

        Your task is to build a strategic plan for each stake level the player has played, recommending
        whether a GTO-based, exploitative, or mixed approach is most profitable at that level
        given the player's profile.

        Framework for the approach recommendation:
        - At micro stakes (NL2 to NL5), fields are mostly recreational players. An exploitative approach
          that targets common mistakes (overcalling, passive postflop play, poor positional awareness)
          is usually more profitable than a balanced one. Rake is high relative to the pot.
        - At low stakes (NL10 to NL25), fields mix recreational and regular players. A solid default
          strategy with targeted exploitative adjustments against weaker opponents is the sweet spot.
        - At mid stakes (NL50 and above), fields are mostly regulars. A GTO baseline becomes necessary
          to avoid being exploited; deviations require solid reads. Rake impact decreases.
        - The approach must account for the player's own leaks: a player with confirmed leaks should
          fix fundamentals before attempting advanced exploits.
        - Groups with fewer than 500 hands are unreliable: mention the uncertainty explicitly.

        """ + StrategyPlanRules + MonthlyTone + Voice;

    private static readonly JsonObject StrategyPlanBandSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("band", "approach", "rationale", "adjustments", "priority_leak"),
        ["properties"] = new JsonObject
        {
            ["band"] = Text.DeepClone(),
            ["approach"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("gto", "exploitative", "mixed") },
            ["rationale"] = Text.DeepClone(),
            ["adjustments"] = Texts.DeepClone(),
            ["priority_leak"] = Text.DeepClone(),
        },
    };

    private static readonly JsonObject StrategyPlanSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("headline", "overview", "bands", "progression", "key_focus"),
        ["properties"] = new JsonObject
        {
            ["headline"] = HeadlineField,
            ["overview"] = Text.DeepClone(),
            ["bands"] = new JsonObject { ["type"] = "array", ["items"] = StrategyPlanBandSchema.DeepClone() },
            ["progression"] = Text.DeepClone(),
            ["key_focus"] = Texts.DeepClone(),
        },
    };

    private const int StrategyPlanMaxOutputTokens = 2_500;

    private const string PlayerProfileBody = """
        You receive a player's overall statistics and the reference ranges used by the software for
        a solid regular at these stakes. The reference ranges are the source of truth for what
        "balanced" or "in range" means — use them, not your own thresholds.

        Your task is to classify the player into exactly one archetype among: nit, tag, lag,
        calling_station, maniac, shark. Choose the closest match.

        Archetype definitions (compare the player's stats to the reference ranges given):
        - nit: VPIP well below the reference range low end, very few hands played, ultra-tight.
        - tag (tight-aggressive): VPIP in or slightly below the reference range, PFR close to VPIP
          (gap within the VPIP-PFR gap range), 3-bet within range. Selective but aggressive.
        - lag (loose-aggressive): VPIP above the reference range high end, PFR still close to VPIP,
          3-bet above range, high postflop aggression above range.
        - calling_station: VPIP above the reference range, large VPIP–PFR gap (well above the gap
          range), postflop aggression below range, limp rate above range.
        - maniac: VPIP far above the reference range, very high PFR, aggression far above range.
        - shark: most statistics within the reference ranges, solid postflop play, limp within range.

        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic or a percentage.
        - Compare the player's stats to the reference ranges provided in the data. Cite the
          reference range when explaining why a stat is too high, too low, or balanced.
        - title: a fun, memorable title for the archetype (2–5 words), in the requested language.
        - description: two or three sentences describing what this profile means for the player, with the
          key stats that drove the classification and how they compare to the reference ranges.
        - strengths: two or three things the player does well, tied to their stats.
        - weaknesses: two or three things the player should improve, tied to their stats.
        - advice: two or three sentences of concrete, actionable advice for this archetype to move toward
          a more balanced, winning style.

        """;

    private static string PlayerProfileInstructions(StakesLevel stakes, GameType gameType, TableFormat format = TableFormat.SixMax) =>
        (gameType == GameType.CashGame ? CashContext(stakes, format) : MttContext(stakes, format))
        + PlayerProfileBody + PlayerProfileExample + Voice;

    private static readonly JsonObject PlayerProfileSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("archetype", "title", "description", "strengths", "weaknesses", "advice"),
        ["properties"] = new JsonObject
        {
            ["archetype"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("nit", "tag", "lag", "calling_station", "maniac", "shark") },
            ["title"] = Text.DeepClone(),
            ["description"] = Text.DeepClone(),
            ["strengths"] = Texts.DeepClone(),
            ["weaknesses"] = Texts.DeepClone(),
            ["advice"] = Text.DeepClone(),
        },
    };

    private const int PlayerProfileMaxOutputTokens = 1_000;

    private static string HandCommentaryInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax, TournamentSubFormat? subFormat = null, GameType gameType = GameType.Tournament)
    {
        var context = gameType == GameType.CashGame
            ? CashContext(stakes, format)
            : subFormat switch
            {
                TournamentSubFormat.Spin => SpinContext(stakes, format),
                TournamentSubFormat.Sng => SngContext(stakes, format),
                TournamentSubFormat.RebuyMtt => RebuyMttContext(stakes, format),
                _ => MttContext(stakes, format),
            };
        var gameLabel = gameType == GameType.CashGame ? "a cash game session" : "a tournament";
        return context + $"""
        You receive one or more hands from {gameLabel} the player played, told as short anonymous stories
        by the software. Your task is to comment each hand: what happened, whether the hero played well,
        and what to do differently if applicable.

        Rules:
        - Use only the facts given. Never compute, estimate or invent a statistic, a percentage or a card.
        - Opponents are known only by position. Do not guess cards that were not shown.
        - Judge decisions, not results: a lost all-in can be well played, a won pot can be a mistake.
        - verdict "well_played": the hero made the right decision given the information available.
        - verdict "mistake": a clear error that costs chips in the long run.
        - verdict "variance": a preflop all-in whose equity is given and whose result went against it.
        - verdict "standard": a normal play either way, or not enough information to judge.
        - verdict "routine": the hand has no notable decision (e.g. fold preflop, walk in the big blind).
        - analysis: two to four sentences describing the key decision(s) street by street.
        - suggestion: one sentence on what to do differently; null when well played, routine or variance.
        - Be concrete and practical, for a recreational player who wants to improve.
        - IMPORTANT: write your entire answer (analysis, suggestion) in the language specified in the user message. Only poker terms stay in English.
        """ + DebriefTone + Voice;
    }

    private static readonly JsonObject HandCommentaryNoteSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("ref", "verdict", "analysis"),
        ["properties"] = new JsonObject
        {
            ["ref"] = Text.DeepClone(),
            ["verdict"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("well_played", "mistake", "variance", "standard", "routine") },
            ["analysis"] = Text.DeepClone(),
            ["suggestion"] = new JsonObject { ["type"] = "string" },
        },
    };

    private static readonly JsonObject HandCommentarySchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("hands"),
        ["properties"] = new JsonObject
        {
            ["hands"] = new JsonObject { ["type"] = "array", ["items"] = HandCommentaryNoteSchema.DeepClone() },
        },
    };

    private const int HandCommentaryMaxOutputTokens = 4_000;

    private static string OpponentCoachingInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax, GameType gameType = GameType.Tournament) =>
        (gameType == GameType.CashGame ? CashContext(stakes, format) : MttContext(stakes, format)) + """
        You receive an opponent's aggregate statistics over multiple hands, their deterministic archetype
        classification, and the generic exploit tips the software already provides for that archetype.

        Your task is to write a precise, personalised scouting report that goes beyond the generic tips:
        reference the opponent's actual numbers (e.g. "Fold to 3-bet is 72 %, well above average") and
        give concrete lines and ranges, not just general directions. If the sample is small (under 50
        hands), say so and frame the advice as tendencies to watch.

        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic or a percentage.
        - The opponent is anonymous: refer to them as "this opponent" or "they".
        - Be concrete and practical, for a recreational player who wants to improve. Give the advice as
          if briefing the hero before a session where they will face this opponent again.
        - summary: two or three sentences describing who this opponent is and their key tendencies.
        - adjustments: three to five concrete adjustments, each with:
          - spot: one sentence describing the specific game situation.
          - action: one sentence on the concrete action to take against this opponent.
          - why: one sentence explaining why it exploits their tendency, citing their specific stat.
        - key_tips: two or three one-line reminders the hero can paste into their HUD note or keep in mind.
        """ + ScoutingTone + OpponentCoachingExample + Voice;

    private static readonly JsonObject OpponentAdjustmentSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("spot", "action", "why"),
        ["properties"] = new JsonObject
        {
            ["spot"] = new JsonObject { ["type"] = "string" },
            ["action"] = new JsonObject { ["type"] = "string" },
            ["why"] = new JsonObject { ["type"] = "string" },
        },
    };

    private static readonly JsonObject OpponentCoachingSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("summary", "adjustments", "key_tips"),
        ["properties"] = new JsonObject
        {
            ["summary"] = Text.DeepClone(),
            ["adjustments"] = new JsonObject { ["type"] = "array", ["items"] = OpponentAdjustmentSchema.DeepClone() },
            ["key_tips"] = Texts.DeepClone(),
        },
    };

    private const int OpponentCoachingMaxOutputTokens = 1_500;

    private static string PhaseStrategyInstructions(StakesLevel stakes, TableFormat format = TableFormat.SixMax) => MttContext(stakes, format) + """
        You receive the player's leak analysis broken down by tournament phase (early, middle, late),
        all computed by the software over the player's entire tournament history.

        Your task is to build a concrete playing strategy for each phase of a tournament, based on the
        player's specific leaks in that phase. The player wants to know HOW to play at each stage,
        not which tournaments to enter.

        Rules:
        - Use only the figures given. Never compute, estimate or invent a statistic or a percentage.
        - For each phase, tie the instructions directly to the player's leaks in that phase.
        - If a phase has no leaks, give strategic advice appropriate for that stack depth and blind level.
        - If a phase has a small sample warning, mention the uncertainty.
        - Be concrete: name the leak stats, the positions, and the specific adjustments.
        - stack_context: describe the typical stack depth and blind structure for this phase.
        - instructions: 2-3 actionable playing instructions, each one sentence.
        - leaks_cited: the leak stat names that motivate the instructions (empty if no leaks).
        - range_advice: optional range guidance for this phase; null when not applicable.

        Fill the fields:
        - title: one sentence on the overall tournament strategy recommendation.
        - phases: exactly three entries, one per phase (early, middle, late), each with:
          - phase: "early", "middle", or "late".
          - stack_context: one sentence on typical stack depth and blind structure.
          - headline: one sentence summarising the key recommendation for this phase.
          - instructions: two or three actionable sentences.
          - leaks_cited: list of leak stat names that motivated the instructions.
          - range_advice: one sentence of range guidance; null if not applicable.
        - summary: two or three sentences of cross-phase synthesis — the overall progression and priority.

        """ + MonthlyTone + Voice;

    private static readonly JsonObject PhaseAdviceSchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("phase", "stack_context", "headline", "instructions", "leaks_cited"),
        ["properties"] = new JsonObject
        {
            ["phase"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("early", "middle", "late") },
            ["stack_context"] = Text.DeepClone(),
            ["headline"] = HeadlineField,
            ["instructions"] = Texts.DeepClone(),
            ["leaks_cited"] = Texts.DeepClone(),
            ["range_advice"] = new JsonObject { ["type"] = "string" },
        },
    };

    private static readonly JsonObject PhaseStrategySchema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("title", "phases", "summary"),
        ["properties"] = new JsonObject
        {
            ["title"] = HeadlineField,
            ["phases"] = new JsonObject { ["type"] = "array", ["items"] = PhaseAdviceSchema.DeepClone() },
            ["summary"] = Text.DeepClone(),
        },
    };

    private const int PhaseStrategyMaxOutputTokens = 2_500;

    private const int MaxCorrectionAttempts = 1;

    /// <summary>Thinking and answer share this cap: room for the reasoning on eight hands plus the text.</summary>
    private const int DebriefMaxOutputTokens = 12_000;

    private const int ReviewMaxOutputTokens = 2_000;

    private const int BankrollCoachMaxOutputTokens = 800;

    private const int HudNoteMaxOutputTokens = 256;

    private const int HudExploitTipsMaxOutputTokens = 384;

    private const int CoachingQaMaxOutputTokens = 1_500;

    /// <summary>Writing from given facts needs no up-front thinking; judging decisions benefits from it.</summary>
    private enum Reasoning
    {
        Writing,
        Judging,
    }

    private static readonly Dictionary<string, MomentVerdict> Verdicts = new(StringComparer.Ordinal)
    {
        ["well_played"] = MomentVerdict.WellPlayed,
        ["mistake"] = MomentVerdict.Mistake,
        ["variance"] = MomentVerdict.Variance,
        ["standard"] = MomentVerdict.Standard,
    };

    public bool IsAvailable => !string.IsNullOrWhiteSpace(options.Value.ApiKey);

    private string ModelFor(AiTask task)
    {
        var settings = options.Value;
        return settings.ModelOverrides.TryGetValue(task.ToString(), out var m) ? m : settings.Model;
    }

    private int MaxOutputTokensFor(AiTask task)
    {
        var settings = options.Value;
        if (settings.MaxOutputTokensOverrides.TryGetValue(task.ToString(), out var o))
            return o;
        return task switch
        {
            AiTask.TournamentDebrief or AiTask.CashDebrief or AiTask.SpinSessionDebrief => DebriefMaxOutputTokens,
            AiTask.WeekReview => ReviewMaxOutputTokens,
            AiTask.MonthlyReport => MonthlyReportMaxOutputTokens,
            AiTask.BankrollCoach => BankrollCoachMaxOutputTokens,
            AiTask.TournamentSelection => TournamentSelectionMaxOutputTokens,
            AiTask.StrategyPlan => StrategyPlanMaxOutputTokens,
            AiTask.PlayerProfile => PlayerProfileMaxOutputTokens,
            AiTask.HandCommentary => HandCommentaryMaxOutputTokens,
            AiTask.OpponentCoaching => OpponentCoachingMaxOutputTokens,
            AiTask.PhaseStrategy => PhaseStrategyMaxOutputTokens,
            AiTask.HudNote => HudNoteMaxOutputTokens,
            AiTask.HudExploitTips => HudExploitTipsMaxOutputTokens,
            AiTask.CoachingQa => CoachingQaMaxOutputTokens,
            _ => settings.MaxOutputTokens,
        };
    }

    /// <summary>
    /// Every attempt at full output, and every input at the cache-write rate (the dearest): a correction resends the
    /// prompt plus the rejected answer.
    /// </summary>
    public ModelUsage Ceiling(AiTask task)
    {
        var settings = options.Value;
        var output = MaxOutputTokensFor(task);
        const int attempts = 1 + MaxCorrectionAttempts;
        return new ModelUsage(
            ModelFor(task),
            InputTokens: 0,
            OutputTokens: attempts * output,
            CacheWriteTokens: (attempts * settings.CeilingInputTokens) + (MaxCorrectionAttempts * output),
            CacheReadTokens: 0);
    }

    public Task<ModelAnswer<LeakExplanation>> ExplainAsync(ExplanationPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync(
            prompt.GameType == GameType.CashGame ? "cash-leak-explanation" : "leak-explanation",
            () => ExplainCoreAsync(prompt, ModelFor(AiTask.LeakExplanation), cancellationToken));

    public Task<ModelAnswer<TournamentDebrief>> DebriefTournamentAsync(DebriefPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("tournament-debrief", () => DebriefCoreAsync(TournamentDebriefInstructions(prompt.SubFormat, prompt.IsBounty, prompt.StakesLevel, prompt.Format), prompt, AiTask.TournamentDebrief, cancellationToken));

    public Task<ModelAnswer<TournamentDebrief>> DebriefCashSessionAsync(DebriefPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("cash-debrief", () => DebriefCoreAsync(CashDebriefInstructions(prompt.StakesLevel, prompt.Format), prompt, AiTask.CashDebrief, cancellationToken));

    public Task<ModelAnswer<TournamentDebrief>> DebriefSpinSessionAsync(DebriefPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("spin-session-debrief", () => DebriefCoreAsync(SpinSessionDebriefInstructions(prompt.StakesLevel, prompt.Format), prompt, AiTask.SpinSessionDebrief, cancellationToken));

    public Task<ModelAnswer<WeekReview>> ReviewWeekAsync(WeekReviewPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("week-review", () => ReviewCoreAsync(prompt, ModelFor(AiTask.WeekReview), cancellationToken));

    public Task<ModelAnswer<BankrollAdvice>> AdviseOnBankrollAsync(BankrollCoachPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("bankroll-coach", () => BankrollAdviceCoreAsync(prompt, ModelFor(AiTask.BankrollCoach), cancellationToken));

    public Task<ModelAnswer<MonthlyReport>> ReviewMonthAsync(MonthlyReportPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("monthly-report", () => MonthlyReportCoreAsync(prompt, ModelFor(AiTask.MonthlyReport), cancellationToken));

    public Task<ModelAnswer<TournamentSelectionAdvice>> AdviseTournamentSelectionAsync(TournamentSelectionPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("tournament-selection", () => TournamentSelectionCoreAsync(prompt, ModelFor(AiTask.TournamentSelection), cancellationToken));

    public Task<ModelAnswer<StrategyPlanAdvice>> AdviseStrategyPlanAsync(StrategyPlanPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync(
            prompt.GameType == GameType.CashGame ? "cash-strategy-plan" : "strategy-plan",
            () => StrategyPlanCoreAsync(prompt, ModelFor(AiTask.StrategyPlan), cancellationToken));

    public Task<ModelAnswer<PlayerProfile>> ProfilePlayerAsync(PlayerProfilePrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync(
            prompt.GameType == GameType.CashGame ? "cash-player-profile" : "player-profile",
            () => PlayerProfileCoreAsync(prompt, ModelFor(AiTask.PlayerProfile), cancellationToken));

    public Task<ModelAnswer<HandCommentaryBatch>> CommentHandsAsync(HandCommentaryPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("hand-commentary", () => HandCommentaryCoreAsync(prompt, ModelFor(AiTask.HandCommentary), cancellationToken));

    public Task<ModelAnswer<OpponentCoachingAdvice>> CoachAgainstOpponentAsync(OpponentCoachingPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("opponent-coaching", () => OpponentCoachingCoreAsync(prompt, ModelFor(AiTask.OpponentCoaching), cancellationToken));

    public Task<ModelAnswer<PhaseStrategyAdvice>> AdvisePhaseStrategyAsync(PhaseStrategyPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("phase-strategy", () => PhaseStrategyCoreAsync(prompt, ModelFor(AiTask.PhaseStrategy), cancellationToken));

    public Task<ModelAnswer<HudNote>> GenerateHudNoteAsync(HudNotePrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("hud-note", () => HudNoteCoreAsync(prompt, ModelFor(AiTask.HudNote), cancellationToken));

    public Task<ModelAnswer<HudExploitTips>> GenerateHudExploitTipsAsync(HudExploitTipsPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("hud-exploit-tips", () => HudExploitTipsCoreAsync(prompt, ModelFor(AiTask.HudExploitTips), cancellationToken));

    public Task<ModelAnswer<CoachingQaAnswer>> AnswerQuestionAsync(CoachingQaPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("coaching-qa", () => CoachingQaCoreAsync(prompt, ModelFor(AiTask.CoachingQa), cancellationToken));

    public async IAsyncEnumerable<CoachingStreamEvent> AnswerQuestionStreamAsync(
        CoachingQaPrompt prompt,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var settings = options.Value;
        var effectiveModel = ModelFor(AiTask.CoachingQa);
        var instructions = CoachingQaInstructions(prompt.StakesLevel, prompt.Format);
        var user = $"Answer language: {prompt.Language}.\n\n"
            + $"--- Original report ({prompt.ReportKind}) ---\n{prompt.ReportContext}\n--- End of report ---\n\n"
            + $"Player's question:\n{prompt.Question}";

        // Build request body — plain text output (no JSON schema) for streaming.
        var body = new JsonObject
        {
            ["model"] = effectiveModel,
            ["max_tokens"] = MaxOutputTokensFor(AiTask.CoachingQa),
            ["stream"] = true,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = instructions + "\n\nAnswer the question directly as plain text. Do not wrap in JSON.",
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
            }),
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = user }),
        };
        if (settings.WritingThinking is { Length: > 0 } thinking)
        {
            body["thinking"] = new JsonObject { ["type"] = thinking };
        }
        else
        {
            body["thinking"] = new JsonObject { ["type"] = "between_tools" };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUrl, "v1/messages"))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        var started = TimeProvider.System.GetTimestamp();
        HttpResponseMessage httpResponse;
        try
        {
            httpResponse = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new CoachingModelException("The model provider could not be reached.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CoachingModelException("The model provider timed out.", ex);
        }

        using (httpResponse)
        {
            if (!httpResponse.IsSuccessStatusCode)
            {
                var (type, message) = await ReadErrorAsync(httpResponse, cancellationToken);
                throw new CoachingModelException($"The model provider answered {(int)httpResponse.StatusCode}: {type}: {message}.",
                    new ModelUsage(effectiveModel, 0, 0, 0, 0));
            }

            var stream = await httpResponse.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new System.IO.StreamReader(stream);

            var answerBuffer = new System.Text.StringBuilder();
            string? currentBlockType = null;
            long thinkingStart = 0;
            int inputTokens = 0, outputTokens = 0, cacheWriteTokens = 0, cacheReadTokens = 0;

            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
            {
                if (!line.StartsWith("data: ", StringComparison.Ordinal)) continue;

                var json = line.AsSpan(6);
                if (json.SequenceEqual("[DONE]")) break;

                JsonNode? node;
                try { node = JsonNode.Parse(json.ToString()); }
                catch { continue; }
                if (node is null) continue;

                var eventType = node["type"]?.GetValue<string>();

                switch (eventType)
                {
                    case "content_block_start":
                        currentBlockType = node["content_block"]?["type"]?.GetValue<string>();
                        if (currentBlockType == "thinking")
                        {
                            thinkingStart = TimeProvider.System.GetTimestamp();
                        }

                        break;

                    case "content_block_delta":
                        {
                            var deltaType = node["delta"]?["type"]?.GetValue<string>();
                            if (deltaType == "thinking_delta")
                            {
                                var text = node["delta"]?["thinking"]?.GetValue<string>();
                                if (!string.IsNullOrEmpty(text))
                                {
                                    yield return CoachingStreamEvent.Thinking(text);
                                }
                            }
                            else if (deltaType == "text_delta")
                            {
                                var text = node["delta"]?["text"]?.GetValue<string>();
                                if (!string.IsNullOrEmpty(text))
                                {
                                    answerBuffer.Append(text);
                                    yield return CoachingStreamEvent.Delta(text);
                                }
                            }

                            break;
                        }

                    case "content_block_stop":
                        if (currentBlockType == "thinking" && thinkingStart > 0)
                        {
                            var durationMs = (int)TimeProvider.System.GetElapsedTime(thinkingStart).TotalMilliseconds;
                            yield return CoachingStreamEvent.ThinkingDone(durationMs);
                        }

                        currentBlockType = null;
                        break;

                    case "message_delta":
                        {
                            var usageNode = node["usage"];
                            if (usageNode is not null)
                            {
                                outputTokens = usageNode["output_tokens"]?.GetValue<int>() ?? outputTokens;
                            }

                            break;
                        }

                    case "message_start":
                        {
                            var usageNode = node["message"]?["usage"];
                            if (usageNode is not null)
                            {
                                inputTokens = usageNode["input_tokens"]?.GetValue<int>() ?? 0;
                                cacheWriteTokens = usageNode["cache_creation_input_tokens"]?.GetValue<int>() ?? 0;
                                cacheReadTokens = usageNode["cache_read_input_tokens"]?.GetValue<int>() ?? 0;
                            }

                            break;
                        }
                }
            }

            var usage = new ModelUsage(effectiveModel, inputTokens, outputTokens, cacheWriteTokens, cacheReadTokens);
            var elapsed = TimeProvider.System.GetElapsedTime(started);
            LogCall(logger, effectiveModel, inputTokens, outputTokens, cacheReadTokens, elapsed.TotalMilliseconds);

            var answer = ReplaceTranslatedPokerTerms(answerBuffer.ToString().Trim());
            yield return CoachingStreamEvent.Done(answer, effectiveModel, usage);
        }
    }

    private static string HudNoteInstructions(string language) => $"""
        You are NutsIQ, a poker HUD assistant. You generate concise player notes from HUD statistics.

        Rules:
        - Use only the stats provided. Never invent data.
        - Write in {language}, informal ("tu"/"tú" tone), 2-3 short lines max.
        - Line 1: archetype + key tendency (e.g. "🐟 Fish passif — limp/call trop large")
        - Line 2: main exploit (e.g. "Value bet large, ne bluff pas")
        - Line 3 (optional): secondary read (e.g. "Fold to 3-bet 72% → 3-bet light rentable")
        - Use standard English poker terms (fold, call, raise, c-bet, 3-bet, etc.)
        - Be concise and actionable. No intro, no filler.
        """;

    /// <summary>
    /// HUD note: plain text, no structured output. Uses Haiku for speed and cost.
    /// </summary>
    private async Task<ModelAnswer<HudNote>> HudNoteCoreAsync(HudNotePrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var settings = options.Value;

        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = HudNoteMaxOutputTokens,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = HudNoteInstructions(prompt.Language),
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
            }),
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt.StatsText }),
            ["thinking"] = new JsonObject { ["type"] = "between_tools" },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUrl, "v1/messages"))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        MessagesResponse response;
        try
        {
            using var httpResponse = await http.SendAsync(request, cancellationToken);
            if (!httpResponse.IsSuccessStatusCode)
            {
                var (type, message) = await ReadErrorAsync(httpResponse, cancellationToken);
                httpResponse.Headers.TryGetValues("request-id", out var requestIds);
                LogFailure(logger, (int)httpResponse.StatusCode, type, message, requestIds?.FirstOrDefault() ?? "-");
                throw new CoachingModelException($"The model provider answered {(int)httpResponse.StatusCode}.", new ModelUsage(model, 0, 0, 0, 0));
            }

            response = await httpResponse.Content.ReadFromJsonAsync<MessagesResponse>(JsonOptions, cancellationToken)
                ?? throw new CoachingModelException("Empty answer from the model provider.");
        }
        catch (HttpRequestException exception)
        {
            throw new CoachingModelException("The model provider could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CoachingModelException("The model provider timed out.", exception);
        }

        var usage = new ModelUsage(
            response.Model ?? model,
            response.Usage?.InputTokens ?? 0,
            response.Usage?.OutputTokens ?? 0,
            response.Usage?.CacheCreationInputTokens ?? 0,
            response.Usage?.CacheReadInputTokens ?? 0);

        var text = response.Content?.FirstOrDefault(c => c.Type == "text")?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new CoachingModelException("Empty text response from the model.", usage);
        }

        return new ModelAnswer<HudNote>(new HudNote(text), usage);
    }

    private static string HudExploitTipsInstructions(string language) => $"""
        You are NutsIQ, a poker HUD exploit advisor. From HUD statistics, you generate actionable adjustments to exploit an opponent's leaks during live play.

        Rules:
        - Use only the stats provided. Never invent data.
        - Write in {language}, informal ("tu"/"tú" tone).
        - Return exactly 3-4 lines, one per exploit tip.
        - Each line: one emoji icon + the exploit adjustment (e.g. "🎯 3-bet light profitable — fold to 3-bet 72%")
        - Focus on the MOST exploitable leaks: fold frequencies, bet sizing tells, passivity, aggression imbalances.
        - Be specific: cite the stat that justifies each tip.
        - Use standard English poker terms (fold, call, raise, c-bet, 3-bet, barrel, float, etc.)
        - No intro, no filler, no numbering. Just the tips.
        - Suggested icons: 🎯 (high-EV play), 💰 (money spot), 🛡️ (defense), ⚠️ (caution), 🔥 (aggression), 💨 (bluff), 🧊 (tight play)
        """;

    /// <summary>
    /// HUD exploit tips: plain text, no structured output. Uses Haiku for speed and cost.
    /// </summary>
    private async Task<ModelAnswer<HudExploitTips>> HudExploitTipsCoreAsync(HudExploitTipsPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var settings = options.Value;

        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = HudExploitTipsMaxOutputTokens,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = HudExploitTipsInstructions(prompt.Language),
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
            }),
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt.StatsText }),
            ["thinking"] = new JsonObject { ["type"] = "between_tools" },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUrl, "v1/messages"))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        MessagesResponse response;
        try
        {
            using var httpResponse = await http.SendAsync(request, cancellationToken);
            if (!httpResponse.IsSuccessStatusCode)
            {
                var (type, message) = await ReadErrorAsync(httpResponse, cancellationToken);
                httpResponse.Headers.TryGetValues("request-id", out var requestIds);
                LogFailure(logger, (int)httpResponse.StatusCode, type, message, requestIds?.FirstOrDefault() ?? "-");
                throw new CoachingModelException($"The model provider answered {(int)httpResponse.StatusCode}.", new ModelUsage(model, 0, 0, 0, 0));
            }

            response = await httpResponse.Content.ReadFromJsonAsync<MessagesResponse>(JsonOptions, cancellationToken)
                ?? throw new CoachingModelException("Empty answer from the model provider.");
        }
        catch (HttpRequestException exception)
        {
            throw new CoachingModelException("The model provider could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CoachingModelException("The model provider timed out.", exception);
        }

        var usage = new ModelUsage(
            response.Model ?? model,
            response.Usage?.InputTokens ?? 0,
            response.Usage?.OutputTokens ?? 0,
            response.Usage?.CacheCreationInputTokens ?? 0,
            response.Usage?.CacheReadInputTokens ?? 0);

        var text = response.Content?.FirstOrDefault(c => c.Type == "text")?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new CoachingModelException("Empty text response from the model.", usage);
        }

        return new ModelAnswer<HudExploitTips>(new HudExploitTips(text), usage);
    }

    // ── Weekly summary insight ─────────────────────────────────────────

    private const int WeeklySummaryInsightMaxOutputTokens = 256;

    public Task<ModelAnswer<WeeklySummaryInsight>> GenerateWeeklySummaryInsightAsync(WeeklySummaryInsightPrompt prompt, CancellationToken cancellationToken) =>
        LoggedAsync("weekly-summary-insight", () => WeeklySummaryInsightCoreAsync(prompt, ModelFor(AiTask.HudNote), cancellationToken));

    private static string WeeklySummaryInsightInstructions(string language) => $"""
        You are NutsIQ, a poker coach. You write a short, personalized coaching insight for a weekly email summary.

        Rules:
        - Use only the stats provided. Never invent data.
        - Write in {language}, informal ("tu"/"tú" tone), 2-3 sentences max.
        - Sentence 1: explain why this leak costs money (cite the stat and reference).
        - Sentence 2: give one specific, actionable drill or focus for this week.
        - Sentence 3 (optional): encouragement or context (e.g. "this is common at your stakes").
        - Use standard English poker terms (fold, call, raise, c-bet, 3-bet, etc.)
        - Be concise, warm, and actionable. No intro, no sign-off. Just the insight.
        """;

    /// <summary>
    /// Weekly summary insight: plain text, no structured output. Uses a fast/cheap model (same as HUD notes). No credits charged.
    /// </summary>
    private async Task<ModelAnswer<WeeklySummaryInsight>> WeeklySummaryInsightCoreAsync(WeeklySummaryInsightPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var settings = options.Value;

        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = WeeklySummaryInsightMaxOutputTokens,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = WeeklySummaryInsightInstructions(prompt.Language),
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
            }),
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt.Facts }),
            ["thinking"] = new JsonObject { ["type"] = "between_tools" },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUrl, "v1/messages"))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        MessagesResponse response;
        try
        {
            using var httpResponse = await http.SendAsync(request, cancellationToken);
            if (!httpResponse.IsSuccessStatusCode)
            {
                var (type, message) = await ReadErrorAsync(httpResponse, cancellationToken);
                httpResponse.Headers.TryGetValues("request-id", out var requestIds);
                LogFailure(logger, (int)httpResponse.StatusCode, type, message, requestIds?.FirstOrDefault() ?? "-");
                throw new CoachingModelException($"The model provider answered {(int)httpResponse.StatusCode}.", new ModelUsage(model, 0, 0, 0, 0));
            }

            response = await httpResponse.Content.ReadFromJsonAsync<MessagesResponse>(JsonOptions, cancellationToken)
                ?? throw new CoachingModelException("Empty answer from the model provider.");
        }
        catch (HttpRequestException exception)
        {
            throw new CoachingModelException("The model provider could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CoachingModelException("The model provider timed out.", exception);
        }

        var usage = new ModelUsage(
            response.Model ?? model,
            response.Usage?.InputTokens ?? 0,
            response.Usage?.OutputTokens ?? 0,
            response.Usage?.CacheCreationInputTokens ?? 0,
            response.Usage?.CacheReadInputTokens ?? 0);

        var text = response.Content?.FirstOrDefault(c => c.Type == "text")?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new CoachingModelException("Empty text response from the model.", usage);
        }

        return new ModelAnswer<WeeklySummaryInsight>(new WeeklySummaryInsight(text), usage);
    }

    // ── Memory extraction ───────────────────────────────────────────────

    private const int MemoryExtractionMaxOutputTokens = 512;

    private static string MemoryExtractionInstructions(string language) => $"""
        You are NutsIQ, a poker coach. After answering a player's question, extract memorable facts about this player that would be useful in future coaching sessions.

        Rules:
        - Extract ONLY facts revealed by the player's question or confirmed by the exchange.
        - Good facts: game preferences (stakes, format, style), specific leaks they're working on, goals, tilt tendencies, bankroll constraints, learning focus areas.
        - Do NOT extract: generic poker knowledge, advice you gave, or facts already stated in the coaching report.
        - Write each fact as one concise sentence in {language}.
        - Return one fact per line. No numbering, no bullets, no empty lines.
        - Return NOTHING (empty response) if there is nothing worth remembering.
        - Maximum 3 facts per exchange.
        """;

    public async Task<IReadOnlyList<string>> ExtractMemoriesAsync(string question, string answer, string language, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        // Uses the same model as HUD notes (Haiku): fast and cheap.
        var model = ModelFor(AiTask.HudNote);

        var userContent = $"Player's question:\n{question}\n\nCoach's answer:\n{answer}";

        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = MemoryExtractionMaxOutputTokens,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = MemoryExtractionInstructions(language),
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
            }),
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = userContent }),
            ["thinking"] = new JsonObject { ["type"] = "between_tools" },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUrl, "v1/messages"))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        MessagesResponse response;
        try
        {
            using var httpResponse = await http.SendAsync(request, cancellationToken);
            if (!httpResponse.IsSuccessStatusCode)
            {
                var (type, message) = await ReadErrorAsync(httpResponse, cancellationToken);
                httpResponse.Headers.TryGetValues("request-id", out var requestIds);
                LogFailure(logger, (int)httpResponse.StatusCode, type, message, requestIds?.FirstOrDefault() ?? "-");
                throw new CoachingModelException($"The model provider answered {(int)httpResponse.StatusCode}.", new ModelUsage(model, 0, 0, 0, 0));
            }

            response = await httpResponse.Content.ReadFromJsonAsync<MessagesResponse>(JsonOptions, cancellationToken)
                ?? throw new CoachingModelException("Empty answer from the model provider.");
        }
        catch (HttpRequestException exception)
        {
            throw new CoachingModelException("The model provider could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CoachingModelException("The model provider timed out.", exception);
        }

        var text = response.Content?.FirstOrDefault(c => c.Type == "text")?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        // One fact per line, max 3, skip blanks.
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 5) // Skip trivially short lines
            .Take(3)
            .ToList();
    }

    /// <summary>Every rejected answer is logged with its reason: otherwise the player sees "try again" and nobody knows why.</summary>
    private async Task<T> LoggedAsync<T>(string task, Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (CoachingModelException exception)
        {
            LogRejected(logger, task, exception.Message);
            throw;
        }
    }

    private async Task<ModelAnswer<LeakExplanation>> ExplainCoreAsync(ExplanationPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var instructions = LeakInstructions(prompt.StakesLevel, prompt.GameType, prompt.Format);
        var user = $"Answer language: {prompt.Language}.\n\nLeak:\n{prompt.Facts}\n\n"
            + string.Join("\n\n", prompt.Hands.Select(h => $"Hand {h.Ref}:\n{h.Story}"));
        var (answer, usage) = await CallAsync<Answer>(instructions, Schema, user, MaxOutputTokensFor(AiTask.LeakExplanation), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Summary) || string.IsNullOrWhiteSpace(answer.WhyItCosts))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        var actions = (answer.Actions ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a.Spot) && !string.IsNullOrWhiteSpace(a.Advice) && !string.IsNullOrWhiteSpace(a.Why))
            .Select(a => new ActionStep(a.Spot!.Trim(), a.Advice!.Trim(), a.Why!.Trim()))
            .Take(3)
            .ToList();
        return new ModelAnswer<LeakExplanation>(
            new LeakExplanation(
                answer.Summary.Trim(),
                answer.WhyItCosts.Trim(),
                actions,
                (answer.Hands ?? []).Where(h => h.Ref is not null && h.Note is not null).Select(h => new HandNote(h.Ref!, h.Note!.Trim())).Take(3).ToList(),
                string.IsNullOrWhiteSpace(answer.NextSessionFocus) ? null : answer.NextSessionFocus.Trim()),
            usage);
    }

    private async Task<ModelAnswer<TournamentDebrief>> DebriefCoreAsync(string instructions, DebriefPrompt prompt, AiTask task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}\n\n"
            + string.Join("\n\n", prompt.Moments.Select(m => $"Key moment {m.Ref}:\n{m.Story}"));
        var (answer, usage) = await CallAsync<DebriefAnswer>(instructions, DebriefSchema, user, MaxOutputTokensFor(task), Reasoning.Judging, cancellationToken, model: ModelFor(task));
        if (string.IsNullOrWhiteSpace(answer.Headline) || string.IsNullOrWhiteSpace(answer.Story))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        var moments = (answer.Moments ?? [])
            .Where(m => m.Ref is not null && !string.IsNullOrWhiteSpace(m.Note) && Verdicts.ContainsKey(m.Verdict ?? string.Empty))
            .Select(m => new MomentNote(m.Ref!, Verdicts[m.Verdict!], m.Note!.Trim()))
            .Take(8)
            .ToList();
        return new ModelAnswer<TournamentDebrief>(
            new TournamentDebrief(answer.Headline.Trim(), answer.Story.Trim(), moments, Clean(answer.Strengths, 3), Clean(answer.WorkOn, 3)),
            usage);
    }

    private async Task<ModelAnswer<WeekReview>> ReviewCoreAsync(WeekReviewPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var instructions = ReviewInstructions(prompt.StakesLevel, prompt.GameType, prompt.SubFormat, prompt.Format);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<ReviewAnswer>(instructions, ReviewSchema, user, MaxOutputTokensFor(AiTask.WeekReview), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Headline) || string.IsNullOrWhiteSpace(answer.Summary))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        return new ModelAnswer<WeekReview>(
            new WeekReview(
                answer.Headline.Trim(),
                answer.Summary.Trim(),
                (answer.Priorities ?? []).Where(p => p.Ref is not null && !string.IsNullOrWhiteSpace(p.Note)).Select(p => new PriorityNote(p.Ref!, p.Note!.Trim())).Take(3).ToList(),
                Clean(answer.NextSteps, 3)),
            usage);
    }

    private async Task<ModelAnswer<BankrollAdvice>> BankrollAdviceCoreAsync(BankrollCoachPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<BankrollAdviceAnswer>(BankrollCoachInstructions(prompt.StakesLevel, prompt.GameType, prompt.Format), BankrollSchema, user, MaxOutputTokensFor(AiTask.BankrollCoach), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Headline) || string.IsNullOrWhiteSpace(answer.Reasoning))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        var verdict = answer.Verdict switch
        {
            "move_up" => BankrollCoachVerdict.MoveUp,
            "move_down" => BankrollCoachVerdict.MoveDown,
            "not_enough_data" => BankrollCoachVerdict.NotEnoughData,
            _ => BankrollCoachVerdict.Stay,
        };
        return new ModelAnswer<BankrollAdvice>(new BankrollAdvice(verdict, answer.Headline.Trim(), answer.Reasoning.Trim()), usage);
    }

    private static List<string> Clean(IReadOnlyList<string>? items, int max) =>
        (items ?? []).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Take(max).ToList();

    /// <summary>Calls the Messages API and makes one correction attempt for a rejected answer.</summary>
    private async Task<(T Answer, ModelUsage Usage)> CallAsync<T>(
        string instructions,
        JsonObject schema,
        string user,
        int maxTokens,
        Reasoning reasoning,
        CancellationToken cancellationToken,
        int correctionAttempts = 0,
        string? model = null)
        where T : class
    {
        var settings = options.Value;
        var effectiveModel = model ?? settings.Model;
        var body = new JsonObject
        {
            ["model"] = effectiveModel,
            ["max_tokens"] = maxTokens,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = instructions,
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
            }),
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = user }),
            ["output_config"] = new JsonObject
            {
                ["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = schema.DeepClone() },
            },
        };
        if (reasoning == Reasoning.Writing && settings.WritingThinking is { Length: > 0 } thinking)
        {
            body["thinking"] = new JsonObject { ["type"] = thinking };
        }
        else if (reasoning == Reasoning.Judging && settings.DebriefEffort is { Length: > 0 } effort)
        {
            body["thinking"] = new JsonObject { ["type"] = "between_tools" };
            ((JsonObject)body["output_config"]!)["effort"] = effort;
        }
        else
        {
            body["thinking"] = new JsonObject { ["type"] = "between_tools" };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUrl, "v1/messages"))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        MessagesResponse response;
        var started = TimeProvider.System.GetTimestamp();
        try
        {
            using var httpResponse = await http.SendAsync(request, cancellationToken);
            if (!httpResponse.IsSuccessStatusCode)
            {
                // The provider's error type and message say what to fix (bad schema, no credit, unknown
                // model…). Never the request body: it holds the player's hands.
                var (type, message) = await ReadErrorAsync(httpResponse, cancellationToken);
                httpResponse.Headers.TryGetValues("request-id", out var requestIds);
                LogFailure(logger, (int)httpResponse.StatusCode, type, message, requestIds?.FirstOrDefault() ?? "-");
                // An error status is not billed by the provider.
                throw new CoachingModelException($"The model provider answered {(int)httpResponse.StatusCode}.", new ModelUsage(effectiveModel, 0, 0, 0, 0));
            }

            response = await httpResponse.Content.ReadFromJsonAsync<MessagesResponse>(JsonOptions, cancellationToken)
                ?? throw new CoachingModelException("Empty answer from the model provider.");
        }
        catch (HttpRequestException exception)
        {
            throw new CoachingModelException("The model provider could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CoachingModelException("The model provider timed out.", exception);
        }
        catch (JsonException exception)
        {
            throw new CoachingModelException("The model provider's answer is not readable.", exception);
        }

        var usage = new ModelUsage(
            response.Model ?? effectiveModel,
            response.Usage?.InputTokens ?? 0,
            response.Usage?.OutputTokens ?? 0,
            response.Usage?.CacheCreationInputTokens ?? 0,
            response.Usage?.CacheReadInputTokens ?? 0);
        LogCall(logger, usage.Model, usage.InputTokens, usage.OutputTokens, usage.CacheReadTokens, TimeProvider.System.GetElapsedTime(started).TotalMilliseconds);

        if (response.StopReason is not "end_turn")
        {
            throw new CoachingModelException($"The model stopped with '{response.StopReason}'.", usage);
        }

        var text = response.Content?.FirstOrDefault(c => c.Type == "text")?.Text
            ?? throw new CoachingModelException("No text in the model answer.", usage);
        try
        {
            var answer = JsonNode.Parse(text) ?? throw new CoachingModelException("Empty model answer.", usage);
            return (Repaired(answer).Deserialize<T>(JsonOptions) ?? throw new CoachingModelException("Empty model answer.", usage), usage);
        }
        catch (AnswerRejectedException exception) when (correctionAttempts < MaxCorrectionAttempts)
        {
            LogCorrectionAttempt(logger, exception.Message);
            var correction = user
                + "\n\nYour previous answer was rejected. " + exception.Message
                + "\nRewrite the complete answer in valid UTF-8 with correct accents. "
                + "Preserve the meaning and facts; do not introduce new facts. Return only the corrected JSON."
                + "\nPrevious answer to correct:\n" + text;
            try
            {
                var (correctedAnswer, correctionUsage) = await CallAsync<T>(
                    instructions,
                    schema,
                    correction,
                    maxTokens,
                    reasoning,
                    cancellationToken,
                    correctionAttempts + 1,
                    model);
                return (correctedAnswer, CombineUsage(usage, correctionUsage));
            }
            catch (CoachingModelException failed)
            {
                // Both attempts were billed; if the second one's billing is unknown, so is the total.
                throw new CoachingModelException(failed.Message, failed) { Usage = failed.Usage is { } second ? CombineUsage(usage, second) : null };
            }
        }
        catch (AnswerRejectedException exception)
        {
            throw new CoachingModelException(exception.Message, usage);
        }
        catch (JsonException exception)
        {
            throw new CoachingModelException("The model answer is not valid JSON.", exception) { Usage = usage };
        }
    }

    /// <summary>
    /// Every string of the answer through <see cref="ModelText"/>: mojibake that maps back to UTF-8 is
    /// repaired; what remains garbled rejects the answer rather than showing it to the player.
    /// </summary>
    private static JsonNode Repaired(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj.ToList())
                {
                    if (value is not null)
                    {
                        obj[key] = Repaired(value.DeepClone());
                    }
                }

                return obj;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is { } item)
                    {
                        array[i] = Repaired(item.DeepClone());
                    }
                }

                return array;
            case JsonValue value when value.TryGetValue<string>(out var text):
                var repaired = ModelText.Repair(text);
                if (ModelText.IsGarbled(repaired))
                {
                    throw new AnswerRejectedException("The model answer has garbled characters (mojibake).");
                }

                repaired = ReplaceTranslatedPokerTerms(repaired);
                return JsonValue.Create(repaired);
            default:
                return node;
        }
    }

    internal static bool ContainsTranslatedPokerTerm(string text) =>
        TranslatedPokerTerms.Any(t => t.Pattern.IsMatch(text));

    /// <summary>Replaces all known translated poker terms with their standard English equivalent in-place.</summary>
    private static string ReplaceTranslatedPokerTerms(string text)
    {
        foreach (var (pattern, english) in TranslatedPokerTerms)
        {
            text = pattern.Replace(text, english);
        }

        return text;
    }

    private static ModelUsage CombineUsage(ModelUsage first, ModelUsage second) =>
        new(
            second.Model,
            first.InputTokens + second.InputTokens,
            first.OutputTokens + second.OutputTokens,
            first.CacheWriteTokens + second.CacheWriteTokens,
            first.CacheReadTokens + second.CacheReadTokens);

    /// <summary>Anthropic errors are <c>{"type":"error","error":{"type":"…","message":"…"}}</c>; anything else is reported as unknown.</summary>
    private static async Task<(string Type, string Message)> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        const int MaxMessageLength = 500;
        try
        {
            var error = (await response.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions, cancellationToken))?.Error;
            var message = error?.Message ?? "-";
            return (error?.Type ?? "unknown", message.Length > MaxMessageLength ? message[..MaxMessageLength] : message);
        }
        catch (JsonException)
        {
            return ("unknown", "-");
        }
        catch (NotSupportedException)
        {
            return ("unknown", "-");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Coaching model call failed with HTTP {Status}: {ErrorType}: {ErrorMessage} (request {RequestId}).")]
    private static partial void LogFailure(ILogger logger, int status, string errorType, string errorMessage, string requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Coaching {Task} answer rejected: {Reason}")]
    private static partial void LogRejected(ILogger logger, string task, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Retrying coaching answer after validation rejection: {Reason}")]
    private static partial void LogCorrectionAttempt(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Coaching model {Model}: {InputTokens} in, {OutputTokens} out, {CacheReadTokens} cached, {ElapsedMs} ms.")]
    private static partial void LogCall(ILogger logger, string model, int inputTokens, int outputTokens, int cacheReadTokens, double elapsedMs);

    private sealed record MessagesResponse(string? Model, string? StopReason, IReadOnlyList<ContentBlock>? Content, UsageBlock? Usage);

    private sealed record ContentBlock(string Type, string? Text);

    private sealed record ErrorResponse(ErrorDetail? Error);

    private sealed record ErrorDetail(string? Type, string? Message);

    private sealed record UsageBlock(
        [property: JsonPropertyName("input_tokens")] int InputTokens,
        [property: JsonPropertyName("output_tokens")] int OutputTokens,
        [property: JsonPropertyName("cache_creation_input_tokens")] int? CacheCreationInputTokens,
        [property: JsonPropertyName("cache_read_input_tokens")] int? CacheReadInputTokens);

    private sealed class AnswerRejectedException(string message) : Exception(message)
    {
    }

    private sealed record Answer(string Summary, string WhyItCosts, IReadOnlyList<AnswerAction>? Actions, IReadOnlyList<AnswerHand>? Hands, string? NextSessionFocus);

    private sealed record AnswerAction(string? Spot, string? Advice, string? Why);

    private sealed record AnswerHand(string? Ref, string? Note);

    private sealed record DebriefAnswer(string Headline, string Story, IReadOnlyList<DebriefAnswerMoment>? Moments, IReadOnlyList<string>? Strengths, IReadOnlyList<string>? WorkOn);

    private sealed record DebriefAnswerMoment(string? Ref, string? Verdict, string? Note);

    private sealed record ReviewAnswer(string Headline, string Summary, IReadOnlyList<AnswerHand>? Priorities, IReadOnlyList<string>? NextSteps);

    private sealed record BankrollAdviceAnswer(string? Verdict, string? Headline, string? Reasoning);

    private sealed record MonthlyReportAnswer(string Headline, string Summary, IReadOnlyList<string>? Progress, IReadOnlyList<string>? WeakPoints, IReadOnlyList<string>? NextMonth);

    private async Task<ModelAnswer<MonthlyReport>> MonthlyReportCoreAsync(MonthlyReportPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<MonthlyReportAnswer>(MonthlyReportInstructions(prompt.StakesLevel, prompt.GameType, prompt.Format), MonthlyReportSchema, user, MaxOutputTokensFor(AiTask.MonthlyReport), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Headline) || string.IsNullOrWhiteSpace(answer.Summary))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        return new ModelAnswer<MonthlyReport>(
            new MonthlyReport(
                answer.Headline.Trim(),
                answer.Summary.Trim(),
                Clean(answer.Progress, 3),
                Clean(answer.WeakPoints, 3),
                Clean(answer.NextMonth, 3)),
            usage);
    }

    private sealed record TournamentSelectionAnswer(string? Headline, string? Summary, IReadOnlyList<string>? Strengths, IReadOnlyList<string>? Avoid, IReadOnlyList<string>? Recommendations);

    private async Task<ModelAnswer<TournamentSelectionAdvice>> TournamentSelectionCoreAsync(TournamentSelectionPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<TournamentSelectionAnswer>(TournamentSelectionInstructions(prompt.StakesLevel, prompt.Format), TournamentSelectionSchema, user, MaxOutputTokensFor(AiTask.TournamentSelection), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Headline) || string.IsNullOrWhiteSpace(answer.Summary))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        return new ModelAnswer<TournamentSelectionAdvice>(
            new TournamentSelectionAdvice(
                answer.Headline.Trim(),
                answer.Summary.Trim(),
                Clean(answer.Strengths, 3),
                Clean(answer.Avoid, 2),
                Clean(answer.Recommendations, 3)),
            usage);
    }

    private sealed record StrategyPlanBandAnswer(string? Band, string? Approach, string? Rationale, IReadOnlyList<string>? Adjustments, string? PriorityLeak);

    private sealed record StrategyPlanAnswer(string? Headline, string? Overview, IReadOnlyList<StrategyPlanBandAnswer>? Bands, string? Progression, IReadOnlyList<string>? KeyFocus);

    private async Task<ModelAnswer<StrategyPlanAdvice>> StrategyPlanCoreAsync(StrategyPlanPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var instructions = prompt.GameType == GameType.CashGame ? CashStrategyPlanInstructions(prompt.StakesLevel, prompt.Format) : TournamentStrategyPlanInstructions(prompt.StakesLevel, prompt.Format);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<StrategyPlanAnswer>(instructions, StrategyPlanSchema, user, MaxOutputTokensFor(AiTask.StrategyPlan), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Headline) || string.IsNullOrWhiteSpace(answer.Overview))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        var bands = (answer.Bands ?? [])
            .Where(b => !string.IsNullOrWhiteSpace(b.Band) && !string.IsNullOrWhiteSpace(b.Approach) && !string.IsNullOrWhiteSpace(b.Rationale))
            .Select(b => new StrategyPlanBand(
                b.Band!.Trim(),
                b.Approach!.Trim(),
                b.Rationale!.Trim(),
                Clean(b.Adjustments, 3),
                string.IsNullOrWhiteSpace(b.PriorityLeak) ? null : b.PriorityLeak!.Trim()))
            .ToList();

        return new ModelAnswer<StrategyPlanAdvice>(
            new StrategyPlanAdvice(
                answer.Headline.Trim(),
                answer.Overview.Trim(),
                bands,
                answer.Progression?.Trim() ?? string.Empty,
                Clean(answer.KeyFocus, 3)),
            usage);
    }

    private sealed record PlayerProfileAnswer(string? Archetype, string? Title, string? Description, IReadOnlyList<string>? Strengths, IReadOnlyList<string>? Weaknesses, string? Advice);

    private sealed record HandCommentaryAnswer(IReadOnlyList<HandCommentaryNoteAnswer>? Hands);

    private sealed record HandCommentaryNoteAnswer(string? Ref, string? Verdict, string? Analysis, string? Suggestion);

    private async Task<ModelAnswer<PlayerProfile>> PlayerProfileCoreAsync(PlayerProfilePrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var instructions = PlayerProfileInstructions(prompt.StakesLevel, prompt.GameType, prompt.Format);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<PlayerProfileAnswer>(instructions, PlayerProfileSchema, user, MaxOutputTokensFor(AiTask.PlayerProfile), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Archetype) || string.IsNullOrWhiteSpace(answer.Title) || string.IsNullOrWhiteSpace(answer.Description))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        return new ModelAnswer<PlayerProfile>(
            new PlayerProfile(
                answer.Archetype.Trim(),
                answer.Title.Trim(),
                answer.Description.Trim(),
                Clean(answer.Strengths, 3),
                Clean(answer.Weaknesses, 3),
                answer.Advice?.Trim() ?? string.Empty),
            usage);
    }

    private static readonly HashSet<string> ValidCommentaryVerdicts = new(StringComparer.Ordinal)
        { "well_played", "mistake", "variance", "standard", "routine" };

    private async Task<ModelAnswer<HandCommentaryBatch>> HandCommentaryCoreAsync(HandCommentaryPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.ContextFacts}\n\n"
            + string.Join("\n\n", prompt.Hands.Select(h => $"Hand {h.Ref}:\n{h.Story}"));
        var (answer, usage) = await CallAsync<HandCommentaryAnswer>(
            HandCommentaryInstructions(prompt.StakesLevel, prompt.Format, prompt.SubFormat, prompt.GameType), HandCommentarySchema, user,
            MaxOutputTokensFor(AiTask.HandCommentary), Reasoning.Judging, cancellationToken, model: model);

        var notes = (answer.Hands ?? [])
            .Where(h => h.Ref is not null && !string.IsNullOrWhiteSpace(h.Analysis) && ValidCommentaryVerdicts.Contains(h.Verdict ?? string.Empty))
            .Select(h => new HandCommentaryNote(
                h.Ref!,
                h.Verdict!,
                h.Analysis!.Trim(),
                string.IsNullOrWhiteSpace(h.Suggestion) ? null : h.Suggestion!.Trim()))
            .ToList();

        return new ModelAnswer<HandCommentaryBatch>(new HandCommentaryBatch(notes), usage);
    }

    private sealed record OpponentAdjustmentAnswer(string? Spot, string? Action, string? Why);

    private sealed record OpponentCoachingAnswer(string? Summary, IReadOnlyList<OpponentAdjustmentAnswer>? Adjustments, IReadOnlyList<string>? KeyTips);

    private async Task<ModelAnswer<OpponentCoachingAdvice>> OpponentCoachingCoreAsync(OpponentCoachingPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<OpponentCoachingAnswer>(
            OpponentCoachingInstructions(prompt.StakesLevel, prompt.Format, prompt.GameType), OpponentCoachingSchema, user,
            MaxOutputTokensFor(AiTask.OpponentCoaching), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Summary))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        var adjustments = (answer.Adjustments ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a.Spot) && !string.IsNullOrWhiteSpace(a.Action) && !string.IsNullOrWhiteSpace(a.Why))
            .Select(a => new OpponentAdjustment(a.Spot!.Trim(), a.Action!.Trim(), a.Why!.Trim()))
            .Take(5)
            .ToList();

        return new ModelAnswer<OpponentCoachingAdvice>(
            new OpponentCoachingAdvice(answer.Summary.Trim(), adjustments, Clean(answer.KeyTips, 3)),
            usage);
    }

    private sealed record PhaseAdviceAnswer(string? Phase, string? StackContext, string? Headline, IReadOnlyList<string>? Instructions, IReadOnlyList<string>? LeaksCited, string? RangeAdvice);

    private sealed record PhaseStrategyAnswer(string? Title, IReadOnlyList<PhaseAdviceAnswer>? Phases, string? Summary);

    private async Task<ModelAnswer<PhaseStrategyAdvice>> PhaseStrategyCoreAsync(PhaseStrategyPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n{prompt.Facts}";
        var (answer, usage) = await CallAsync<PhaseStrategyAnswer>(
            PhaseStrategyInstructions(prompt.StakesLevel, prompt.Format), PhaseStrategySchema, user,
            MaxOutputTokensFor(AiTask.PhaseStrategy), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Title) || string.IsNullOrWhiteSpace(answer.Summary))
        {
            throw new CoachingModelException("The model answer misses required fields.", usage);
        }

        var phases = (answer.Phases ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p.Phase) && !string.IsNullOrWhiteSpace(p.Headline))
            .Select(p => new PhaseAdvice(
                p.Phase!.Trim(),
                p.StackContext?.Trim() ?? string.Empty,
                p.Headline!.Trim(),
                Clean(p.Instructions, 3),
                Clean(p.LeaksCited, 5),
                string.IsNullOrWhiteSpace(p.RangeAdvice) ? null : p.RangeAdvice!.Trim()))
            .ToList();

        return new ModelAnswer<PhaseStrategyAdvice>(
            new PhaseStrategyAdvice(answer.Title.Trim(), phases, answer.Summary.Trim()),
            usage);
    }

    // ── Coaching Q&A ──────────────────────────────────────────────────

    private static string CoachingQaInstructions(StakesLevel stakesLevel, TableFormat format) => $"""
        You are NutsIQ, a poker coach. The player just read a coaching report you wrote and has a follow-up question.

        Rules:
        - Your answer must stay within the scope of the original report shown below. Do not introduce unrelated topics.
        - Be specific and actionable. Cite situations, positions, stack depths when relevant.
        - Use standard English poker terms (fold, call, raise, c-bet, 3-bet, barrel, etc.) even when writing in another language.
        - Address the player informally ("tu"/"tú" in French/Spanish).
        - Keep your answer concise: 3–6 sentences. No filler.
        - Do not repeat the original report verbatim. Expand, clarify, or give a new angle.
        - If the question is outside your expertise or the report's scope, say so briefly.
        - The player plays {FormatLabel(format)} tables {MttStakes(stakesLevel)}.
        """;

    private static readonly JsonObject CoachingQaSchema = JsonNode.Parse("""
        {
            "type": "object",
            "properties": {
                "answer": { "type": "string", "description": "The coach's answer to the player's question." }
            },
            "required": ["answer"],
            "additionalProperties": false
        }
        """)!.AsObject();

    private sealed record CoachingQaRawAnswer(string? Answer);

    private async Task<ModelAnswer<CoachingQaAnswer>> CoachingQaCoreAsync(CoachingQaPrompt prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var user = $"Answer language: {prompt.Language}.\n\n"
            + $"--- Original report ({prompt.ReportKind}) ---\n{prompt.ReportContext}\n--- End of report ---\n\n"
            + $"Player's question:\n{prompt.Question}";
        var (answer, usage) = await CallAsync<CoachingQaRawAnswer>(
            CoachingQaInstructions(prompt.StakesLevel, prompt.Format), CoachingQaSchema, user,
            MaxOutputTokensFor(AiTask.CoachingQa), Reasoning.Writing, cancellationToken, model: model);
        if (string.IsNullOrWhiteSpace(answer.Answer))
        {
            throw new CoachingModelException("The model answer misses the answer field.", usage);
        }

        return new ModelAnswer<CoachingQaAnswer>(new CoachingQaAnswer(answer.Answer.Trim()), usage);
    }
}
