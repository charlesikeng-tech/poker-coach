using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The AddPredominantMaxSeats migration set predominant_max_seats at the account level
    /// (the most common max_seats across all hands). For accounts that play multiple table
    /// sizes (e.g. 6-max MTT + 3-max Spin), this assigned the wrong format to opponents
    /// only seen in the minority format — Spin-only opponents got max_seats=6 instead of 3.
    ///
    /// Fix: flag those accounts for re-backfill by resetting first_seen_at to epoch.
    /// The OpponentStatsBackfill will delete and recompute per-opponent from actual hands,
    /// correctly deriving predominant_max_seats per opponent.
    /// </summary>
    public partial class BackfillPerOpponentMaxSeats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Mark one row per mixed-format account so the backfill picks it up.
            // The backfill deletes all opponent_stats for the account and recomputes.
            migrationBuilder.Sql("""
                UPDATE poker.opponent_stats
                SET first_seen_at = '1970-01-01T00:00:00+00:00'
                WHERE poker_account_id IN (
                    SELECT poker_account_id
                    FROM poker.hands
                    GROUP BY poker_account_id
                    HAVING COUNT(DISTINCT max_seats) > 1
                )
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The backfill is idempotent; no rollback needed for a data-only fix.
        }
    }
}
