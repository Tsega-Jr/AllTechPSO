using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Admin.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLogsAndApprovalPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ApprovalPolicies",
                schema: "admin",
                columns: table => new
                {
                    ActionType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ProposerPermission = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ApproverPermission = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RequiredApprovals = table.Column<int>(type: "integer", nullable: false),
                    AmountThresholdMinor = table.Column<long>(type: "bigint", nullable: true),
                    ExpiryHours = table.Column<int>(type: "integer", nullable: false),
                    StepUpRequired = table.Column<bool>(type: "boolean", nullable: false),
                    ForbiddenSameRole = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalPolicies", x => x.ActionType);
                });

            migrationBuilder.CreateTable(
                name: "audit_logs",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SourceModule = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ActorRoleSnapshot = table.Column<string>(type: "text", nullable: true),
                    Action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    EntityType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    EntityId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReasonText = table.Column<string>(type: "text", nullable: true),
                    Before = table.Column<string>(type: "jsonb", nullable: true),
                    After = table.Column<string>(type: "jsonb", nullable: true),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "text", nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ApprovalId = table.Column<Guid>(type: "uuid", nullable: true),
                    PrevHash = table.Column<string>(type: "text", nullable: true),
                    Hash = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.Id);
                    table.CheckConstraint("CK_AuditLogs_ActorType", "\"ActorType\" IN ('staff','merchant_user','system','provider')");
                    table.CheckConstraint("CK_AuditLogs_Outcome", "\"Outcome\" IN ('success','denied','failed')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_ActorId_OccurredAtUtc",
                schema: "admin",
                table: "audit_logs",
                columns: new[] { "ActorId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_CorrelationId",
                schema: "admin",
                table: "audit_logs",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_EventId",
                schema: "admin",
                table: "audit_logs",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_MerchantId_OccurredAtUtc",
                schema: "admin",
                table: "audit_logs",
                columns: new[] { "MerchantId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_OccurredAtUtc_SourceModule",
                schema: "admin",
                table: "audit_logs",
                columns: new[] { "OccurredAtUtc", "SourceModule" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApprovalPolicies",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "audit_logs",
                schema: "admin");
        }
    }
}
