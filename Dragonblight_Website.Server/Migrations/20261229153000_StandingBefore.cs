using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dragonblight_Website.Server.Migrations
{
    /// <inheritdoc />
    public partial class StandingBefore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LostBefore",
                table: "RatingSnapshots",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RankBefore",
                table: "RatingSnapshots",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RatingBefore",
                table: "RatingSnapshots",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WonBefore",
                table: "RatingSnapshots",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LostBefore",
                table: "RatingSnapshots");

            migrationBuilder.DropColumn(
                name: "RankBefore",
                table: "RatingSnapshots");

            migrationBuilder.DropColumn(
                name: "RatingBefore",
                table: "RatingSnapshots");

            migrationBuilder.DropColumn(
                name: "WonBefore",
                table: "RatingSnapshots");
        }
    }
}
