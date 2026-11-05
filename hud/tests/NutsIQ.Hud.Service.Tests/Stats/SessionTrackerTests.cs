using NutsIQ.Hud.Service.Stats;
using PokerCoach.Domain.Poker.Analysis;
using Xunit;

namespace NutsIQ.Hud.Service.Tests.Stats;

public sealed class SessionTrackerTests
{
    private static OpponentHandFacts MakeHeroFacts(bool vpip = true, bool pfr = true) =>
        new(
            HadDecision: true,
            Vpip: vpip,
            Pfr: pfr,
            RfiOpportunity: true,
            Rfi: pfr,
            StealOpportunity: false,
            Steal: false,
            ThreeBetOpportunity: false,
            ThreeBet: false,
            FoldToThreeBetOpportunity: false,
            FoldToThreeBet: false,
            SawFlop: true,
            CbetFlopOpportunity: true,
            CbetFlop: true,
            FoldToCbetFlopOpportunity: false,
            FoldToCbetFlop: false,
            WentToShowdown: false,
            WonAtShowdown: false,
            PostflopAggressive: 1,
            PostflopDecisions: 2,
            SqueezeOpportunity: false,
            Squeeze: false,
            CbetTurnOpportunity: false,
            CbetTurn: false,
            FoldToCbetTurnOpportunity: false,
            FoldToCbetTurn: false,
            CheckRaiseFlopOpportunity: false,
            CheckRaiseFlop: false,
            DonkBetFlopOpportunity: false,
            DonkBetFlop: false,
            ProbeBetTurnOpportunity: false,
            ProbeBetTurn: false);

    [Fact]
    public void First_hand_starts_a_session()
    {
        var tracker = new SessionTracker();
        Assert.Null(tracker.CurrentSession);

        var now = DateTimeOffset.UtcNow;
        tracker.RecordHeroHand("Table1", MakeHeroFacts(), now);

        var session = tracker.CurrentSession;
        Assert.NotNull(session);
        Assert.Equal(1, session.Hands);
        Assert.Equal(now, session.StartedAt);
        Assert.Null(session.EndedAt);
        Assert.Contains("Table1", session.Tables);
    }

    [Fact]
    public void Hands_accumulate_within_session()
    {
        var tracker = new SessionTracker();
        var t0 = DateTimeOffset.UtcNow;

        tracker.RecordHeroHand("Table1", MakeHeroFacts(), t0);
        tracker.RecordHeroHand("Table1", MakeHeroFacts(vpip: false, pfr: false), t0.AddMinutes(2));
        tracker.RecordHeroHand("Table2", MakeHeroFacts(), t0.AddMinutes(5));

        var session = tracker.CurrentSession;
        Assert.NotNull(session);
        Assert.Equal(3, session.Hands);
        Assert.Contains("Table1", session.Tables);
        Assert.Contains("Table2", session.Tables);
        // VPIP: 2/3 ≈ 66.7%
        Assert.NotNull(session.Vpip);
        Assert.InRange(session.Vpip!.Value, 66.0, 67.0);
    }

    [Fact]
    public void Timeout_ends_session()
    {
        var tracker = new SessionTracker();
        var t0 = DateTimeOffset.UtcNow;
        SessionInfo? endedSession = null;
        tracker.SessionEnded += s => endedSession = s;

        tracker.RecordHeroHand("Table1", MakeHeroFacts(), t0);
        Assert.NotNull(tracker.CurrentSession);

        // Check timeout before 30 min → no end.
        tracker.CheckTimeout(t0.AddMinutes(29));
        Assert.NotNull(tracker.CurrentSession);
        Assert.Null(endedSession);

        // Check timeout after 30 min → session ends.
        tracker.CheckTimeout(t0.AddMinutes(31));
        Assert.Null(tracker.CurrentSession);
        Assert.NotNull(endedSession);
        Assert.Equal(1, endedSession.Hands);
        Assert.NotNull(endedSession.EndedAt);
    }

    [Fact]
    public void Gap_between_hands_creates_new_session()
    {
        var tracker = new SessionTracker();
        var t0 = DateTimeOffset.UtcNow;
        SessionInfo? endedSession = null;
        tracker.SessionEnded += s => endedSession = s;

        tracker.RecordHeroHand("Table1", MakeHeroFacts(), t0);
        var firstId = tracker.CurrentSession!.Id;

        // Next hand after 40 min gap → new session (old one auto-ended).
        tracker.RecordHeroHand("Table2", MakeHeroFacts(), t0.AddMinutes(40));
        var secondId = tracker.CurrentSession!.Id;

        Assert.NotEqual(firstId, secondId);
        Assert.NotNull(endedSession);
        Assert.Equal(firstId, endedSession.Id);
        Assert.Equal(1, tracker.CurrentSession.Hands);
    }

    [Fact]
    public void Stop_ends_active_session()
    {
        var tracker = new SessionTracker();
        var t0 = DateTimeOffset.UtcNow;

        tracker.RecordHeroHand("Table1", MakeHeroFacts(), t0);
        var ended = tracker.Stop(t0.AddMinutes(5));

        Assert.NotNull(ended);
        Assert.Equal(1, ended.Hands);
        Assert.Null(tracker.CurrentSession);
    }

    [Fact]
    public void Stop_returns_null_when_no_session()
    {
        var tracker = new SessionTracker();
        Assert.Null(tracker.Stop(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void SessionUpdated_fires_on_each_hand()
    {
        var tracker = new SessionTracker();
        var updates = new List<SessionInfo>();
        tracker.SessionUpdated += s => updates.Add(s);

        var t0 = DateTimeOffset.UtcNow;
        tracker.RecordHeroHand("T1", MakeHeroFacts(), t0);
        tracker.RecordHeroHand("T1", MakeHeroFacts(), t0.AddMinutes(1));

        Assert.Equal(2, updates.Count);
        Assert.Equal(1, updates[0].Hands);
        Assert.Equal(2, updates[1].Hands);
    }
}
