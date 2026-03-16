using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebhookInspector.Migrations
{
    /// <inheritdoc />
    public partial class AddEndpointName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Endpoints",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Name",
                table: "Endpoints");
        }
    }
}
