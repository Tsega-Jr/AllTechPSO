using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReconciliationTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReconciliationStatements",
                schema: "payment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderCode = table.Column<string>(type: "text", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    StatementDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PeriodStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PeriodEnd = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TotalAmountClaimed = table.Column<long>(type: "bigint", nullable: false),
                    TotalFeesClaimed = table.Column<long>(type: "bigint", nullable: false),
                    TotalLineItems = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    SourceReference = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReconciliationStatements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReconciliationItems",
                schema: "payment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StatementId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderCode = table.Column<string>(type: "text", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProviderTransactionId = table.Column<string>(type: "text", nullable: true),
                    ProviderReference = table.Column<string>(type: "text", nullable: true),
                    ProviderAmount = table.Column<long>(type: "bigint", nullable: false),
                    ProviderFee = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    ProviderTransactionDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    MatchStatus = table.Column<string>(type: "text", nullable: false),
                    MatchedTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    InternalAmount = table.Column<long>(type: "bigint", nullable: true),
                    AmountDiscrepancy = table.Column<long>(type: "bigint", nullable: true),
                    FeeDiscrepancy = table.Column<long>(type: "bigint", nullable: true),
                    DiscrepancyReason = table.Column<string>(type: "text", nullable: true),
                    ExceptionStatus = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReconciliationItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReconciliationItems_ReconciliationStatements_StatementId",
                        column: x => x.StatementId,
                        principalSchema: "payment",
                        principalTable: "ReconciliationStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationStatements_ProviderCode_StatementDate_MerchantId",
                schema: "payment",
                table: "ReconciliationStatements",
                columns: new[] { "ProviderCode", "StatementDate", "MerchantId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationStatements_Status",
                schema: "payment",
                table: "ReconciliationStatements",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationItems_StatementId",
                schema: "payment",
                table: "ReconciliationItems",
                column: "StatementId");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationItems_MatchStatus",
                schema: "payment",
                table: "ReconciliationItems",
                column: "MatchStatus");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationItems_ProviderTransactionId",
                schema: "payment",
                table: "ReconciliationItems",
                column: "ProviderTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationItems_MatchedTransactionId",
                schema: "payment",
                table: "ReconciliationItems",
                column: "MatchedTransactionId",
                filter: "\"MatchedTransactionId\" IS NOT NULL");

            migrationBuilder.Sql(@"
DO $$ 
BEGIN 
    IF EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = 'payment_demo') THEN
        CREATE TABLE IF NOT EXISTS payment_demo.""ReconciliationStatements"" (LIKE payment.""ReconciliationStatements"" INCLUDING ALL);
        CREATE TABLE IF NOT EXISTS payment_demo.""ReconciliationItems"" (LIKE payment.""ReconciliationItems"" INCLUDING DEFAULTS INCLUDING CONSTRAINTS);
    END IF;
END $$;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$ 
BEGIN 
    IF EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = 'payment_demo') THEN
        DROP TABLE IF EXISTS payment_demo.""ReconciliationItems"";
        DROP TABLE IF EXISTS payment_demo.""ReconciliationStatements"";
    END IF;
END $$;
");
            migrationBuilder.DropTable(
                name: "ReconciliationItems",
                schema: "payment");

            migrationBuilder.DropTable(
                name: "ReconciliationStatements",
                schema: "payment");
        }
    }
}
