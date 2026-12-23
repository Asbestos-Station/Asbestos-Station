using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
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
                    asbestos_saved_ship_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    profile_id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    vessel = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    value = table.Column<int>(type: "integer", nullable: false),
                    entity_count = table.Column<int>(type: "integer", nullable: false),
                    checked_out = table.Column<bool>(type: "boolean", nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    saved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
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
