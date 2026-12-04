using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIsSandboxToPaymentEntities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "Transactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "SettlementBatches",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "Payouts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "PaymentLinks",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "PaymentIntents",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "PaymentAttempts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "LedgerEntries",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSandbox",
                schema: "payment",
                table: "LedgerAccounts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentIntents_MerchantId_IsSandbox",
                schema: "payment",
                table: "PaymentIntents",
                columns: new[] { "MerchantId", "IsSandbox" });

            // Backfill: intents created with a test key were marked in metadata before this
            // column existed. Carry that mark into the column, then to their attempts and
            // transactions, so existing sandbox data is isolated from live data.
            migrationBuilder.Sql(@"
                UPDATE payment.""PaymentIntents""
                SET ""IsSandbox"" = true
                WHERE ""Metadata"" ->> 'Sandbox' = 'true';");

            migrationBuilder.Sql(@"
                UPDATE payment.""PaymentAttempts"" a
                SET ""IsSandbox"" = true
                FROM payment.""PaymentIntents"" i
                WHERE a.""PaymentIntentId"" = i.""Id"" AND i.""IsSandbox"";");

            migrationBuilder.Sql(@"
                UPDATE payment.""Transactions"" t
                SET ""IsSandbox"" = true
                FROM payment.""PaymentIntents"" i
                WHERE t.""PaymentIntentId"" = i.""Id"" AND i.""IsSandbox"";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentIntents_MerchantId_IsSandbox",
                schema: "payment",
                table: "PaymentIntents");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "SettlementBatches");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "Payouts");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "PaymentLinks");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "PaymentIntents");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "PaymentAttempts");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "LedgerEntries");

            migrationBuilder.DropColumn(
                name: "IsSandbox",
                schema: "payment",
                table: "LedgerAccounts");
        }
    }
}
