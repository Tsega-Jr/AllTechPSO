using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCheckoutAndSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSettled",
                schema: "payment",
                table: "PaymentAttempts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CheckoutSessions",
                schema: "payment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PaymentIntentId = table.Column<Guid>(type: "uuid", nullable: false),
                    BrandingJson = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CheckoutSessions_PaymentIntents_PaymentIntentId",
                        column: x => x.PaymentIntentId,
                        principalSchema: "payment",
                        principalTable: "PaymentIntents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SettlementBatches",
                schema: "payment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchReference = table.Column<string>(type: "text", nullable: false),
                    PeriodStartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PeriodEndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GrossAmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    FeeAmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    NetAmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ItemCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementBatches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SettlementBatchItems",
                schema: "payment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentAttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    FeeAmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementBatchItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SettlementBatchItems_PaymentAttempts_PaymentAttemptId",
                        column: x => x.PaymentAttemptId,
                        principalSchema: "payment",
                        principalTable: "PaymentAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SettlementBatchItems_SettlementBatches_SettlementBatchId",
                        column: x => x.SettlementBatchId,
                        principalSchema: "payment",
                        principalTable: "SettlementBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempts_IsSettled_Status",
                schema: "payment",
                table: "PaymentAttempts",
                columns: new[] { "IsSettled", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutSessions_PaymentIntentId",
                schema: "payment",
                table: "CheckoutSessions",
                column: "PaymentIntentId");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutSessions_Token",
                schema: "payment",
                table: "CheckoutSessions",
                column: "Token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SettlementBatches_BatchReference",
                schema: "payment",
                table: "SettlementBatches",
                column: "BatchReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SettlementBatchItems_PaymentAttemptId",
                schema: "payment",
                table: "SettlementBatchItems",
                column: "PaymentAttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementBatchItems_SettlementBatchId",
                schema: "payment",
                table: "SettlementBatchItems",
                column: "SettlementBatchId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CheckoutSessions",
                schema: "payment");

            migrationBuilder.DropTable(
                name: "SettlementBatchItems",
                schema: "payment");

            migrationBuilder.DropTable(
                name: "SettlementBatches",
                schema: "payment");

            migrationBuilder.DropIndex(
                name: "IX_PaymentAttempts_IsSettled_Status",
                schema: "payment",
                table: "PaymentAttempts");

            migrationBuilder.DropColumn(
                name: "IsSettled",
                schema: "payment",
                table: "PaymentAttempts");
        }
    }
}
