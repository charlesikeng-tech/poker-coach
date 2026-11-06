using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SpinSubFormat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfill: reclassify Spin tournaments previously classified as SNG (3) to Spin (4).
            // Betclic Spin & Rush and Unibet Spin tournaments have names containing "Spin".
            migrationBuilder.Sql("""
                UPDATE poker.tournaments
                SET sub_format = 4
                WHERE sub_format = 3
                  AND (name ILIKE '%spin%' OR name ILIKE '%expresso%')
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE poker.tournaments
                SET sub_format = 3
                WHERE sub_format = 4
                """);
        }
    }
}
