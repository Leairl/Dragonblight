using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dragonblight_Website.Server.Migrations.Lfg
{
    /// <inheritdoc />
    public partial class LfgVerifiedCharacters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LfgCharacters_UserId_Game_Region_RealmSlug_Name",
                table: "LfgCharacters");

            migrationBuilder.AddColumn<long>(
                name: "BlizzardId",
                table: "LfgCharacters",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "Level",
                table: "LfgCharacters",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_LfgCharacters_Game_Region_BlizzardId",
                table: "LfgCharacters",
                columns: new[] { "Game", "Region", "BlizzardId" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgCharacters_UserId_Game_Region_BlizzardId",
                table: "LfgCharacters",
                columns: new[] { "UserId", "Game", "Region", "BlizzardId" },
                unique: true,
                filter: "\"BlizzardId\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_LfgCharacters_UserId_Game_Region_RealmSlug_Name",
                table: "LfgCharacters",
                columns: new[] { "UserId", "Game", "Region", "RealmSlug", "Name" });

            //characters entered by hand before they were read from Battle.net: put away, with their postings
            migrationBuilder.Sql("UPDATE \"LfgPostings\" SET \"Status\" = 'Closed', \"UpdatedAt\" = now() "
                + "WHERE \"Status\" = 'Active' AND \"CharacterId\" IN (SELECT \"Id\" FROM \"LfgCharacters\" WHERE \"BlizzardId\" = 0);");
            migrationBuilder.Sql("UPDATE \"LfgCharacters\" SET \"Active\" = false WHERE \"BlizzardId\" = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LfgCharacters_Game_Region_BlizzardId",
                table: "LfgCharacters");

            migrationBuilder.DropIndex(
                name: "IX_LfgCharacters_UserId_Game_Region_BlizzardId",
                table: "LfgCharacters");

            migrationBuilder.DropIndex(
                name: "IX_LfgCharacters_UserId_Game_Region_RealmSlug_Name",
                table: "LfgCharacters");

            migrationBuilder.DropColumn(
                name: "BlizzardId",
                table: "LfgCharacters");

            migrationBuilder.DropColumn(
                name: "Level",
                table: "LfgCharacters");

            migrationBuilder.CreateIndex(
                name: "IX_LfgCharacters_UserId_Game_Region_RealmSlug_Name",
                table: "LfgCharacters",
                columns: new[] { "UserId", "Game", "Region", "RealmSlug", "Name" },
                unique: true);
        }
    }
}
