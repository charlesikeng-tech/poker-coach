using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHandEntryAttribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "tournament_entry_id",
                schema: "poker",
                table: "hands",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_hands_tournament_entry_id",
                schema: "poker",
                table: "hands",
                column: "tournament_entry_id",
                filter: "tournament_entry_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_hands_tournament_entries_tournament_entry_id",
                schema: "poker",
                table: "hands",
                column: "tournament_entry_id",
                principalSchema: "poker",
                principalTable: "tournament_entries",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_hands_tournament_entries_tournament_entry_id",
                schema: "poker",
                table: "hands");

            migrationBuilder.DropIndex(
                name: "ix_hands_tournament_entry_id",
                schema: "poker",
                table: "hands");

            migrationBuilder.DropColumn(
                name: "tournament_entry_id",
                schema: "poker",
                table: "hands");
        }
    }
}
