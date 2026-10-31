using PokerCoach.Domain.Training;

namespace PokerCoach.Application.Tests.Training;

public sealed class FsrsSchedulerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);

    // ──── New card ────

    [Fact]
    public void New_card_rated_good_graduates_to_review()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        Assert.Equal(CardState.Review, card.State);
        Assert.Equal(1, card.Reps);
        Assert.Equal(0, card.Lapses);
        Assert.Equal(T0, card.LastReviewAt);
    }

    [Fact]
    public void New_card_rated_good_has_initial_stability_and_interval_around_two_days()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        // w[2] = 2.4 → stability ≈ 2.4, interval = round(2.4) = 2 days.
        Assert.Equal(2.4, card.Stability, 0.01);
        Assert.Equal(T0.AddDays(2), card.DueAt);
    }

    [Fact]
    public void New_card_rated_again_enters_learning()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Again, T0);

        Assert.Equal(CardState.Learning, card.State);
        Assert.Equal(0, card.Reps);
        Assert.Equal(0, card.Lapses);
        // Short interval: 5 minutes.
        Assert.True((card.DueAt - T0).TotalMinutes < 6);
    }

    [Fact]
    public void New_card_rated_easy_graduates_with_longer_interval()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Easy, T0);

        Assert.Equal(CardState.Review, card.State);
        // w[3] = 5.8 → interval = round(5.8) = 6 days.
        Assert.Equal(T0.AddDays(6), card.DueAt);
    }

    [Fact]
    public void New_card_rated_hard_enters_learning()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Hard, T0);

        Assert.Equal(CardState.Learning, card.State);
        // 10-minute interval.
        Assert.True((card.DueAt - T0).TotalMinutes < 11);
    }

    // ──── Initial difficulty ────

    [Fact]
    public void Again_gives_highest_initial_difficulty_good_gives_lowest()
    {
        var again = FsrsScheduler.Review(FsrsCard.New, Rating.Again, T0);
        var good = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        // Again → D ≈ 4.93, Good → D clamped to 1.
        Assert.True(again.Difficulty > good.Difficulty);
        Assert.InRange(again.Difficulty, 1, 10);
        Assert.InRange(good.Difficulty, 1, 10);
    }

    // ──── Learning / Relearning ────

    [Fact]
    public void Learning_card_rated_good_graduates_to_review()
    {
        var learning = FsrsScheduler.Review(FsrsCard.New, Rating.Again, T0);
        Assert.Equal(CardState.Learning, learning.State);

        var graduated = FsrsScheduler.Review(learning, Rating.Good, T0.AddMinutes(5));

        Assert.Equal(CardState.Review, graduated.State);
        Assert.True(graduated.DueAt > T0.AddMinutes(5));
        Assert.Equal(1, graduated.Reps);
    }

    [Fact]
    public void Learning_card_rated_again_stays_in_learning()
    {
        var learning = FsrsScheduler.Review(FsrsCard.New, Rating.Again, T0);

        var again = FsrsScheduler.Review(learning, Rating.Again, T0.AddMinutes(5));

        Assert.Equal(CardState.Learning, again.State);
        Assert.Equal(0, again.Reps);
    }

    [Fact]
    public void Relearning_card_rated_good_goes_back_to_review()
    {
        // Build a Review card, then lapse it.
        var review = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);
        var lapsed = FsrsScheduler.Review(review, Rating.Again, T0.AddDays(2));
        Assert.Equal(CardState.Relearning, lapsed.State);

        var recovered = FsrsScheduler.Review(lapsed, Rating.Good, T0.AddDays(2).AddMinutes(5));

        Assert.Equal(CardState.Review, recovered.State);
        Assert.Equal(1, recovered.Lapses); // Lapse count preserved.
    }

    // ──── Review ────

    [Fact]
    public void Review_card_rated_good_grows_stability_and_interval()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);
        var s1 = card.Stability;

        // Review on time (at due date).
        var next = FsrsScheduler.Review(card, Rating.Good, card.DueAt);

        Assert.Equal(CardState.Review, next.State);
        Assert.True(next.Stability > s1, "Stability should grow after a successful recall.");
        Assert.True(next.DueAt > card.DueAt, "Next due date should be later.");
        Assert.Equal(2, next.Reps);
    }

    [Fact]
    public void Review_card_rated_again_enters_relearning_and_increments_lapses()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        var lapsed = FsrsScheduler.Review(card, Rating.Again, card.DueAt);

        Assert.Equal(CardState.Relearning, lapsed.State);
        Assert.Equal(1, lapsed.Lapses);
        Assert.True(lapsed.Stability < card.Stability, "Post-lapse stability should be lower.");
        // Short interval (5 minutes).
        Assert.True((lapsed.DueAt - card.DueAt).TotalMinutes < 6);
    }

    [Fact]
    public void Successive_good_reviews_produce_growing_intervals()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);
        var intervals = new List<double>();

        for (var i = 0; i < 6; i++)
        {
            var prev = card;
            card = FsrsScheduler.Review(card, Rating.Good, card.DueAt);
            intervals.Add((card.DueAt - prev.DueAt).TotalDays);
        }

        // Each interval should be ≥ the previous one (monotonically non-decreasing).
        for (var i = 1; i < intervals.Count; i++)
        {
            Assert.True(intervals[i] >= intervals[i - 1],
                $"Interval {i} ({intervals[i]:F1}d) should be ≥ interval {i - 1} ({intervals[i - 1]:F1}d).");
        }

        // After 6 good reviews, the interval should be significantly longer than the initial one.
        Assert.True(intervals[^1] > 30, $"After 6 good reviews, interval should exceed 30 days (was {intervals[^1]:F1}).");
    }

    [Fact]
    public void Interval_is_capped_at_365_days()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        // Simulate many good reviews to push stability very high.
        for (var i = 0; i < 20; i++)
        {
            card = FsrsScheduler.Review(card, Rating.Good, card.DueAt);
        }

        var intervalDays = (card.DueAt - card.LastReviewAt!.Value).TotalDays;
        Assert.True(intervalDays <= 365);
    }

    [Fact]
    public void Hard_review_grows_stability_less_than_good()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        var afterGood = FsrsScheduler.Review(card, Rating.Good, card.DueAt);
        var afterHard = FsrsScheduler.Review(card, Rating.Hard, card.DueAt);

        Assert.True(afterGood.Stability > afterHard.Stability);
    }

    [Fact]
    public void Easy_review_grows_stability_more_than_good()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        var afterGood = FsrsScheduler.Review(card, Rating.Good, card.DueAt);
        var afterEasy = FsrsScheduler.Review(card, Rating.Easy, card.DueAt);

        Assert.True(afterEasy.Stability > afterGood.Stability);
    }

    // ──── Retrievability ────

    [Fact]
    public void Retrievability_is_ninety_percent_at_stability_days()
    {
        var r = FsrsScheduler.Retrievability(stability: 10, elapsedDays: 10);

        Assert.Equal(0.9, r, 0.001);
    }

    [Fact]
    public void Retrievability_is_one_at_zero_elapsed()
    {
        var r = FsrsScheduler.Retrievability(stability: 10, elapsedDays: 0);

        Assert.Equal(1.0, r, 0.001);
    }

    [Fact]
    public void Retrievability_decreases_over_time()
    {
        var r1 = FsrsScheduler.Retrievability(stability: 10, elapsedDays: 5);
        var r2 = FsrsScheduler.Retrievability(stability: 10, elapsedDays: 10);
        var r3 = FsrsScheduler.Retrievability(stability: 10, elapsedDays: 20);

        Assert.True(r1 > r2);
        Assert.True(r2 > r3);
    }

    [Fact]
    public void Retrievability_is_zero_for_zero_stability()
    {
        Assert.Equal(0, FsrsScheduler.Retrievability(stability: 0, elapsedDays: 5));
    }

    // ──── Difficulty bounds ────

    [Fact]
    public void Difficulty_stays_in_bounds_after_many_agains()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Again, T0);

        for (var i = 0; i < 50; i++)
        {
            card = FsrsScheduler.Review(card, Rating.Again, card.DueAt.AddMinutes(5));
        }

        Assert.InRange(card.Difficulty, 1, 10);
    }

    [Fact]
    public void Difficulty_stays_in_bounds_after_many_goods()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);

        for (var i = 0; i < 50; i++)
        {
            card = FsrsScheduler.Review(card, Rating.Good, card.DueAt);
        }

        Assert.InRange(card.Difficulty, 1, 10);
    }

    // ──── Stability is always positive ────

    [Fact]
    public void Stability_is_always_positive()
    {
        var card = FsrsScheduler.Review(FsrsCard.New, Rating.Again, T0);
        Assert.True(card.Stability > 0);

        // Lapse a card multiple times.
        card = FsrsScheduler.Review(FsrsCard.New, Rating.Good, T0);
        for (var i = 0; i < 10; i++)
        {
            card = FsrsScheduler.Review(card, Rating.Good, card.DueAt);
            card = FsrsScheduler.Review(card, Rating.Again, card.DueAt);
            card = FsrsScheduler.Review(card, Rating.Good, card.DueAt.AddMinutes(5));
        }

        Assert.True(card.Stability > 0);
    }

    // ──── Typical drill scenario ────

    [Theory]
    [InlineData(Rating.Again, Rating.Good)]
    [InlineData(Rating.Good, Rating.Good)]
    public void Typical_drill_scenario_ends_in_review_state(Rating first, Rating second)
    {
        var card = FsrsScheduler.Review(FsrsCard.New, first, T0);
        var next = card.State == CardState.Learning
            ? FsrsScheduler.Review(card, second, card.DueAt.AddMinutes(5))
            : card;

        Assert.Equal(CardState.Review, next.State);
        Assert.True(next.Stability > 0);
        Assert.True(next.DueAt > T0);
    }
}
