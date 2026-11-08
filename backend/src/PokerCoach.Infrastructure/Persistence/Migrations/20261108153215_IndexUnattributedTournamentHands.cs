using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Partial index for the entry-attribution backfill query: quickly find tournament hands
    /// whose tournament_entry_id has not been set yet. The index shrinks as attribution runs
    /// and is empty once all hands are attributed.
    /// </summary>
    public partial class IndexUnattributedTournamentHands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // CONCURRENTLY avoids an exclusive lock on poker.hands during creation.
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY ix_hands_tournament_id
                ON poker.hands (tournament_id)
                WHERE tournament_id IS NOT NULL AND tournament_entry_id IS NULL
                """,
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DROP INDEX CONCURRENTLY IF EXISTS poker.ix_hands_tournament_id",
                suppressTransaction: true);
        }
    }
}
