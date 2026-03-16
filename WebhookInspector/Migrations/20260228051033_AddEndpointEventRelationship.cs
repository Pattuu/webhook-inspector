using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebhookInspector.Migrations
{
    /// <inheritdoc />
    public partial class AddEndpointEventRelationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Events_EndpointId_ReceivedAtUtc",
                table: "Events",
                columns: new[] { "EndpointId", "ReceivedAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_Events_Endpoints_EndpointId",
                table: "Events",
                column: "EndpointId",
                principalTable: "Endpoints",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Events_Endpoints_EndpointId",
                table: "Events");

            migrationBuilder.DropIndex(
                name: "IX_Events_EndpointId_ReceivedAtUtc",
                table: "Events");
        }
    }
}
