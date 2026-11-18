using PokerCoach.Application.Coaching;
using PokerCoach.Application.Identity;
using PokerCoach.Application.Leaks;
using PokerCoach.Application.Statistics;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Notifications;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Progress;

namespace PokerCoach.Application.Notifications;

/// <summary>
/// Sends a personalized weekly AI summary email to every opted-in user who played ≥30 hands last week.
/// Stats are template-based; the AI generates a short 2-3 sentence insight on the top leak.
/// Idempotent: safe to call more than once in the same week.
/// </summary>
public sealed class WeeklySummaryService(
    IWeeklySummaryStore summaries,
    IUserAccountStore users,
    IStatisticsReadStore stats,
    ILeakService leaks,
    ICoachingModel coaching,
    IEmailSender email,
    IActiveUserStore activeUsers,
    TimeProvider time)
{
    public const int MinHands = 30;

    /// <summary>Result of one user's summary attempt.</summary>
    public sealed record UserResult(Guid UserId, bool Sent, string? Error = null);

    /// <param name="baseUrl">The web app's public URL (trailing slash).</param>
    /// <returns>Per-user results for diagnostics.</returns>
    public async Task<IReadOnlyList<UserResult>> SendAsync(Uri baseUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);

        var now = time.GetUtcNow();
        var weekStart = WeeklyPlanner.WeekStart(now);
        var prevWeekStart = weekStart.AddDays(-7);

        var userIds = await activeUsers.ListActiveUserIdsAsync(cancellationToken);
        var results = new List<UserResult>();

        foreach (var userId in userIds)
        {
            try
            {
                if (await summaries.ExistsAsync(userId, weekStart, cancellationToken))
                {
                    continue;
                }

                var user = await users.FindByIdAsync(userId, cancellationToken);
                if (user is null || string.IsNullOrWhiteSpace(user.Email) || !user.EmailWeeklySummary || user.IsBanned)
                {
                    continue;
                }

                // Count hands this week.
                var weekFrom = WeeklyPlanner.Start(weekStart);
                var weekTo = WeeklyPlanner.Start(weekStart.AddDays(7));
                var filter = new StatisticsFilter(weekFrom, weekTo, null, null);
                var formats = await stats.CountByFormatAsync(userId, filter, HeroHandFacts.Version, cancellationToken);
                var totalHands = formats.HeadsUp + formats.SuperShortHanded + formats.SixMax + formats.FullRing;

                if (totalHands < MinHands)
                {
                    continue;
                }

                // Compute this week's stats.
                var format = formats.Busiest;
                var positionFilter = filter with { Format = format, MinStackBigBlinds = 15m };
                var groups = await stats.CountByPositionAsync(userId, positionFilter, HeroHandFacts.Version, cancellationToken);
                var overall = groups.Aggregate(HeroStatCounts.Zero, (total, g) => total.Add(g.Counts));
                var bb100 = overall.Hands > 0 ? Math.Round(overall.NetBigBlinds / overall.Hands * 100m, 2) : (decimal?)null;

                // Previous week's BB/100 for trend.
                var prevFrom = WeeklyPlanner.Start(prevWeekStart);
                var prevFilter = new StatisticsFilter(prevFrom, weekFrom, 15m, null, Format: format);
                var prevGroups = await stats.CountByPositionAsync(userId, prevFilter, HeroHandFacts.Version, cancellationToken);
                var prevOverall = prevGroups.Aggregate(HeroStatCounts.Zero, (total, g) => total.Add(g.Counts));
                var prevBb100 = prevOverall.Hands >= MinHands ? Math.Round(prevOverall.NetBigBlinds / prevOverall.Hands * 100m, 2) : (decimal?)null;

                // Top leak this week.
                Leak? topLeak = null;
                try
                {
                    var leakAnalysis = await leaks.GetAsync(userId, format, weekFrom, weekTo, user.StakesLevel, cancellationToken);
                    topLeak = leakAnalysis.Report.Leaks
                        .Where(l => l.Confidence == LeakConfidence.Confirmed)
                        .OrderByDescending(l => Math.Abs(l.Rate - (l.Direction == LeakDirection.TooHigh ? l.Range.Max : l.Range.Min)))
                        .FirstOrDefault();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Leak detection failure is non-fatal: the email still has stats.
                }

                // AI insight (graceful degradation: email sends without it on failure).
                string? aiInsight = null;
                if (topLeak is not null && coaching.IsAvailable)
                {
                    try
                    {
                        var facts = BuildInsightFacts(totalHands, bb100, topLeak, user.PreferredLanguage);
                        var prompt = new WeeklySummaryInsightPrompt(user.PreferredLanguage, facts, user.StakesLevel, format);
                        var result = await coaching.GenerateWeeklySummaryInsightAsync(prompt, cancellationToken);
                        aiInsight = result.Value.Insight;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // AI failure is non-fatal: the email still has stats + leak.
                    }
                }

                var dashboardLink = new Uri(baseUrl, "leaks").ToString();
                var leaksLink = new Uri(baseUrl, "leaks").ToString();
                var unsubscribeLink = new Uri(baseUrl, $"settings?unsubscribe=weekly-summary&uid={userId}").ToString();

                var message = WeeklySummaryEmail.Build(
                    user.Email,
                    user.PreferredLanguage,
                    totalHands,
                    bb100,
                    prevBb100,
                    topLeak is not null ? FormatLeakName(topLeak.Stat) : null,
                    topLeak?.Rate,
                    topLeak?.Range.Min,
                    topLeak?.Range.Max,
                    aiInsight,
                    dashboardLink,
                    leaksLink,
                    unsubscribeLink);

                await email.SendAsync(message, cancellationToken);
                await summaries.AddAsync(WeeklySummary.Create(userId, weekStart, time.GetUtcNow()), cancellationToken);
                await summaries.SaveChangesAsync(cancellationToken);
                results.Add(new UserResult(userId, true));

                // Small delay between emails to avoid Brevo rate limits.
                await Task.Delay(100, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results.Add(new UserResult(userId, false, ex.Message));
            }
        }

        return results;
    }

    private static string BuildInsightFacts(int hands, decimal? bb100, Leak topLeak, string language)
    {
        var resultPart = bb100 is { } r ? $"{(r >= 0 ? "+" : "")}{r:F1} BB/100" : "unknown";
        var leakPart = $"{FormatLeakName(topLeak.Stat)}: {topLeak.Rate * 100:F1}% (reference: {topLeak.Range.Min * 100:F1}%–{topLeak.Range.Max * 100:F1}%), direction: {topLeak.Direction}";
        return $"Hands: {hands}. Result: {resultPart}. Top leak: {leakPart}. Language: {language}.";
    }

    internal static string FormatLeakName(LeakStat stat) => stat switch
    {
        LeakStat.Vpip => "VPIP",
        LeakStat.Pfr => "PFR",
        LeakStat.VpipPfrGap => "VPIP-PFR Gap",
        LeakStat.Rfi => "RFI",
        LeakStat.Limp => "Limp",
        LeakStat.Steal => "Steal",
        LeakStat.ThreeBet => "3-Bet",
        LeakStat.FoldToThreeBet => "Fold to 3-Bet",
        LeakStat.CbetFlop => "C-Bet Flop",
        LeakStat.WentToShowdown => "WTSD",
        LeakStat.WonAtShowdown => "W$SD",
        LeakStat.FoldToCbetFlop => "Fold to C-Bet Flop",
        LeakStat.CbetTurn => "C-Bet Turn",
        LeakStat.CheckRaiseFlop => "Check-Raise Flop",
        LeakStat.WonWhenSawFlop => "W$SF",
        LeakStat.PostflopAggression => "Postflop Aggression",
        LeakStat.FoldToCbetTurn => "Fold to C-Bet Turn",
        LeakStat.DonkBetFlop => "Donk Bet Flop",
        LeakStat.ProbeBetTurn => "Probe Bet Turn",
        LeakStat.Squeeze => "Squeeze",
        LeakStat.CbetRiver => "C-Bet River",
        LeakStat.FoldToCbetRiver => "Fold to C-Bet River",
        _ => stat.ToString(),
    };
}
