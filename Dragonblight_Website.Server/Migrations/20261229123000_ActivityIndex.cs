using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dragonblight_Website.Server.Migrations
{
    /// <inheritdoc />
    public partial class ActivityIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            //on a big table it can be built by hand before the deploy, with CREATE INDEX CONCURRENTLY, and is kept here
            migrationBuilder.Sql("""
                CREATE INDEX IF NOT EXISTS "IX_RatingSnapshots_Flavor_Region_Bracket_RecordedAt"
                ON "RatingSnapshots" ("Flavor", "Region", "Bracket", "RecordedAt");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RatingSnapshots_Flavor_Region_Bracket_RecordedAt",
                table: "RatingSnapshots");
        }
    }
}
