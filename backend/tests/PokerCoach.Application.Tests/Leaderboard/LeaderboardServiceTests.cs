using Microsoft.Extensions.Time.Testing;
using PokerCoach.Application.Leaderboard;

namespace PokerCoach.Application.Tests.Leaderboard;

public sealed class LeaderboardServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid User1 = Guid.NewGuid();
    private static readonly Guid User2 = Guid.NewGuid();
    private static readonly Guid User3 = Guid.NewGuid();
    private static readonly Guid Me = Guid.NewGuid();

    [Fact]
    public async Task Empty_leaderboard_when_no_data()
    {
        var result = await Service([]).GetAsync(Me, 30, Ct);

        Assert.Empty(result.Entries);
        Assert.Null(result.You);
        Assert.Equal(0, result.TotalPlayers);
    }

    [Fact]
    public async Task Ranks_by_composite_score_accuracy_then_volume()
    {
        // User1: 90% accuracy, 100 attempts → 0.9*0.7 + 1.0*0.3 = 0.93
        // User2: 80% accuracy, 100 attempts → 0.8*0.7 + 1.0*0.3 = 0.86
        // User3: 95% accuracy, 60 attempts  → 0.95*0.7 + 0.6*0.3 = 0.845
        var aggregates = new[]
        {
            new DrillAggregate(User1, 100, 90),
            new DrillAggregate(User2, 100, 80),
            new DrillAggregate(User3, 60, 57),
        };

        var result = await Service(aggregates).GetAsync(Me, 30, Ct);

        Assert.Equal(3, result.TotalPlayers);
        Assert.Equal(3, result.Entries.Count);
        // Rank 1 has highest score: User1 (90%, 100 vol)
        Assert.Equal(1, result.Entries[0].Rank);
        Assert.Equal(100, result.Entries[0].DrillAttempts);
        Assert.Equal(90, result.Entries[0].DrillCorrect);
        // Rank 2: User2 (80%, 100 vol)
        Assert.Equal(2, result.Entries[1].Rank);
        Assert.Equal(100, result.Entries[1].DrillAttempts);
        Assert.Equal(80, result.Entries[1].DrillCorrect);
        // Rank 3: User3 (95%, 60 vol)
        Assert.Equal(3, result.Entries[2].Rank);
        Assert.Equal(60, result.Entries[2].DrillAttempts);
    }

    [Fact]
    public async Task Current_player_marked_as_you()
    {
        var aggregates = new[]
        {
            new DrillAggregate(User1, 100, 90),
            new DrillAggregate(Me, 80, 64),
        };

        var result = await Service(aggregates).GetAsync(Me, 30, Ct);

        Assert.NotNull(result.You);
        Assert.True(result.You.IsYou);
        Assert.Equal(2, result.You.Rank);
        Assert.Single(result.Entries, e => e.IsYou);
    }

    [Fact]
    public async Task Player_outside_top_50_still_gets_their_rank()
    {
        var aggregates = Enumerable.Range(0, 59)
            .Select(i => new DrillAggregate(Guid.NewGuid(), 200 - i, 180 - i))
            .Append(new DrillAggregate(Me, 51, 25))
            .ToArray();

        var result = await Service(aggregates).GetAsync(Me, 30, Ct);

        Assert.Equal(LeaderboardService.TopEntries, result.Entries.Count);
        Assert.NotNull(result.You);
        Assert.Equal(60, result.You.Rank);
        Assert.DoesNotContain(result.Entries, e => e.IsYou);
    }

    [Fact]
    public async Task Anonymous_alias_is_deterministic_and_formatted()
    {
        var alias1 = LeaderboardService.AnonymousAlias(User1);
        var alias2 = LeaderboardService.AnonymousAlias(User1);
        var aliasDiff = LeaderboardService.AnonymousAlias(User2);

        Assert.Equal(alias1, alias2);
        Assert.StartsWith("Player #", alias1);
        Assert.Matches(@"^Player #\d{4}$", alias1);
        // Different users may produce different aliases (not guaranteed for all GUIDs, but highly likely)
    }

    [Fact]
    public async Task All_entries_have_anonymous_aliases()
    {
        var aggregates = new[]
        {
            new DrillAggregate(User1, 100, 90),
            new DrillAggregate(Me, 80, 64),
        };

        var result = await Service(aggregates).GetAsync(Me, 30, Ct);

        foreach (var entry in result.Entries)
        {
            Assert.StartsWith("Player #", entry.Alias);
            Assert.DoesNotContain(User1.ToString(), entry.Alias);
            Assert.DoesNotContain(Me.ToString(), entry.Alias);
        }
    }

    [Fact]
    public async Task Players_below_minimum_attempts_are_excluded()
    {
        var aggregates = new[]
        {
            new DrillAggregate(User1, 100, 90),
            new DrillAggregate(User2, 30, 25), // below MinAttempts (50)
        };

        var result = await Service(aggregates).GetAsync(Me, 30, Ct);

        Assert.Single(result.Entries);
        Assert.Equal(1, result.TotalPlayers);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static LeaderboardService Service(IReadOnlyList<DrillAggregate> aggregates)
    {
        var time = new FakeTimeProvider(Now);
        return new LeaderboardService(new FakeStore(aggregates), time);
    }

    private sealed class FakeStore(IReadOnlyList<DrillAggregate> aggregates) : ILeaderboardReadStore
    {
        public Task<IReadOnlyList<DrillAggregate>> DrillAggregatesAsync(
            DateTimeOffset since,
            int minAttempts,
            CancellationToken cancellationToken)
        {
            var filtered = aggregates.Where(a => a.Attempts >= minAttempts).ToList();
            return Task.FromResult<IReadOnlyList<DrillAggregate>>(filtered);
        }
    }
}
