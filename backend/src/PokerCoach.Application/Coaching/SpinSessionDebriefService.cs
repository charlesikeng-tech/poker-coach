using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PokerCoach.Application.Hands;
using PokerCoach.Application.Tournaments;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.Domain.Poker.Leaks;
using PokerCoach.Domain.Poker.Ranges;
using PokerCoach.Domain.Tournaments;

namespace PokerCoach.Application.Coaching;

/// <summary>A key moment in a Spin session: a hand with a large stack impact.</summary>
public sealed record SpinDebriefMoment(
    string Ref,
    Guid HandId,
    Guid TournamentId,
    PokerPosition? Position,
    string? HeroCards,
    decimal StackInBigBlinds,
    decimal NetBigBlinds);

public sealed record SpinDebriefReport(TournamentDebrief Debrief, IReadOnlyList<SpinDebriefMoment> Moments);

/// <summary>
/// Debriefs a Spin session: aggregates multiple Spin tournaments played in one sitting, extracts
/// the costliest spots across all spins, and asks the AI for a session-level analysis.
/// </summary>
public sealed class SpinSessionDebriefService(
    ITournamentReadStore tournamentStore,
    ISpinSessionHandStore handStore,
    ICoachingReportStore reports,
    AiUsageGuard guard,
    IOpponentStatsReader opponentStatsReader,
    TimeProvider time)
{
    internal const string Kind = "spin-session-debrief";

    /// <summary>2: Nash push/fold references injected into key moment facts.
    /// 3: Asymmetric stacks push/fold (per-seat stacks from hand history, ADR-0023).</summary>
    internal const int Version = 3;

    private const int MaxKeyMoments = 8;

    /// <summary>Minimum number of spins in a session to request a debrief.</summary>
    public const int MinSpins = 5;

    /// <summary>The stored debrief, if any, and whether the session's facts changed since. Free.</summary>
    public async Task<ReportView<SpinDebriefReport>?> GetAsync(Guid userId, Guid sessionId, string language, CancellationToken cancellationToken)
    {
        var stored = await reports.FindAsync<SpinDebriefReport>(userId, Kind, sessionId.ToString(), language, cancellationToken);
        if (stored is null) return null;

        var session = await LoadSession(userId, sessionId, cancellationToken);
        if (session is null) return null;

        return View(stored, Fingerprint(session, language));
    }

    /// <summary>Generates or returns the cached debrief for a Spin session.</summary>
    public async Task<ReportOutcome<SpinDebriefReport>> GenerateAsync(Guid userId, Guid sessionId, string language, CancellationToken cancellationToken)
    {
        var session = await LoadSession(userId, sessionId, cancellationToken);
        if (session is null) return ReportOutcome<SpinDebriefReport>.Fail(CoachingFailure.NotFound);
        if (session.Spins.Count < MinSpins) return ReportOutcome<SpinDebriefReport>.Fail(CoachingFailure.NotEnoughData);

        var fingerprint = Fingerprint(session, language);
        var stored = await reports.FindAsync<SpinDebriefReport>(userId, Kind, sessionId.ToString(), language, cancellationToken);
        if (stored is not null && stored.Fingerprint == fingerprint)
            return ReportOutcome<SpinDebriefReport>.Of(View(stored, fingerprint));

        // Load key hands across all spins in the session.
        var hands = await handStore.ListSpinHandSummariesAsync(
            userId,
            session.Spins.Select(s => s.Id).ToList(),
            HeroHandFacts.Version,
            cancellationToken);

        var moments = hands
            .OrderByDescending(h => Math.Abs(h.NetBigBlinds))
            .Take(MaxKeyMoments)
            .Select((h, i) => new SpinDebriefMoment(
                $"M{i + 1}",
                h.HandId,
                h.TournamentId,
                h.Position,
                h.HeroCards,
                h.StackInBigBlinds,
                h.NetBigBlinds))
            .ToList();

        var outcome = await guard.RunAsync(
            userId,
            AiTask.SpinSessionDebrief,
            async (model, ct) =>
            {
                var narratedHandsList = await reports.LoadHandsAsync(userId, moments.Select(m => m.HandId).ToList(), ct);
                var narratedHands = narratedHandsList.ToDictionary(h => h.HandId);
                var opponentNames = HandNarrator.OpponentNames(narratedHandsList);
                var opponentTypes = opponentNames.Count > 0
                    ? HandNarrator.ClassifyOpponents(await opponentStatsReader.GetByUserAsync(userId, opponentNames, ct))
                    : new Dictionary<string, PlayerType>();
                var spinFormat = session.Summary.TableSize switch
                {
                    2 => TableFormat.HeadsUp,
                    3 => TableFormat.SuperShortHanded,
                    _ => TableFormat.SixMax,
                };
                var seatStacks = SpinSeatStacks(moments, narratedHands);
                var prompt = new DebriefPrompt(
                    language,
                    Facts(session, moments, seatStacks),
                    moments.Where(m => narratedHands.ContainsKey(m.HandId)).Select(m => (m.Ref, HandNarrator.Tell(narratedHands[m.HandId], opponentTypes))).ToList(),
                    TournamentSubFormat.Spin,
                    Format: spinFormat);
                return await model.DebriefSpinSessionAsync(prompt, ct);
            },
            cancellationToken);

        if (outcome.Answer is not { } answer)
            return ReportOutcome<SpinDebriefReport>.Fail(outcome.Failure!.Value);

        var report = new StoredReport<SpinDebriefReport>(
            new SpinDebriefReport(Checked(answer.Value, moments), moments),
            fingerprint,
            answer.Usage.Model,
            time.GetUtcNow());
        await reports.SaveAsync(userId, Kind, sessionId.ToString(), language, report, cancellationToken);
        return ReportOutcome<SpinDebriefReport>.Of(View(report, fingerprint));
    }

    internal static TournamentDebrief Checked(TournamentDebrief debrief, IReadOnlyList<SpinDebriefMoment> moments)
    {
        var known = moments.Select(m => m.Ref).ToHashSet(StringComparer.Ordinal);
        var order = moments.Select((m, i) => (m.Ref, i)).ToDictionary(x => x.Ref, x => x.i, StringComparer.Ordinal);
        var notes = debrief.Moments
            .Where(n => known.Contains(n.Ref))
            .DistinctBy(n => n.Ref)
            .OrderBy(n => order[n.Ref])
            .ToList();
        return debrief with { Moments = notes };
    }

    /// <param name="seatStacks">Per-seat stacks in BB for each moment's hand; null uses symmetric charts.</param>
    internal static string Facts(SpinSessionData session, IReadOnlyList<SpinDebriefMoment> moments, IReadOnlyDictionary<Guid, IReadOnlyDictionary<PokerPosition, int>>? seatStacks = null)
    {
        var text = new StringBuilder();
        string Bb(decimal value) => value.ToString("0.#", CultureInfo.InvariantCulture) + " BB";

        var summary = session.Summary;
        text.AppendLine("Spin session:");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Date: {summary.StartedAt:yyyy-MM-dd HH:mm}.");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Spins played: {summary.SpinCount}.");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Total hands: {summary.TotalHands}.");
        if (summary.TableSize is { } tableSize)
            text.AppendLine(CultureInfo.InvariantCulture, $"- Table size: {(tableSize == 2 ? "Heads-Up" : $"{tableSize}-max")}.");
        if (summary.AvgBuyIn is { } avgBuyIn)
            text.AppendLine(CultureInfo.InvariantCulture, $"- Average buy-in: {avgBuyIn:0.00} {summary.Currency ?? "EUR"}.");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Net result: {(summary.NetMoney >= 0 ? "+" : string.Empty)}{summary.NetMoney:0.00} {summary.Currency ?? "EUR"}.");
        if (summary.Roi is { } roi)
            text.AppendLine(CultureInfo.InvariantCulture, $"- ROI: {(roi >= 0 ? "+" : string.Empty)}{roi:0.0} %.");
        if (summary.Itm is { } itm)
            text.AppendLine(CultureInfo.InvariantCulture, $"- ITM: {itm:0.0} %.");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Duration: {summary.DurationMinutes} minutes.");

        // ICM context: Spins are typically 3-max (SuperShortHanded) with Spin sub-format.
        var tableFormat = summary.TableSize switch
        {
            2 => TableFormat.HeadsUp,
            3 => TableFormat.SuperShortHanded,
            _ => TableFormat.SixMax,
        };
        var icm = IcmContext.Resolve(tableFormat, GameType.Tournament, TournamentSubFormat.Spin);
        if (icm.Pressure != IcmPressure.None)
        {
            text.AppendLine();
            text.AppendLine("ICM context:");
            text.AppendLine(CultureInfo.InvariantCulture, $"- Pressure: {icm.Pressure}.");
            text.AppendLine(CultureInfo.InvariantCulture, $"- Typical bubble factor: {icm.TypicalBubbleFactor:0.00}.");
            text.AppendLine(CultureInfo.InvariantCulture, $"- {icm.Description}");
        }

        text.AppendLine();
        text.AppendLine(moments.Count == 0
            ? "Key moments: no hand stood out."
            : "Key moments (costliest spots across all spins), sorted by impact:");
        foreach (var m in moments)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"- {m.Ref}: stack {Bb(m.StackInBigBlinds)}, result {(m.NetBigBlinds >= 0 ? "+" : string.Empty)}{Bb(m.NetBigBlinds)}" +
                $"{(m.Position is { } pos ? $", position {HandNarrator.Label(pos)}" : string.Empty)}" +
                $"{(m.HeroCards is { } cards ? $", holding {cards}{(HandClass.TryParseHoldings(cards, out var hc) ? $" ({hc})" : string.Empty)}" : string.Empty)}.");

            if (m.Position is { } mPos)
            {
                var mBand = m.StackInBigBlinds < 25m ? StackBand.Short : m.StackInBigBlinds < 40m ? StackBand.Mid : StackBand.Deep;

                // Push/fold reference: most Spin moments are in short-stack territory.
                // Use asymmetric solver when per-seat stacks are available; fall back to symmetric.
                if (mPos != PokerPosition.BigBlind && m.StackInBigBlinds < ReferenceRanges.MinStackBigBlinds)
                {
                    var chart = seatStacks is not null && seatStacks.TryGetValue(m.HandId, out var perSeat)
                        ? PushFoldNash.SolveAsymmetric(tableFormat, perSeat)
                        : PushFoldNash.Solve(tableFormat, (int)Math.Round(m.StackInBigBlinds));
                    var shoveRange = chart.Shove(mPos);
                    if (shoveRange.Count > 0)
                    {
                        var share = ReferenceOpeningRanges.ComboShare(shoveRange);
                        text.AppendLine(CultureInfo.InvariantCulture, $"    Nash push/fold reference at {HandNarrator.Label(mPos)} {(int)Math.Round(m.StackInBigBlinds)}BB: shove {share * 100m:0}% of hands.");
                    }
                }

                // HU SB limp strategy context (Spin stakes not available; Mid is a reasonable default).
                if (tableFormat == TableFormat.HeadsUp && mPos == PokerPosition.SmallBlind
                    && m.StackInBigBlinds >= ReferenceHuStrategy.MinLimpStack)
                {
                    var limpFact = ReferenceHuStrategy.SbLimpFact(StakesLevel.Mid, mBand);
                    if (limpFact is not null)
                    {
                        text.AppendLine(CultureInfo.InvariantCulture, $"    {limpFact}");
                    }
                }

                // HU BB raise-vs-limp context.
                if (tableFormat == TableFormat.HeadsUp && mPos == PokerPosition.BigBlind
                    && m.StackInBigBlinds >= ReferenceHuStrategy.MinLimpStack)
                {
                    var bbFact = ReferenceHuStrategy.BbVsLimpFact(mBand);
                    if (bbFact is not null)
                    {
                        text.AppendLine(CultureInfo.InvariantCulture, $"    {bbFact}");
                    }
                }
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Builds a lookup of per-seat stacks in BB from the loaded hands, for push/fold spots only.
    /// Same logic as <see cref="TournamentDebriefService.SeatStacks"/> but keyed on <see cref="SpinDebriefMoment"/>.
    /// </summary>
    internal static Dictionary<Guid, IReadOnlyDictionary<PokerPosition, int>> SpinSeatStacks(
        IReadOnlyList<SpinDebriefMoment> moments,
        Dictionary<Guid, ExampleHand> hands)
    {
        var result = new Dictionary<Guid, IReadOnlyDictionary<PokerPosition, int>>();
        foreach (var m in moments)
        {
            if (m.StackInBigBlinds >= ReferenceRanges.MinStackBigBlinds) continue;
            if (!hands.TryGetValue(m.HandId, out var ex)) continue;
            if (ex.Hand.BigBlind <= 0) continue;

            var positions = PositionResolver.Resolve(ex.Hand);
            var stacks = new Dictionary<PokerPosition, int>();
            foreach (var seat in ex.Hand.Seats)
            {
                if (positions.TryGetValue(seat.Player, out var pos))
                {
                    stacks[pos] = (int)Math.Round((decimal)seat.Stack / ex.Hand.BigBlind);
                }
            }

            if (stacks.Count >= 2)
            {
                result[m.HandId] = stacks;
            }
        }

        return result;
    }

    internal static string Fingerprint(SpinSessionData session, string language)
    {
        var key = string.Join('|',
            Version.ToString(CultureInfo.InvariantCulture),
            session.Summary.Id.ToString(),
            session.Summary.SpinCount.ToString(CultureInfo.InvariantCulture),
            session.Summary.TotalHands.ToString(CultureInfo.InvariantCulture),
            session.Summary.NetMoney.ToString(CultureInfo.InvariantCulture),
            HeroHandFacts.Version.ToString(CultureInfo.InvariantCulture),
            language);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    private async Task<SpinSessionData?> LoadSession(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        var facts = await tournamentStore.ListAsync(userId, null, null, cancellationToken, subFormat: TournamentSubFormat.Spin);
        var spins = facts
            .OrderBy(f => f.StartedAt ?? DateTimeOffset.MaxValue)
            .ToList();

        var sessions = SpinSessionService.GroupSessions(spins);
        var session = sessions.FirstOrDefault(s => s.Id == sessionId);
        if (session is null) return null;

        // Rebuild the tournament list for this session to get full facts.
        var sessionSpins = spins
            .Where(f => f.StartedAt >= session.StartedAt && f.StartedAt <= session.EndedAt.AddMinutes(1))
            .ToList();

        return new SpinSessionData(session, sessionSpins);
    }

    private static ReportView<SpinDebriefReport> View(StoredReport<SpinDebriefReport> stored, string fingerprint) =>
        new(stored.Report, stored.Fingerprint != fingerprint, stored.Model, stored.CreatedAt);
}

/// <summary>Loaded session data: summary + individual spin facts.</summary>
internal sealed record SpinSessionData(SpinSessionSummary Summary, IReadOnlyList<TournamentFacts> Spins);

/// <summary>A hand summary from a Spin tournament, for selecting key moments.</summary>
public sealed record SpinHandSummary(
    Guid HandId,
    Guid TournamentId,
    DateTimeOffset StartedAt,
    PokerPosition? Position,
    string? HeroCards,
    decimal StackInBigBlinds,
    decimal NetBigBlinds);

/// <summary>Reads hands from Spin tournaments for the debrief.</summary>
public interface ISpinSessionHandStore
{
    Task<IReadOnlyList<SpinHandSummary>> ListSpinHandSummariesAsync(
        Guid userId, IReadOnlyList<Guid> tournamentIds, int factsVersion, CancellationToken cancellationToken);
}
