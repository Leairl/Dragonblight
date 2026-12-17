using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dragonblight_Website.Server.Migrations.Lfg
{
    /// <inheritdoc />
    public partial class LfgPostingVoice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Schedule",
                table: "LfgPostings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Voice",
                table: "LfgPostings",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Schedule",
                table: "LfgPostings");

            migrationBuilder.DropColumn(
                name: "Voice",
                table: "LfgPostings");
        }
    }
}
