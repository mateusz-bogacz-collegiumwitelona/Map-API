using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaceOsmId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "OsmId",
                table: "Places",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Places_OsmId",
                table: "Places",
                column: "OsmId",
                unique: true,
                filter: "\"OsmId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Places_OsmId",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "OsmId",
                table: "Places");
        }
    }
}
