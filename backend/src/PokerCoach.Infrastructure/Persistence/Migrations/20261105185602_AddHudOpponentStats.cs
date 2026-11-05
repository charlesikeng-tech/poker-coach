using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHudOpponentStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hud_opponent_stats",
                schema: "poker",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opponent_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    hands = table.Column<int>(type: "integer", nullable: false),
                    vpip = table.Column<int>(type: "integer", nullable: false),
                    pfr = table.Column<int>(type: "integer", nullable: false),
                    rfi_opportunity = table.Column<int>(type: "integer", nullable: false),
                    rfi = table.Column<int>(type: "integer", nullable: false),
                    steal_opportunity = table.Column<int>(type: "integer", nullable: false),
                    steal = table.Column<int>(type: "integer", nullable: false),
                    three_bet_opportunity = table.Column<int>(type: "integer", nullable: false),
                    three_bet = table.Column<int>(type: "integer", nullable: false),
                    fold_to_three_bet_opportunity = table.Column<int>(type: "integer", nullable: false),
                    fold_to_three_bet = table.Column<int>(type: "integer", nullable: false),
                    saw_flop = table.Column<int>(type: "integer", nullable: false),
                    cbet_flop_opportunity = table.Column<int>(type: "integer", nullable: false),
                    cbet_flop = table.Column<int>(type: "integer", nullable: false),
                    fold_to_cbet_flop_opportunity = table.Column<int>(type: "integer", nullable: false),
                    fold_to_cbet_flop = table.Column<int>(type: "integer", nullable: false),
                    went_to_showdown = table.Column<int>(type: "integer", nullable: false),
                    won_at_showdown = table.Column<int>(type: "integer", nullable: false),
                    postflop_aggressive = table.Column<int>(type: "integer", nullable: false),
                    postflop_decisions = table.Column<int>(type: "integer", nullable: false),
                    squeeze_opportunity = table.Column<int>(type: "integer", nullable: false),
                    squeeze = table.Column<int>(type: "integer", nullable: false),
                    cbet_turn_opportunity = table.Column<int>(type: "integer", nullable: false),
                    cbet_turn = table.Column<int>(type: "integer", nullable: false),
                    fold_to_cbet_turn_opportunity = table.Column<int>(type: "integer", nullable: false),
                    fold_to_cbet_turn = table.Column<int>(type: "integer", nullable: false),
                    check_raise_flop_opportunity = table.Column<int>(type: "integer", nullable: false),
                    check_raise_flop = table.Column<int>(type: "integer", nullable: false),
                    donk_bet_flop_opportunity = table.Column<int>(type: "integer", nullable: false),
                    donk_bet_flop = table.Column<int>(type: "integer", nullable: false),
                    probe_bet_turn_opportunity = table.Column<int>(type: "integer", nullable: false),
                    probe_bet_turn = table.Column<int>(type: "integer", nullable: false),
                    synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hud_opponent_stats", x => x.id);
                    table.ForeignKey(
                        name: "fk_hud_opponent_stats_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_hud_opponent_stats_user_id_opponent_name",
                schema: "poker",
                table: "hud_opponent_stats",
                columns: new[] { "user_id", "opponent_name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hud_opponent_stats",
                schema: "poker");
        }
    }
}
