using PokerCoach.Domain.Poker.Analysis;

namespace NutsIQ.Hud.Service.Stats;

/// <summary>
/// Detects playing sessions based on hand activity. A new session starts when the first hand
/// arrives or after a 30-minute inactivity gap. Accumulates hero stats per session.
/// Thread-safe — callers must not hold other locks when invoking.
/// </summary>
public sealed class SessionTracker
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(30);

    private readonly object _lock = new();
    private string? _sessionId;
    private DateTimeOffset _sessionStart;
    private DateTimeOffset _lastHandAt;
    private int _hands;
    private readonly HashSet<string> _tables = new(StringComparer.Ordinal);
    private PlayerStatsAccumulator? _heroAcc;

    /// <summary>Raised when the current session stats change (new hand processed).</summary>
    public event Action<SessionInfo>? SessionUpdated;

    /// <summary>Raised when a session ends (timeout or explicit stop).</summary>
    public event Action<SessionInfo>? SessionEnded;

    /// <summary>Current active session, or null if none.</summary>
    public SessionInfo? CurrentSession
    {
        get
        {
            lock (_lock)
                return _sessionId is not null ? BuildInfo(endedAt: null) : null;
        }
    }

    /// <summary>Returns the hero's raw stat counts for the current session, or null if no session.</summary>
    public PlayerStatCounts? HeroSnapshot()
    {
        lock (_lock)
            return _heroAcc?.Snapshot();
    }

    /// <summary>
    /// Records a hero hand. Starts a new session if needed (first hand or after timeout).
    /// </summary>
    public void RecordHeroHand(string tableName, OpponentHandFacts heroFacts, DateTimeOffset handTime)
    {
        ArgumentException.ThrowIfNullOrEmpty(tableName);
        ArgumentNullException.ThrowIfNull(heroFacts);

        SessionInfo? ended = null;
        SessionInfo? updated;

        lock (_lock)
        {
            // Start new session if needed.
            if (_sessionId is null || (handTime - _lastHandAt) > Timeout)
            {
                if (_sessionId is not null)
                    ended = EndSession(handTime);

                _sessionId = Guid.NewGuid().ToString("N")[..8];
                _sessionStart = handTime;
                _hands = 0;
                _tables.Clear();
                _heroAcc = new PlayerStatsAccumulator("__session__");
            }

            _lastHandAt = handTime;
            _hands++;
            _tables.Add(tableName);
            _heroAcc!.Add(heroFacts);

            updated = BuildInfo(endedAt: null);
        }

        // Raise events outside lock.
        if (ended is not null)
            SessionEnded?.Invoke(ended);
        SessionUpdated?.Invoke(updated);
    }

    /// <summary>
    /// Checks if the current session has timed out. Call periodically (e.g. every 30s).
    /// </summary>
    public void CheckTimeout(DateTimeOffset now)
    {
        SessionInfo? ended = null;

        lock (_lock)
        {
            if (_sessionId is not null && (now - _lastHandAt) > Timeout)
                ended = EndSession(now);
        }

        if (ended is not null)
            SessionEnded?.Invoke(ended);
    }

    /// <summary>Ends the current session immediately (app shutdown).</summary>
    public SessionInfo? Stop(DateTimeOffset now)
    {
        SessionInfo? ended = null;

        lock (_lock)
        {
            if (_sessionId is not null)
                ended = EndSession(now);
        }

        if (ended is not null)
            SessionEnded?.Invoke(ended);

        return ended;
    }

    private SessionInfo EndSession(DateTimeOffset endTime)
    {
        var info = BuildInfo(endedAt: _lastHandAt);
        _sessionId = null;
        _heroAcc = null;
        return info;
    }

    private SessionInfo BuildInfo(DateTimeOffset? endedAt)
    {
        var stats = _heroAcc?.ToStats();
        return new SessionInfo(
            _sessionId!,
            _sessionStart,
            endedAt,
            _hands,
            [.. _tables],
            stats?.Vpip,
            stats?.Pfr,
            stats?.Af);
    }
}
