using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOpponentPostflopStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "cbet_turn",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "cbet_turn_opportunity",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "check_raise_flop",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "check_raise_flop_opportunity",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "donk_bet_flop",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "donk_bet_flop_opportunity",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "fold_to_cbet_turn",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "fold_to_cbet_turn_opportunity",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "probe_bet_turn",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "probe_bet_turn_opportunity",
                schema: "poker",
                table: "opponent_stats",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cbet_turn",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "cbet_turn_opportunity",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "check_raise_flop",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "check_raise_flop_opportunity",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "donk_bet_flop",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "donk_bet_flop_opportunity",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "fold_to_cbet_turn",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "fold_to_cbet_turn_opportunity",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "probe_bet_turn",
                schema: "poker",
                table: "opponent_stats");

            migrationBuilder.DropColumn(
                name: "probe_bet_turn_opportunity",
                schema: "poker",
                table: "opponent_stats");
        }
    }
}
