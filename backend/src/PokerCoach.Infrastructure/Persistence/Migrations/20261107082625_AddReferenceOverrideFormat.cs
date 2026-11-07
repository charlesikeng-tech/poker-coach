using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReferenceOverrideFormat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_reference_overrides",
                schema: "leaks",
                table: "reference_overrides");

            migrationBuilder.AddColumn<string>(
                name: "format",
                schema: "leaks",
                table: "reference_overrides",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "pk_reference_overrides",
                schema: "leaks",
                table: "reference_overrides",
                columns: new[] { "user_id", "stat", "position", "game_type", "format" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_reference_overrides",
                schema: "leaks",
                table: "reference_overrides");

            migrationBuilder.DropColumn(
                name: "format",
                schema: "leaks",
                table: "reference_overrides");

            migrationBuilder.AddPrimaryKey(
                name: "pk_reference_overrides",
                schema: "leaks",
                table: "reference_overrides",
                columns: new[] { "user_id", "stat", "position", "game_type" });
        }
    }
}
