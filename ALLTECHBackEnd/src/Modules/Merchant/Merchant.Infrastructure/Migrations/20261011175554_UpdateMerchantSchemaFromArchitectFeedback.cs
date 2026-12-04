using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateMerchantSchemaFromArchitectFeedback : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAtUtc",
                schema: "merchant",
                table: "MerchantLimits",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedBy",
                schema: "merchant",
                table: "MerchantLimits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OverrideReason",
                schema: "merchant",
                table: "MerchantLimits",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PepCheckedAtUtc",
                schema: "merchant",
                table: "BeneficialOwners",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PepReviewDueAtUtc",
                schema: "merchant",
                table: "BeneficialOwners",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MerchantFeeInvoices",
                schema: "merchant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    FeeAmount = table.Column<long>(type: "bigint", nullable: false),
                    VatAmount = table.Column<long>(type: "bigint", nullable: false),
                    TotalAmount = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantFeeInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MerchantFeeInvoices_Merchants_MerchantId",
                        column: x => x.MerchantId,
                        principalSchema: "merchant",
                        principalTable: "Merchants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MerchantStatusHistories",
                schema: "merchant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    OldStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    NewStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ChangedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantStatusHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MerchantStatusHistories_Merchants_MerchantId",
                        column: x => x.MerchantId,
                        principalSchema: "merchant",
                        principalTable: "Merchants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantFeeInvoices_InvoiceNumber",
                schema: "merchant",
                table: "MerchantFeeInvoices",
                column: "InvoiceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MerchantFeeInvoices_IssuedAtUtc",
                schema: "merchant",
                table: "MerchantFeeInvoices",
                column: "IssuedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantFeeInvoices_MerchantId",
                schema: "merchant",
                table: "MerchantFeeInvoices",
                column: "MerchantId");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantStatusHistories_CreatedAtUtc",
                schema: "merchant",
                table: "MerchantStatusHistories",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantStatusHistories_MerchantId",
                schema: "merchant",
                table: "MerchantStatusHistories",
                column: "MerchantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MerchantFeeInvoices",
                schema: "merchant");

            migrationBuilder.DropTable(
                name: "MerchantStatusHistories",
                schema: "merchant");

            migrationBuilder.DropColumn(
                name: "ApprovedAtUtc",
                schema: "merchant",
                table: "MerchantLimits");

            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                schema: "merchant",
                table: "MerchantLimits");

            migrationBuilder.DropColumn(
                name: "OverrideReason",
                schema: "merchant",
                table: "MerchantLimits");

            migrationBuilder.DropColumn(
                name: "PepCheckedAtUtc",
                schema: "merchant",
                table: "BeneficialOwners");

            migrationBuilder.DropColumn(
                name: "PepReviewDueAtUtc",
                schema: "merchant",
                table: "BeneficialOwners");
        }
    }
}
