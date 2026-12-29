using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dragonblight_Website.Server.Migrations.Lfg
{
    /// <inheritdoc />
    public partial class Supporters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SupporterLinks",
                columns: table => new
                {
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    PatreonUserId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PatreonToken = table.Column<string>(type: "text", nullable: true),
                    IsPatron = table.Column<bool>(type: "boolean", nullable: false),
                    PatreonCheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PatreonNextCheckAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TwitchUserId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    TwitchLogin = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    TwitchTyped = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupporterLinks", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_SupporterLinks_LfgUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "LfgUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SupporterLinks_PatreonUserId",
                table: "SupporterLinks",
                column: "PatreonUserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupporterLinks_TwitchUserId",
                table: "SupporterLinks",
                column: "TwitchUserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SupporterLinks");
        }
    }
}
