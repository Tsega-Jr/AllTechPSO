using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentLinkIdAndRiskCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PaymentLinkId",
                schema: "payment",
                table: "PaymentIntents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RiskCases",
                schema: "payment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentIntentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CaseType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    DeadlineUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolutionNote = table.Column<string>(type: "text", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskCases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RiskEvidences",
                schema: "payment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RiskCaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedByMerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    StoredPath = table.Column<string>(type: "text", nullable: false),
                    MimeType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskEvidences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RiskEvidences_RiskCases_RiskCaseId",
                        column: x => x.RiskCaseId,
                        principalSchema: "payment",
                        principalTable: "RiskCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentIntents_PaymentLinkId",
                schema: "payment",
                table: "PaymentIntents",
                column: "PaymentLinkId",
                filter: "\"PaymentLinkId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RiskCases_MerchantId_Status",
                schema: "payment",
                table: "RiskCases",
                columns: new[] { "MerchantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskCases_PaymentIntentId",
                schema: "payment",
                table: "RiskCases",
                column: "PaymentIntentId",
                filter: "\"PaymentIntentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RiskEvidences_RiskCaseId",
                schema: "payment",
                table: "RiskEvidences",
                column: "RiskCaseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RiskEvidences",
                schema: "payment");

            migrationBuilder.DropTable(
                name: "RiskCases",
                schema: "payment");

            migrationBuilder.DropIndex(
                name: "IX_PaymentIntents_PaymentLinkId",
                schema: "payment",
                table: "PaymentIntents");

            migrationBuilder.DropColumn(
                name: "PaymentLinkId",
                schema: "payment",
                table: "PaymentIntents");
        }
    }
}
