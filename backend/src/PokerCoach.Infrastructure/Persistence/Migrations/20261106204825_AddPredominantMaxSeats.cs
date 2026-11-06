using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPredominantMaxSeats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "predominant_max_seats",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "predominant_max_seats",
                schema: "poker",
                table: "hud_opponent_stats",
                type: "integer",
                nullable: true);

            // Backfill existing rows with the most common max_seats per poker account.
            // Approximation: assumes all opponents of an account share the primary table format.
            // Precise per-opponent values will be set on the next hand import.
            migrationBuilder.Sql("""
                WITH account_mode AS (
                    SELECT poker_account_id, max_seats, COUNT(*) AS cnt,
                           ROW_NUMBER() OVER (PARTITION BY poker_account_id ORDER BY COUNT(*) DESC) AS rn
                    FROM poker.hands
                    GROUP BY poker_account_id, max_seats
                )
                UPDATE poker.opponent_stats os
                SET predominant_max_seats = am.max_seats
                FROM account_mode am
                WHERE am.rn = 1 AND os.poker_account_id = am.poker_account_id
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "predominant_max_seats",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "predominant_max_seats",
                schema: "poker",
                table: "hud_opponent_stats");
        }
    }
}
