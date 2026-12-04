using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Admin.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdminOutbox",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovalId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetModule = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Endpoint = table.Column<string>(type: "text", nullable: false),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    LastError = table.Column<string>(type: "text", nullable: true),
                    ProcessedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminOutbox", x => x.Id);
                    table.CheckConstraint("CK_AdminOutbox_Status", "\"Status\" IN ('pending','processing','delivered','failed','dead')");
                });

            migrationBuilder.CreateTable(
                name: "ApprovalRequests",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TargetModule = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetEntityType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TargetEntityId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProposalJson = table.Column<string>(type: "jsonb", nullable: false),
                    CurrentJson = table.Column<string>(type: "jsonb", nullable: false),
                    RiskLevel = table.Column<string>(type: "text", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RequiredApprovals = table.Column<int>(type: "integer", nullable: false),
                    ExecutionState = table.Column<string>(type: "text", nullable: false),
                    ExecutionRef = table.Column<string>(type: "text", nullable: true),
                    OwnerVersion = table.Column<string>(type: "text", nullable: true),
                    LastError = table.Column<string>(type: "text", nullable: true),
                    RowVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalRequests", x => x.Id);
                    table.CheckConstraint("CK_ApprovalRequests_ExecutionState", "\"ExecutionState\" IN ('not_started','applying','applied','failed','rejected_by_owner')");
                    table.CheckConstraint("CK_ApprovalRequests_Status", "\"Status\" IN ('pending','approved','rejected','cancelled','expired')");
                });

            migrationBuilder.CreateTable(
                name: "ApprovalDecisions",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalDecisions", x => x.Id);
                    table.CheckConstraint("CK_ApprovalDecisions_Decision", "\"Decision\" IN ('approved','rejected','cancelled')");
                    table.ForeignKey(
                        name: "FK_ApprovalDecisions_ApprovalRequests_ApprovalId",
                        column: x => x.ApprovalId,
                        principalSchema: "admin",
                        principalTable: "ApprovalRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdminOutbox_IdempotencyKey",
                schema: "admin",
                table: "AdminOutbox",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdminOutbox_Status_NextAttemptAtUtc",
                schema: "admin",
                table: "AdminOutbox",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalDecisions_ApprovalId",
                schema: "admin",
                table: "ApprovalDecisions",
                column: "ApprovalId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequests_ActionType_TargetEntityId",
                schema: "admin",
                table: "ApprovalRequests",
                columns: new[] { "ActionType", "TargetEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequests_Status_RequestedBy",
                schema: "admin",
                table: "ApprovalRequests",
                columns: new[] { "Status", "RequestedBy" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdminOutbox",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "ApprovalDecisions",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "ApprovalRequests",
                schema: "admin");
        }
    }
}
