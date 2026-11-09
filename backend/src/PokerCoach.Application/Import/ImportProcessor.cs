using System.Text;
using PokerCoach.Application.Statistics;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.HandHistories;

namespace PokerCoach.Application.Import;

/// <summary>
/// Processing side of the import: parses one queued file and stores what it contains, all in one
/// transaction (a crash leaves nothing half-imported; the file is simply processed again).
/// Re-processing is harmless: accounts, tournaments and hands are insert-or-get on their natural keys.
/// </summary>
public sealed class ImportProcessor(IImportStore store, IEnumerable<IHandHistoryProvider> providers, ImportOptions options)
{
    /// <summary>Enough to diagnose a file; the full count is kept separately.</summary>
    public const int MaxStoredRejections = 50;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly IReadOnlyList<IHandHistoryProvider> providers = providers.ToList();

    /// <returns>False when no file was waiting.</returns>
    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        var file = await store.ClaimNextAsync(options.MaxProcessingAttempts, cancellationToken);
        if (file is null)
        {
            return false;
        }

        List<OpponentStatsToUpsert>? pendingStats = null;
        try
        {
            await store.InTransactionAsync(
                async ct =>
                {
                    var (outcome, stats) = await ImportAsync(file, ct);
                    await store.CompleteAsync(file.Id, outcome, ct);
                    pendingStats = stats;
                    return outcome;
                },
                cancellationToken);
        }
        catch
        {
            // Not cancellable: the claim must be given back even when the host is stopping.
            await store.ReleaseAfterErrorAsync(file.Id, options.MaxProcessingAttempts, CancellationToken.None);
            throw;
        }

        // Opponent stats are additive; upserting them outside the import transaction shortens the
        // critical section and reduces lock contention between concurrent workers.
        if (pendingStats is { Count: > 0 })
        {
            await store.UpsertOpponentStatsAsync(pendingStats, cancellationToken);
        }

        return true;
    }

    private async Task<(FileOutcome Outcome, List<OpponentStatsToUpsert>? PendingStats)> ImportAsync(ClaimedFile file, CancellationToken cancellationToken)
    {
        if (!TryDecode(file.Content, out var text))
        {
            return (Failed(ImportErrorCodes.InvalidEncoding), null);
        }

        foreach (var provider in providers)
        {
            switch (provider.Detect(text))
            {
                case HandHistoryFileKind.HandHistory:
                    return await ImportHandsAsync(file, provider, text, cancellationToken);
                case HandHistoryFileKind.TournamentSummary:
                    return (await ImportSummaryAsync(file, provider, text, cancellationToken), null);
                case HandHistoryFileKind.Unknown:
                default:
                    continue;
            }
        }

        return (Failed(ImportErrorCodes.UnrecognizedFormat), null);
    }

    private async Task<FileOutcome> ImportSummaryAsync(ClaimedFile file, IHandHistoryProvider provider, string text, CancellationToken cancellationToken)
    {
        var result = provider.TournamentSummaries.Parse(text);
        if (result.Summary is not { } summary)
        {
            return Failed(ImportErrorCodes.InvalidSummary, ImportFileKind.TournamentSummary, result.Errors);
        }

        var accountId = await store.GetOrCreatePokerAccountAsync(file.UserId, provider.Room, summary.PlayerName, cancellationToken);
        await store.UpsertTournamentSummaryAsync(accountId, summary, cancellationToken);
        return new FileOutcome(ImportFileStatus.Completed, ImportFileKind.TournamentSummary, null, accountId, 0, 0, 0, []);
    }

    private async Task<(FileOutcome Outcome, List<OpponentStatsToUpsert>? PendingStats)> ImportHandsAsync(ClaimedFile file, IHandHistoryProvider provider, string text, CancellationToken cancellationToken)
    {
        var result = provider.HandHistories.Parse(text);
        var rejections = new List<ParseError>(result.Errors);

        // Phase 1: validate hands and collect unique hero names + tournament keys.
        var validHands = new List<ParsedHand>(result.Hands.Count);
        var heroNames = new HashSet<string>(StringComparer.Ordinal);
        var tournamentFirstHand = new Dictionary<(string HeroName, string ExternalId), ParsedHand>();

        foreach (var hand in result.Hands)
        {
            if (hand.HeroName is null)
            {
                rejections.Add(new ParseError(ImportErrorCodes.HeroNotFound, hand.LineNumber, hand.ExternalHandId));
                continue;
            }

            if (hand.GameType == GameType.Tournament && hand.ExternalTournamentId is null)
            {
                rejections.Add(new ParseError(ImportErrorCodes.TournamentUnknown, hand.LineNumber, hand.ExternalHandId));
                continue;
            }

            validHands.Add(hand);
            heroNames.Add(hand.HeroName);
            if (hand.ExternalTournamentId is not null)
                tournamentFirstHand.TryAdd((hand.HeroName, hand.ExternalTournamentId), hand);
        }

        if (validHands.Count == 0)
        {
            return (Failed(ImportErrorCodes.NoValidHand, ImportFileKind.HandHistory, rejections), null);
        }

        // Phase 2: resolve accounts (usually 1 per file).
        var accounts = new Dictionary<string, Guid>(heroNames.Count, StringComparer.Ordinal);
        foreach (var heroName in heroNames)
            accounts[heroName] = await store.GetOrCreatePokerAccountAsync(file.UserId, provider.Room, heroName, cancellationToken);

        var firstAccountId = accounts[heroNames.First()];

        // Phase 3: batch-ensure all unique tournaments in one round-trip batch.
        var tournamentsToEnsure = new List<TournamentToEnsure>(tournamentFirstHand.Count);
        foreach (var ((heroName, externalId), firstHand) in tournamentFirstHand)
            tournamentsToEnsure.Add(new TournamentToEnsure(accounts[heroName], externalId, firstHand));

        var tournamentIds = await store.EnsureTournamentsAsync(tournamentsToEnsure, cancellationToken);

        // Phase 4: build handsToInsert using resolved IDs.
        var handsToInsert = new List<HandToInsert>(validHands.Count);
        foreach (var hand in validHands)
        {
            var accountId = accounts[hand.HeroName!];
            Guid? tournamentId = hand.ExternalTournamentId is not null
                ? tournamentIds[(accountId, hand.ExternalTournamentId)]
                : null;
            handsToInsert.Add(new HandToInsert(accountId, tournamentId, file.Id, hand));
        }

        var insertedIds = await store.BulkInsertHandsAsync(handsToInsert, cancellationToken);
        var alreadyPresent = handsToInsert.Count - insertedIds.Count;

        // Infer tournament summaries from hand data when the provider supports it (e.g. Betclic Spin, Unibet).
        var inferredSummaries = provider.HandHistories.InferTournamentSummaries(result.Hands);
        if (inferredSummaries.Count > 0)
        {
            var summariesToUpsert = new List<SummaryToUpsert>(inferredSummaries.Count);
            foreach (var summary in inferredSummaries)
            {
                if (accounts.TryGetValue(summary.PlayerName, out var summaryAccountId))
                    summariesToUpsert.Add(new SummaryToUpsert(summaryAccountId, summary));
            }

            if (summariesToUpsert.Count > 0)
                await store.UpsertTournamentSummariesAsync(summariesToUpsert, cancellationToken);
        }

        // Aggregate stats in-memory (CPU-only); the actual DB upsert is deferred to after the transaction.
        List<OpponentStatsToUpsert>? pendingStats = null;
        if (insertedIds.Count > 0)
        {
            var newHands = handsToInsert.Where(h => insertedIds.Contains(h.Hand.ExternalHandId)).ToList();
            var stats = AggregateOpponentFacts(newHands);
            if (stats.Count > 0)
                pendingStats = stats;
        }

        return (new FileOutcome(
            ImportFileStatus.Completed,
            ImportFileKind.HandHistory,
            null,
            firstAccountId,
            insertedIds.Count,
            alreadyPresent,
            rejections.Count,
            Cap(rejections)), pendingStats);
    }

    private static List<OpponentStatsToUpsert> AggregateOpponentFacts(IReadOnlyList<HandToInsert> hands)
    {
        var agg = new Dictionary<(Guid, string), OpponentAgg>();

        foreach (var item in hands)
        {
            var analysis = HandForAnalysisMapper.From(item.Hand);
            if (analysis is null) continue;

            var facts = OpponentFactsExtractor.Extract(analysis);
            foreach (var (opponent, f) in facts)
            {
                var key = (item.PokerAccountId, opponent);
                if (!agg.TryGetValue(key, out var a))
                {
                    a = new OpponentAgg();
                    agg[key] = a;
                }

                a.Hands++;
                a.Vpip += f.Vpip ? 1 : 0;
                a.Pfr += f.Pfr ? 1 : 0;
                a.RfiOpp += f.RfiOpportunity ? 1 : 0;
                a.Rfi += f.Rfi ? 1 : 0;
                a.StealOpp += f.StealOpportunity ? 1 : 0;
                a.Steal += f.Steal ? 1 : 0;
                a.ThreeBetOpp += f.ThreeBetOpportunity ? 1 : 0;
                a.ThreeBet += f.ThreeBet ? 1 : 0;
                a.FoldToThreeBetOpp += f.FoldToThreeBetOpportunity ? 1 : 0;
                a.FoldToThreeBet += f.FoldToThreeBet ? 1 : 0;
                a.SawFlop += f.SawFlop ? 1 : 0;
                a.CbetFlopOpp += f.CbetFlopOpportunity ? 1 : 0;
                a.CbetFlop += f.CbetFlop ? 1 : 0;
                a.FoldToCbetOpp += f.FoldToCbetFlopOpportunity ? 1 : 0;
                a.FoldToCbet += f.FoldToCbetFlop ? 1 : 0;
                a.Wtsd += f.WentToShowdown ? 1 : 0;
                a.Wsd += f.WonAtShowdown ? 1 : 0;
                a.Aggressive += f.PostflopAggressive;
                a.Decisions += f.PostflopDecisions;
                a.SqueezeOpp += f.SqueezeOpportunity ? 1 : 0;
                a.Squeeze += f.Squeeze ? 1 : 0;
                a.CbetTurnOpp += f.CbetTurnOpportunity ? 1 : 0;
                a.CbetTurn += f.CbetTurn ? 1 : 0;
                a.FoldToCbetTurnOpp += f.FoldToCbetTurnOpportunity ? 1 : 0;
                a.FoldToCbetTurn += f.FoldToCbetTurn ? 1 : 0;
                a.CheckRaiseFlopOpp += f.CheckRaiseFlopOpportunity ? 1 : 0;
                a.CheckRaiseFlop += f.CheckRaiseFlop ? 1 : 0;
                a.DonkBetFlopOpp += f.DonkBetFlopOpportunity ? 1 : 0;
                a.DonkBetFlop += f.DonkBetFlop ? 1 : 0;
                a.ProbeBetTurnOpp += f.ProbeBetTurnOpportunity ? 1 : 0;
                a.ProbeBetTurn += f.ProbeBetTurn ? 1 : 0;

                var startedAt = item.Hand.StartedAt;
                if (a.FirstSeen == DateTimeOffset.MinValue || startedAt < a.FirstSeen)
                    a.FirstSeen = startedAt;
                if (startedAt > a.LastSeen)
                    a.LastSeen = startedAt;
                if (item.Hand.ExternalTournamentId is not null)
                    a.Tournaments.Add(item.Hand.ExternalTournamentId);

                var ms = item.Hand.MaxSeats;
                a.HandsByMaxSeats.TryGetValue(ms, out var cnt);
                a.HandsByMaxSeats[ms] = cnt + 1;
            }
        }

        return agg.Select(kv => new OpponentStatsToUpsert(
            kv.Key.Item1, kv.Key.Item2,
            kv.Value.Hands, kv.Value.Vpip, kv.Value.Pfr,
            kv.Value.RfiOpp, kv.Value.Rfi,
            kv.Value.StealOpp, kv.Value.Steal,
            kv.Value.ThreeBetOpp, kv.Value.ThreeBet,
            kv.Value.FoldToThreeBetOpp, kv.Value.FoldToThreeBet,
            kv.Value.SawFlop,
            kv.Value.CbetFlopOpp, kv.Value.CbetFlop,
            kv.Value.FoldToCbetOpp, kv.Value.FoldToCbet,
            kv.Value.Wtsd, kv.Value.Wsd,
            kv.Value.Aggressive, kv.Value.Decisions,
            kv.Value.SqueezeOpp, kv.Value.Squeeze,
            kv.Value.CbetTurnOpp, kv.Value.CbetTurn,
            kv.Value.FoldToCbetTurnOpp, kv.Value.FoldToCbetTurn,
            kv.Value.CheckRaiseFlopOpp, kv.Value.CheckRaiseFlop,
            kv.Value.DonkBetFlopOpp, kv.Value.DonkBetFlop,
            kv.Value.ProbeBetTurnOpp, kv.Value.ProbeBetTurn,
            kv.Value.FirstSeen, kv.Value.Tournaments.Count,
            kv.Value.HandsByMaxSeats.MaxBy(x => x.Value).Key)).ToList();
    }

    private sealed class OpponentAgg
    {
        public int Hands, Vpip, Pfr;
        public int RfiOpp, Rfi, StealOpp, Steal;
        public int ThreeBetOpp, ThreeBet, FoldToThreeBetOpp, FoldToThreeBet;
        public int SawFlop, CbetFlopOpp, CbetFlop, FoldToCbetOpp, FoldToCbet;
        public int Wtsd, Wsd, Aggressive, Decisions, SqueezeOpp, Squeeze;
        public int CbetTurnOpp, CbetTurn, FoldToCbetTurnOpp, FoldToCbetTurn;
        public int CheckRaiseFlopOpp, CheckRaiseFlop, DonkBetFlopOpp, DonkBetFlop;
        public int ProbeBetTurnOpp, ProbeBetTurn;
        public DateTimeOffset FirstSeen, LastSeen;
        public HashSet<string> Tournaments = new(StringComparer.Ordinal);
        public Dictionary<int, int> HandsByMaxSeats = new();
    }

    private static FileOutcome Failed(string code, ImportFileKind? kind = null, IReadOnlyList<ParseError>? rejections = null) =>
        new(ImportFileStatus.Failed, kind, code, null, 0, 0, rejections?.Count ?? 0, Cap(rejections ?? []));

    private static IReadOnlyList<ParseError> Cap(IReadOnlyList<ParseError> rejections) =>
        rejections.Count <= MaxStoredRejections ? rejections : rejections.Take(MaxStoredRejections).ToList();

    /// <summary>Strict UTF-8: a file in another encoding is refused rather than imported with mangled pseudonyms.</summary>
    internal static bool TryDecode(byte[] content, out string text)
    {
        try
        {
            text = StrictUtf8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }

        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text[1..];
        }

        return true;
    }
}
