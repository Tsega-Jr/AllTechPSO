using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWebhookDeliveryPayloadAndDuration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DurationMs",
                schema: "merchant",
                table: "WebhookDeliveryAttempts",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayloadJson",
                schema: "merchant",
                table: "WebhookDeliveries",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DurationMs",
                schema: "merchant",
                table: "WebhookDeliveryAttempts");

            migrationBuilder.DropColumn(
                name: "PayloadJson",
                schema: "merchant",
                table: "WebhookDeliveries");
        }
    }
}
