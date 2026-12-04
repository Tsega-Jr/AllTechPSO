using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Admin.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AlignAdminConfigOpsToSpec : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP TABLE IF EXISTS admin."Disputes";""");
            migrationBuilder.Sql("""DROP TABLE IF EXISTS admin."ReconciliationExceptions";""");
            migrationBuilder.Sql("""DROP TABLE IF EXISTS admin."Refunds";""");
            migrationBuilder.Sql("""DROP TABLE IF EXISTS admin."RiskIncidents";""");
            migrationBuilder.Sql("""DROP TABLE IF EXISTS admin."Settlements";""");

            migrationBuilder.Sql(
                """
                ALTER TABLE admin."OperationalAlerts"
                ALTER COLUMN "Payload" TYPE jsonb
                USING CASE
                    WHEN "Payload" IS NULL OR btrim("Payload") = '' THEN NULL
                    ELSE "Payload"::jsonb
                END;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_OperationalAlerts_Severity",
                schema: "admin",
                table: "OperationalAlerts",
                sql: "\"Severity\" IN ('info', 'warning', 'critical')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OperationalAlerts_Status",
                schema: "admin",
                table: "OperationalAlerts",
                sql: "\"Status\" IN ('open', 'acknowledged', 'resolved')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ConfigurationVersions_Status",
                schema: "admin",
                table: "ConfigurationVersions",
                sql: "\"Status\" IN ('draft', 'pending_approval', 'active', 'retired')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OperationalAlerts_Severity",
                schema: "admin",
                table: "OperationalAlerts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OperationalAlerts_Status",
                schema: "admin",
                table: "OperationalAlerts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ConfigurationVersions_Status",
                schema: "admin",
                table: "ConfigurationVersions");

            migrationBuilder.AlterColumn<string>(
                name: "Payload",
                schema: "admin",
                table: "OperationalAlerts",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "jsonb",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "Disputes",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    AssignedTo = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    Resolution = table.Column<string>(type: "text", nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Disputes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReconciliationExceptions",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActualAmount = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    DetectedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Difference = table.Column<long>(type: "bigint", nullable: true),
                    ExpectedAmount = table.Column<long>(type: "bigint", nullable: true),
                    ProviderReference = table.Column<string>(type: "text", nullable: true),
                    Resolution = table.Column<string>(type: "text", nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolvedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Source = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReconciliationExceptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Refunds",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderReference = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Refunds", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RiskIncidents",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RuleType = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskIncidents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Settlements",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ArrivalDate = table.Column<DateOnly>(type: "date", nullable: true),
                    BankFileReference = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    DestinationRef = table.Column<string>(type: "text", nullable: true),
                    DestinationType = table.Column<string>(type: "text", nullable: true),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settlements", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Disputes_MerchantId",
                schema: "admin",
                table: "Disputes",
                column: "MerchantId");

            migrationBuilder.CreateIndex(
                name: "IX_Disputes_Status",
                schema: "admin",
                table: "Disputes",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationExceptions_DetectedAt",
                schema: "admin",
                table: "ReconciliationExceptions",
                column: "DetectedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationExceptions_Status",
                schema: "admin",
                table: "ReconciliationExceptions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_MerchantId",
                schema: "admin",
                table: "Refunds",
                column: "MerchantId");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_Status",
                schema: "admin",
                table: "Refunds",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_TransactionId",
                schema: "admin",
                table: "Refunds",
                column: "TransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_RiskIncidents_MerchantId",
                schema: "admin",
                table: "RiskIncidents",
                column: "MerchantId");

            migrationBuilder.CreateIndex(
                name: "IX_RiskIncidents_Status",
                schema: "admin",
                table: "RiskIncidents",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_MerchantId",
                schema: "admin",
                table: "Settlements",
                column: "MerchantId");

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_Status",
                schema: "admin",
                table: "Settlements",
                column: "Status");
        }
    }
}
