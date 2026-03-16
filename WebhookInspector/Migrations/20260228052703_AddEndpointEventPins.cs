using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebhookInspector.Migrations
{
    /// <inheritdoc />
    public partial class AddEndpointEventPins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPinned",
                table: "Events",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsPinned",
                table: "Endpoints",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsPinned",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "IsPinned",
                table: "Endpoints");
        }
    }
}
