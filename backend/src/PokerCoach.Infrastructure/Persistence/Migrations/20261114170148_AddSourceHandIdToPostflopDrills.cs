using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSourceHandIdToPostflopDrills : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_hand_id",
                schema: "training",
                table: "postflop_attempts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "source_hand_id",
                schema: "training",
                table: "cbet_attempts",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "source_hand_id",
                schema: "training",
                table: "postflop_attempts");

            migrationBuilder.DropColumn(
                name: "source_hand_id",
                schema: "training",
                table: "cbet_attempts");
        }
    }
}
