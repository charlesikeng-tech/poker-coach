namespace PokerCoach.Domain.Training;

/// <summary>FSRS card state, matching the paper's state machine.</summary>
public enum CardState
{
    /// <summary>Never reviewed.</summary>
    New = 0,

    /// <summary>Seen for the first time, short learning interval.</summary>
    Learning = 1,

    /// <summary>Graduated to long-term review.</summary>
    Review = 2,

    /// <summary>Forgotten in review, relearning with short interval.</summary>
    Relearning = 3,
}

/// <summary>
/// How well the player recalled the card. Drills map wrong → Again, correct → Good.
/// Hard and Easy are reserved for future use (e.g. response time or user choice).
/// </summary>
public enum Rating
{
    Again = 1,
    Hard = 2,
    Good = 3,
    Easy = 4,
}

/// <summary>
/// Memory state of one drill card. Immutable; <see cref="FsrsScheduler.Review"/> returns a new instance.
/// </summary>
public sealed record FsrsCard(
    CardState State,
    double Stability,
    double Difficulty,
    DateTimeOffset DueAt,
    int Reps,
    int Lapses,
    DateTimeOffset? LastReviewAt)
{
    /// <summary>A card that has never been reviewed.</summary>
    public static readonly FsrsCard New = new(CardState.New, 0, 0, DateTimeOffset.MinValue, 0, 0, null);
}

/// <summary>
/// Free Spaced Repetition Scheduler, FSRS-4.5 with default parameters. Pure, stateless, deterministic.
/// <para>
/// Reference: Ye (2023), "A Stochastic Shortest Path Algorithm for Optimizing Spaced Repetition Scheduling".
/// Defaults validated on millions of Anki reviews; custom parameter optimization from user data is possible
/// later but not needed at launch.
/// </para>
/// </summary>
public static class FsrsScheduler
{
    /// <summary>Default desired retention: 90 %.</summary>
    public const double DesiredRetention = 0.9;

    // FSRS-4.5 default parameters.
    private static ReadOnlySpan<double> W =>
    [
        0.4, 0.6, 2.4, 5.8,           // w[0–3]  initial stability per rating (Again, Hard, Good, Easy)
        4.93,                           // w[4]    initial difficulty base
        0.94,                           // w[5]    initial difficulty scaling
        0.86,                           // w[6]    difficulty update scaling
        0.01,                           // w[7]    difficulty mean reversion weight
        1.49,                           // w[8]    recall stability growth factor
        0.14,                           // w[9]    recall stability decay exponent
        0.94,                           // w[10]   recall retrievability factor
        2.18,                           // w[11]   forget stability scaling
        0.05,                           // w[12]   forget difficulty exponent
        0.34,                           // w[13]   forget stability power
        1.26,                           // w[14]   forget retrievability factor
        0.29,                           // w[15]   hard penalty
        2.61,                           // w[16]   easy bonus
    ];

    private const double Decay = -0.5;
    private const double Factor = 19.0 / 81.0; // Makes R = 0.9 at t = S.
    private const double MinStability = 0.01;
    private const int MaxIntervalDays = 365;

    /// <summary>Short learning interval: 5 minutes for Again, 10 minutes for others.</summary>
    private static double LearningIntervalDays(Rating rating) => rating == Rating.Again ? 5.0 / 1440 : 10.0 / 1440;

    // ──── Public API ────

    /// <summary>
    /// Applies a review to a card and returns its new memory state with an updated due date.
    /// </summary>
    public static FsrsCard Review(FsrsCard card, Rating rating, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(card);

        var elapsedDays = card.LastReviewAt is { } last
            ? Math.Max(0, (now - last).TotalDays)
            : 0.0;

        return card.State switch
        {
            CardState.New => ReviewNew(rating, now),
            CardState.Learning or CardState.Relearning => ReviewShortTerm(card, rating, now),
            CardState.Review => ReviewLongTerm(card, rating, now, elapsedDays),
            _ => throw new ArgumentOutOfRangeException(nameof(card), card.State, null),
        };
    }

    /// <summary>Probability of recall after <paramref name="elapsedDays"/> days.</summary>
    public static double Retrievability(double stability, double elapsedDays)
    {
        if (stability <= 0) return 0;
        return Math.Pow(1.0 + Factor * elapsedDays / stability, Decay);
    }

    // ──── State transitions ────

    /// <summary>First review of a new card.</summary>
    private static FsrsCard ReviewNew(Rating rating, DateTimeOffset now)
    {
        var s = Safe(InitialStability(rating));
        var d = InitialDifficulty(rating);

        if (rating <= Rating.Hard)
        {
            return new FsrsCard(CardState.Learning, s, d, now.AddDays(LearningIntervalDays(rating)), 0, 0, now);
        }

        var interval = ClampInterval(s);
        return new FsrsCard(CardState.Review, s, d, now.AddDays(interval), 1, 0, now);
    }

    /// <summary>Learning or relearning: graduate on Good/Easy, stay on Again/Hard.</summary>
    private static FsrsCard ReviewShortTerm(FsrsCard card, Rating rating, DateTimeOffset now)
    {
        var d = NextDifficulty(card.Difficulty, rating);

        if (rating <= Rating.Hard)
        {
            // Stay in Learning/Relearning with a short interval.
            return card with
            {
                Difficulty = d,
                DueAt = now.AddDays(LearningIntervalDays(rating)),
                LastReviewAt = now,
            };
        }

        // Graduate to Review.
        var s = Safe(card.Stability);
        var interval = ClampInterval(s);
        return card with
        {
            State = CardState.Review,
            Stability = s,
            Difficulty = d,
            DueAt = now.AddDays(interval),
            Reps = card.Reps + 1,
            LastReviewAt = now,
        };
    }

    /// <summary>Long-term review: grow stability on recall, shrink on lapse.</summary>
    private static FsrsCard ReviewLongTerm(FsrsCard card, Rating rating, DateTimeOffset now, double elapsedDays)
    {
        var r = Retrievability(card.Stability, elapsedDays);
        var d = NextDifficulty(card.Difficulty, rating);

        if (rating == Rating.Again)
        {
            var s = Safe(ForgetStability(card.Difficulty, card.Stability, r));
            return new FsrsCard(CardState.Relearning, s, d, now.AddDays(LearningIntervalDays(rating)), card.Reps, card.Lapses + 1, now);
        }

        var newS = Safe(RecallStability(card.Difficulty, card.Stability, r, rating));
        var interval = ClampInterval(newS);
        return new FsrsCard(CardState.Review, newS, d, now.AddDays(interval), card.Reps + 1, card.Lapses, now);
    }

    // ──── Core FSRS formulas ────

    private static double InitialStability(Rating rating) => W[(int)rating - 1];

    private static double InitialDifficulty(Rating rating)
    {
        var d = W[4] - Math.Exp(W[5] * ((int)rating - 1)) + 1;
        return ClampDifficulty(d);
    }

    private static double NextDifficulty(double d, Rating rating)
    {
        var d0 = InitialDifficulty(Rating.Good);
        var next = W[7] * d0 + (1 - W[7]) * (d - W[6] * ((int)rating - 3));
        return ClampDifficulty(next);
    }

    /// <summary>Stability after a successful recall. Grows with a bonus depending on difficulty, stability, and retrievability.</summary>
    private static double RecallStability(double d, double s, double r, Rating rating)
    {
        var hardPenalty = rating == Rating.Hard ? W[15] : 1.0;
        var easyBonus = rating == Rating.Easy ? W[16] : 1.0;
        var growth = Math.Exp(W[8]) * (11 - d) * Math.Pow(s, -W[9]) * (Math.Exp(W[10] * (1 - r)) - 1) * hardPenalty * easyBonus;
        return s * (growth + 1);
    }

    /// <summary>Stability after forgetting (lapse). Lower than before but not zero.</summary>
    private static double ForgetStability(double d, double s, double r)
    {
        return W[11] * Math.Pow(d, -W[12]) * (Math.Pow(s + 1, W[13]) - 1) * Math.Exp(W[14] * (1 - r));
    }

    // ──── Interval and clamping ────

    /// <summary>Interval in days for a given stability at desired retention. At 90 % retention, interval ≈ S.</summary>
    private static double NextInterval(double s)
    {
        return s / Factor * (Math.Pow(DesiredRetention, 1.0 / Decay) - 1);
    }

    private static double ClampInterval(double s) => Math.Clamp(Math.Round(NextInterval(s)), 1, MaxIntervalDays);

    private static double ClampDifficulty(double d) => Math.Clamp(d, 1.0, 10.0);

    private static double Safe(double s) => Math.Max(s, MinStability);
}
