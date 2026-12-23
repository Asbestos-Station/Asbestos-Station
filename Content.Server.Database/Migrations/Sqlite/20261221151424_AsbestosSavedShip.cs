using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AsbestosSavedShip : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "asbestos_saved_ship",
                columns: table => new
                {
                    asbestos_saved_ship_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    profile_id = table.Column<int>(type: "INTEGER", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    vessel = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    value = table.Column<int>(type: "INTEGER", nullable: false),
                    entity_count = table.Column<int>(type: "INTEGER", nullable: false),
                    checked_out = table.Column<bool>(type: "INTEGER", nullable: false),
                    round_id = table.Column<int>(type: "INTEGER", nullable: false),
                    saved_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asbestos_saved_ship", x => x.asbestos_saved_ship_id);
                    table.ForeignKey(
                        name: "FK_asbestos_saved_ship_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_asbestos_saved_ship_profile_id",
                table: "asbestos_saved_ship",
                column: "profile_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asbestos_saved_ship");
        }
    }
}
