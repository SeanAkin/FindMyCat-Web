using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FindMyCat.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGeolocationAndHologramOrgCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GeolocationApiKeyProtected",
                table: "SharedCredentials",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HologramOrgId",
                table: "SharedCredentials",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GeolocationApiKeyProtected",
                table: "SharedCredentials");

            migrationBuilder.DropColumn(
                name: "HologramOrgId",
                table: "SharedCredentials");
        }
    }
}
