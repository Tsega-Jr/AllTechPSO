using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPayoutIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                schema: "payment",
                table: "Payouts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestHash",
                schema: "payment",
                table: "Payouts",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payouts_MerchantId_IdempotencyKey",
                schema: "payment",
                table: "Payouts",
                columns: new[] { "MerchantId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payouts_MerchantId_IdempotencyKey",
                schema: "payment",
                table: "Payouts");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "payment",
                table: "Payouts");

            migrationBuilder.DropColumn(
                name: "RequestHash",
                schema: "payment",
                table: "Payouts");
        }
    }
}
