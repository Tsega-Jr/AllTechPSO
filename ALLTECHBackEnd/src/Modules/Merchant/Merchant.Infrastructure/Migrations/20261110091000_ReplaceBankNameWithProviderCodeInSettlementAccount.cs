using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AllTech.Merchants.Infrastructure.DataContexts;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    [DbContext(typeof(MerchantDbContext))]
    [Migration("20261110091000_ReplaceBankNameWithProviderCodeInSettlementAccount")]
    public partial class ReplaceBankNameWithProviderCodeInSettlementAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Ensure the UNIQUE constraint exists on payment."ProviderIntegrations"("ProviderCode")
            // PostgreSQL requires a UNIQUE CONSTRAINT (not just a standalone unique index) for foreign keys.
            migrationBuilder.Sql(@"
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 
        FROM pg_constraint c
        JOIN pg_class t ON c.conrelid = t.oid
        JOIN pg_namespace n ON t.relnamespace = n.oid
        WHERE n.nspname = 'payment'
          AND t.relname = 'ProviderIntegrations'
          AND c.contype = 'u'
    ) THEN
        IF EXISTS (
            SELECT 1 
            FROM pg_indexes 
            WHERE schemaname = 'payment' 
              AND tablename = 'ProviderIntegrations' 
              AND indexname = 'IX_ProviderIntegrations_ProviderCode'
        ) THEN
            ALTER TABLE payment.""ProviderIntegrations"" 
            ADD CONSTRAINT ""UQ_ProviderIntegrations_ProviderCode"" 
            UNIQUE USING INDEX ""IX_ProviderIntegrations_ProviderCode"";
        ELSE
            ALTER TABLE payment.""ProviderIntegrations"" 
            ADD CONSTRAINT ""UQ_ProviderIntegrations_ProviderCode"" 
            UNIQUE (""ProviderCode"");
        END IF;
    END IF;
END $$;
");

            migrationBuilder.AddColumn<string>(
                name: "ProviderCode",
                schema: "merchant",
                table: "SettlementAccounts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            // 2. If existing rows exist in SettlementAccounts, map to matching ProviderCode from payment."ProviderIntegrations"
            migrationBuilder.Sql(@"
UPDATE merchant.""SettlementAccounts"" s
SET ""ProviderCode"" = p.""ProviderCode""
FROM payment.""ProviderIntegrations"" p
WHERE UPPER(TRIM(s.""BankName"")) = UPPER(TRIM(p.""DisplayName""))
   OR UPPER(TRIM(s.""BankName"")) = UPPER(TRIM(p.""ProviderCode""));

-- For any remaining rows where ProviderCode is empty, assign the first available provider if one exists
UPDATE merchant.""SettlementAccounts""
SET ""ProviderCode"" = (SELECT ""ProviderCode"" FROM payment.""ProviderIntegrations"" LIMIT 1)
WHERE (""ProviderCode"" IS NULL OR ""ProviderCode"" = '')
  AND EXISTS (SELECT 1 FROM payment.""ProviderIntegrations"");
");

            migrationBuilder.DropColumn(
                name: "BankName",
                schema: "merchant",
                table: "SettlementAccounts");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementAccounts_ProviderCode",
                schema: "merchant",
                table: "SettlementAccounts",
                column: "ProviderCode");

            migrationBuilder.AddForeignKey(
                name: "FK_SettlementAccounts_ProviderIntegrations_ProviderCode",
                schema: "merchant",
                table: "SettlementAccounts",
                column: "ProviderCode",
                principalSchema: "payment",
                principalTable: "ProviderIntegrations",
                principalColumn: "ProviderCode",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SettlementAccounts_ProviderIntegrations_ProviderCode",
                schema: "merchant",
                table: "SettlementAccounts");

            migrationBuilder.DropIndex(
                name: "IX_SettlementAccounts_ProviderCode",
                schema: "merchant",
                table: "SettlementAccounts");

            migrationBuilder.DropColumn(
                name: "ProviderCode",
                schema: "merchant",
                table: "SettlementAccounts");

            migrationBuilder.AddColumn<string>(
                name: "BankName",
                schema: "merchant",
                table: "SettlementAccounts",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");
        }
    }
}
