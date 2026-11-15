using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHudOpponentRoom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_hud_opponent_stats_user_id_opponent_name",
                schema: "poker",
                table: "hud_opponent_stats");

            migrationBuilder.AddColumn<string>(
                name: "room",
                schema: "poker",
                table: "hud_opponent_stats",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.CreateIndex(
                name: "ux_hud_opponent_stats_user_id_opponent_name_room",
                schema: "poker",
                table: "hud_opponent_stats",
                columns: new[] { "user_id", "opponent_name", "room" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_hud_opponent_stats_user_id_opponent_name_room",
                schema: "poker",
                table: "hud_opponent_stats");

            migrationBuilder.DropColumn(
                name: "room",
                schema: "poker",
                table: "hud_opponent_stats");

            migrationBuilder.CreateIndex(
                name: "ux_hud_opponent_stats_user_id_opponent_name",
                schema: "poker",
                table: "hud_opponent_stats",
                columns: new[] { "user_id", "opponent_name" },
                unique: true);
        }
    }
}
