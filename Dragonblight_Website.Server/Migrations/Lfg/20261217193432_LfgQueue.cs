using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Dragonblight_Website.Server.Migrations.Lfg
{
    /// <inheritdoc />
    public partial class LfgQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "LfgUsers",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EmailTokenExpiresAt",
                table: "LfgUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmailTokenHash",
                table: "LfgUsers",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingEmail",
                table: "LfgUsers",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LfgGroups",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Game = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DiscordInviteUrl = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FormedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedReason = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgGroups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LfgQueueEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PostingId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Game = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SpecKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false),
                    Comps = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    RatingRange = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    GroupId = table.Column<long>(type: "bigint", nullable: true),
                    QueuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgQueueEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LfgQueueEntries_LfgPostings_PostingId",
                        column: x => x.PostingId,
                        principalTable: "LfgPostings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LfgQueueEntries_LfgUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "LfgUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LfgGroupMembers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GroupId = table.Column<long>(type: "bigint", nullable: false),
                    EntryId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    CharacterId = table.Column<long>(type: "bigint", nullable: false),
                    CharacterName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RealmName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    RealmSlug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ClassName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Spec = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false),
                    Accepted = table.Column<bool>(type: "boolean", nullable: true),
                    RespondedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgGroupMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LfgGroupMembers_LfgGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "LfgGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LfgGroupMembers_LfgUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "LfgUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LfgGroupMessages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GroupId = table.Column<long>(type: "bigint", nullable: false),
                    AuthorId = table.Column<long>(type: "bigint", nullable: false),
                    AuthorName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgGroupMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LfgGroupMessages_LfgGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "LfgGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LfgUsers_EmailTokenHash",
                table: "LfgUsers",
                column: "EmailTokenHash");

            migrationBuilder.CreateIndex(
                name: "IX_LfgGroupMembers_GroupId_UserId",
                table: "LfgGroupMembers",
                columns: new[] { "GroupId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgGroupMembers_UserId",
                table: "LfgGroupMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_LfgGroupMessages_GroupId_CreatedAt",
                table: "LfgGroupMessages",
                columns: new[] { "GroupId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgGroups_Status_CreatedAt",
                table: "LfgGroups",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgQueueEntries_GroupId",
                table: "LfgQueueEntries",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_LfgQueueEntries_PostingId",
                table: "LfgQueueEntries",
                column: "PostingId");

            migrationBuilder.CreateIndex(
                name: "IX_LfgQueueEntries_Status_Game_Bracket_Region_Rating",
                table: "LfgQueueEntries",
                columns: new[] { "Status", "Game", "Bracket", "Region", "Rating" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgQueueEntries_UserId_Status",
                table: "LfgQueueEntries",
                columns: new[] { "UserId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LfgGroupMembers");

            migrationBuilder.DropTable(
                name: "LfgGroupMessages");

            migrationBuilder.DropTable(
                name: "LfgQueueEntries");

            migrationBuilder.DropTable(
                name: "LfgGroups");

            migrationBuilder.DropIndex(
                name: "IX_LfgUsers_EmailTokenHash",
                table: "LfgUsers");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "LfgUsers");

            migrationBuilder.DropColumn(
                name: "EmailTokenExpiresAt",
                table: "LfgUsers");

            migrationBuilder.DropColumn(
                name: "EmailTokenHash",
                table: "LfgUsers");

            migrationBuilder.DropColumn(
                name: "PendingEmail",
                table: "LfgUsers");
        }
    }
}
