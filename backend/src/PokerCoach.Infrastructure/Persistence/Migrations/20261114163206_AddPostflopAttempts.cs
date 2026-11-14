using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerCoach.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPostflopAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "postflop_attempts",
                schema: "training",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    format = table.Column<int>(type: "integer", nullable: false),
                    street = table.Column<int>(type: "integer", nullable: false),
                    flop_texture = table.Column<int>(type: "integer", nullable: false),
                    turn_effect = table.Column<int>(type: "integer", nullable: false),
                    is_in_position = table.Column<bool>(type: "boolean", nullable: false),
                    answer = table.Column<int>(type: "integer", nullable: false),
                    correct = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_postflop_attempts", x => x.id);
                    table.ForeignKey(
                        name: "fk_postflop_attempts_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_postflop_attempts_user_id_created_at",
                schema: "training",
                table: "postflop_attempts",
                columns: new[] { "user_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "postflop_attempts",
                schema: "training");
        }
    }
}
