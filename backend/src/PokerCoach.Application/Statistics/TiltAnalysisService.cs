using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Statistics;

/// <summary>
/// Orchestrates tilt analysis for cash sessions, tournaments and Spin sessions: loads the session's hand facts
/// and the player's overall baseline, then delegates to <see cref="TiltEngine"/>.
/// The result is computed on-demand (no persistence) — it is deterministic and cheap to recompute.
/// </summary>
public sealed class TiltAnalysisService(
    ICashSessionReadStore cashStore,
    ITournamentReadStore tournamentReadStore,
    ITournamentDetailStore tournamentStore,
    IStatisticsReadStore statisticsStore)
{
    /// <summary>
    /// Computes the tilt analysis for a cash session. Returns null when the session is not found
    /// or has fewer than <see cref="TiltEngine.MinSessionHands"/> hands.
    /// </summary>
    public async Task<TiltAnalysis?> AnalyzeCashSessionAsync(
        Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        // 1. Load all cash hands and group by session to find the target.
        var allHands = await cashStore.ListSessionHandsAsync(
            userId, null, null, HeroHandFacts.Version, cancellationToken);

        var sessionHands = FindSessionHands(allHands, sessionId);
        if (sessionHands is null || sessionHands.Count < TiltEngine.MinSessionHands)
            return null;

        // 2. Load facts and baseline in parallel (independent queries, each creates its own DbContext).
        var from = sessionHands[0].StartedAt;
        var to = sessionHands[^1].StartedAt.AddSeconds(1);
        var factsTask = cashStore.GetSessionFactsAsync(
            userId, from, to, HeroHandFacts.Version, cancellationToken);
        var baselineTask = cashStore.GetOverallCashStatsAsync(
            userId, HeroHandFacts.Version, cancellationToken);
        await Task.WhenAll(factsTask, baselineTask);

        var facts = await factsTask;
        if (facts.Count < TiltEngine.MinSessionHands)
            return null;

        var baseline = await baselineTask;

        // 4. Run the tilt engine.
        return TiltEngine.Analyze(facts, baseline);
    }

    /// <summary>
    /// Computes the tilt analysis for a tournament. Returns null when the tournament is not found
    /// or has fewer than <see cref="TiltEngine.MinSessionHands"/> hands with computed facts.
    /// </summary>
    public async Task<TiltAnalysis?> AnalyzeTournamentAsync(
        Guid userId, Guid tournamentId, CancellationToken cancellationToken)
    {
        var tournament = await tournamentStore.FindAsync(userId, tournamentId, cancellationToken);
        if (tournament is null) return null;

        var rows = await tournamentStore.GetHandsAsync(tournamentId, HeroHandFacts.Version, cancellationToken);
        var facts = rows
            .Where(r => r.Facts is not null)
            .Select(r => r.Facts!)
            .ToList();

        if (facts.Count < TiltEngine.MinSessionHands) return null;

        // Use the player's overall tournament stats as the behavior baseline.
        var filter = new StatisticsFilter(null, null, null, null);
        var groups = await statisticsStore.CountByPositionAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var baseline = groups.Aggregate(HeroStatCounts.Zero, (acc, g) => acc.Add(g.Counts));

        return TiltEngine.Analyze(facts, baseline);
    }

    /// <summary>
    /// Computes the tilt analysis for a Spin session (a group of Spin tournaments played in one sitting).
    /// Returns null when the session is not found or has fewer than <see cref="TiltEngine.MinSessionHands"/> hands.
    /// </summary>
    public async Task<TiltAnalysis?> AnalyzeSpinSessionAsync(
        Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        // 1. Rebuild the session grouping to find the target session's tournaments.
        var allSpins = await tournamentReadStore.ListAsync(userId, null, null, cancellationToken, subFormat: TournamentSubFormat.Spin);
        var ordered = allSpins.OrderBy(f => f.StartedAt ?? DateTimeOffset.MaxValue).ToList();
        var sessions = SpinSessionService.GroupSessions(ordered);
        var session = sessions.FirstOrDefault(s => s.Id == sessionId);
        if (session is null) return null;

        // 2. Collect the tournament IDs in this session.
        var sessionSpins = ordered
            .Where(f => f.StartedAt >= session.StartedAt && f.StartedAt <= session.EndedAt.AddMinutes(1))
            .Select(f => f.Id)
            .ToList();

        // 3. Load all hand facts across the session's tournaments.
        var allFacts = new List<HeroHandFacts>();
        foreach (var tournamentId in sessionSpins)
        {
            var rows = await tournamentStore.GetHandsAsync(tournamentId, HeroHandFacts.Version, cancellationToken);
            allFacts.AddRange(rows.Where(r => r.Facts is not null).Select(r => r.Facts!));
        }

        if (allFacts.Count < TiltEngine.MinSessionHands) return null;

        // 4. Baseline from overall stats.
        var filter = new StatisticsFilter(null, null, null, null);
        var groups = await statisticsStore.CountByPositionAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
        var baseline = groups.Aggregate(HeroStatCounts.Zero, (acc, g) => acc.Add(g.Counts));

        return TiltEngine.Analyze(allFacts, baseline);
    }

    /// <summary>Finds the hands belonging to a session, using the same 30-minute gap grouping as <see cref="CashSessionService"/>.</summary>
    private static List<CashHandSummary>? FindSessionHands(IReadOnlyList<CashHandSummary> hands, Guid sessionId)
    {
        List<CashHandSummary>? current = null;

        for (var i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            var isNew = i == 0 || hand.StartedAt - hands[i - 1].StartedAt > CashSessionGap.Max;

            if (isNew)
            {
                // The target session was the previous group — return it.
                if (current is not null)
                    return current;

                if (hand.HandId == sessionId)
                    current = [];
            }

            current?.Add(hand);
        }

        return current;
    }
}
