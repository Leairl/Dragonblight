using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dragonblight_Website.Server.Migrations.Lfg
{
    /// <inheritdoc />
    public partial class LfgLastActive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastActiveAt",
                table: "LfgUsers",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            //until they're next seen, players were last active when they last signed in
            migrationBuilder.Sql("UPDATE \"LfgUsers\" SET \"LastActiveAt\" = \"LastSignInAt\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastActiveAt",
                table: "LfgUsers");
        }
    }
}
