using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dragonblight_Website.Server.Migrations.Lfg
{
    /// <inheritdoc />
    public partial class LfgAltVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HiddenFromAlts",
                table: "LfgCharacters",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HiddenFromAlts",
                table: "LfgCharacters");
        }
    }
}
