using NutsIQ.Hud.Service.Stats;
using PokerCoach.Application.Statistics;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Poker.Analysis;
using PokerCoach.HandHistories;

namespace NutsIQ.Hud.Service.Tables;

/// <summary>
/// Central coordinator: receives parsed hands, updates table state and player stats, and
/// notifies listeners when a table's stats change.
/// </summary>
public sealed class TableTracker
{
    private readonly Dictionary<string, ActiveTable> _tablesByFile = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PlayerStatsAccumulator> _accumulators = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    private string? _heroName;

    /// <summary>Raised after a table's stats are updated with new hands.</summary>
    public event Action<ActiveTable, IReadOnlyList<PlayerStats>>? TableUpdated;

    /// <summary>Raised when a hero hand is processed (table name, hero facts, hand time).</summary>
    public event Action<string, OpponentHandFacts, DateTimeOffset>? HeroHandProcessed;

    /// <summary>Raised after a hand is fully processed, with a compact summary for the mini-replayer.</summary>
    public event Action<HudHandSummary>? HandComplete;

    /// <summary>The hero's name, detected from the first hand with a hero.</summary>
    public string? HeroName
    {
        get { lock (_lock) return _heroName; }
    }

    /// <summary>All tables currently tracked.</summary>
    public IReadOnlyList<ActiveTable> ActiveTables
    {
        get { lock (_lock) return [.. _tablesByFile.Values]; }
    }

    /// <summary>
    /// Clears table entries without affecting accumulated player stats.
    /// Called after startup scan so stale tables from historical hands don't appear in the init message.
    /// </summary>
    public void ClearTables()
    {
        lock (_lock)
        {
            _tablesByFile.Clear();
        }
    }

    /// <summary>
    /// Processes a batch of hands from a single file. Called by <see cref="Watcher.HandHistoryWatcher"/>.
    /// </summary>
    public void ProcessHands(string filePath, IReadOnlyList<ParsedHand> hands)
    {
        if (hands.Count == 0) return;

        ParsedHand? lastHand = null;

        lock (_lock)
        {
            ActiveTable? updatedTable = null;

            foreach (var hand in hands)
            {
                // Detect hero from the first hand that has one.
                _heroName ??= hand.HeroName;

                // Update table state.
                if (!_tablesByFile.TryGetValue(filePath, out var table))
                {
                    table = new ActiveTable(hand.TableName, filePath);
                    _tablesByFile[filePath] = table;
                }

                table.UpdateSeats(
                    hand.Seats.Select(s => (s.PlayerName, s.SeatNumber)).ToList(),
                    hand.StartedAt);
                updatedTable = table;

                // Extract opponent facts.
                var analysis = HandForAnalysisMapper.From(hand);
                if (analysis is null) continue;

                // Resolve positions for positional stats tracking.
                var positions = PositionResolver.Resolve(analysis);

                var opponentFacts = OpponentFactsExtractor.Extract(analysis);
                foreach (var (playerName, facts) in opponentFacts)
                {
                    var hudPos = ResolveHudPosition(positions, playerName);
                    AccumulateFacts(playerName, facts, hudPos, hand.MaxSeats);
                }

                // Extract hero facts: re-run the extractor with a dummy hero so the
                // real hero is treated as an opponent. This reuses all the preflop/postflop
                // logic without duplicating it.
                if (analysis.Hero is not null)
                {
                    const string dummyHero = "__hud_dummy__";
                    var heroAnalysis = analysis with { Hero = dummyHero };
                    var heroFacts = OpponentFactsExtractor.Extract(heroAnalysis);
                    if (heroFacts.TryGetValue(analysis.Hero, out var hf))
                    {
                        var heroPos = ResolveHudPosition(positions, analysis.Hero);
                        AccumulateFacts(analysis.Hero, hf, heroPos, hand.MaxSeats);
                        HeroHandProcessed?.Invoke(hand.TableName, hf, hand.StartedAt);
                    }
                }

                lastHand = hand;
            }

            // Notify with the updated stats for the table's current players.
            if (updatedTable is not null)
            {
                var stats = updatedTable.Seats
                    .Where(kv => _accumulators.ContainsKey(kv.Key))
                    .Select(kv => _accumulators[kv.Key].ToStats() with { SeatNumber = kv.Value })
                    .ToList();

                TableUpdated?.Invoke(updatedTable, stats);
            }
        }

        // Emit hand summary for the mini-replayer (outside lock).
        if (lastHand is not null)
        {
            HandComplete?.Invoke(ToSummary(lastHand));
        }
    }

    private void AccumulateFacts(string playerName, OpponentHandFacts facts, HudPosition? position, int? maxSeats = null)
    {
        if (!_accumulators.TryGetValue(playerName, out var acc))
        {
            acc = new PlayerStatsAccumulator(playerName);
            _accumulators[playerName] = acc;
        }

        acc.Add(facts, position, maxSeats);
    }

    private static HudPosition? ResolveHudPosition(
        IReadOnlyDictionary<string, PokerPosition> positions, string playerName) =>
        positions.TryGetValue(playerName, out var pos) ? HudPositionMapper.FromPokerPosition(pos) : null;

    /// <summary>Gets computed stats for a specific player, or null if unknown.</summary>
    public PlayerStats? GetPlayerStats(string playerName)
    {
        lock (_lock)
        {
            return _accumulators.TryGetValue(playerName, out var acc) ? acc.ToStats() : null;
        }
    }

    /// <summary>Gets all accumulated stats (for persistence).</summary>
    public IReadOnlyDictionary<string, PlayerStatCounts> GetAllSnapshots()
    {
        lock (_lock)
        {
            return _accumulators.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.Snapshot(),
                StringComparer.Ordinal);
        }
    }

    /// <summary>Gets all per-position stats (for persistence).</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<HudPosition, PositionalStatCounts>> GetAllPositionalSnapshots()
    {
        lock (_lock)
        {
            return _accumulators
                .Where(kvp => kvp.Value.PositionalSnapshot().Count > 0)
                .ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value.PositionalSnapshot(),
                    StringComparer.Ordinal);
        }
    }

    /// <summary>Restores per-position stats (called on startup).</summary>
    public void RestorePositionalStats(IReadOnlyDictionary<string, IReadOnlyDictionary<HudPosition, PositionalStatCounts>> snapshots)
    {
        lock (_lock)
        {
            foreach (var (playerName, positional) in snapshots)
            {
                if (_accumulators.TryGetValue(playerName, out var acc))
                    acc.RestorePositional(positional);
            }
        }
    }

    /// <summary>Restores previously persisted stats (called on startup).</summary>
    public void RestoreStats(IReadOnlyDictionary<string, PlayerStatCounts> snapshots)
    {
        lock (_lock)
        {
            foreach (var (playerName, counts) in snapshots)
            {
                var acc = new PlayerStatsAccumulator(playerName);
                acc.Restore(counts);
                _accumulators[playerName] = acc;
            }
        }
    }

    private static HudHandSummary ToSummary(ParsedHand hand) => new(
        hand.ExternalHandId,
        hand.TableName,
        hand.SmallBlind,
        hand.BigBlind,
        hand.ButtonSeat,
        hand.HeroName,
        hand.HeroCards.Select(c => c.ToString()).ToList(),
        hand.Board.Select(c => c.ToString()).ToList(),
        hand.Seats.Select(s => new HudHandPlayer(s.PlayerName, s.SeatNumber, s.Stack)).ToList(),
        hand.Actions
            .Where(a => a.Type is not (ParsedActionType.PostAnte or ParsedActionType.PostSmallBlind or ParsedActionType.PostBigBlind))
            .Select(a => new HudHandAction(a.Street.ToString(), a.PlayerName, a.Type.ToString(), a.Amount, a.IsAllIn))
            .ToList(),
        hand.Collections.Select(c => new HudHandResult(c.PlayerName, c.Amount)).ToList());
}
