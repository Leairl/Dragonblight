using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Dragonblight_Website.Server.Migrations.Lfg
{
    /// <inheritdoc />
    public partial class LfgInitial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LfgUsers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BattleNetId = table.Column<long>(type: "bigint", nullable: false),
                    BattleTag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSignInAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LfgCharacters",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Game = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RealmSlug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    RealmName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ClassName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Rating2v2 = table.Column<int>(type: "integer", nullable: false),
                    Rating3v3 = table.Column<int>(type: "integer", nullable: false),
                    Best2v2 = table.Column<int>(type: "integer", nullable: false),
                    Best3v3 = table.Column<int>(type: "integer", nullable: false),
                    RatingsUpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgCharacters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LfgCharacters_LfgUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "LfgUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LfgPostings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    CharacterId = table.Column<long>(type: "bigint", nullable: false),
                    Game = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Spec = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Comps = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgPostings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LfgPostings_LfgCharacters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "LfgCharacters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LfgPostings_LfgUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "LfgUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LfgCharacters_UserId_Game_Region_RealmSlug_Name",
                table: "LfgCharacters",
                columns: new[] { "UserId", "Game", "Region", "RealmSlug", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LfgPostings_CharacterId",
                table: "LfgPostings",
                column: "CharacterId");

            migrationBuilder.CreateIndex(
                name: "IX_LfgPostings_Game_Status_CreatedAt",
                table: "LfgPostings",
                columns: new[] { "Game", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgPostings_UserId_Status",
                table: "LfgPostings",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgUsers_BattleNetId",
                table: "LfgUsers",
                column: "BattleNetId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LfgPostings");

            migrationBuilder.DropTable(
                name: "LfgCharacters");

            migrationBuilder.DropTable(
                name: "LfgUsers");
        }
    }
}
