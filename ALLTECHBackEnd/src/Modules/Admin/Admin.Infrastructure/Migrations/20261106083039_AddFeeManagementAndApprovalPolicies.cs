using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Admin.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeManagementAndApprovalPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_Status",
                schema: "admin",
                table: "ApprovalRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalDecisions_Decision",
                schema: "admin",
                table: "ApprovalDecisions");

            migrationBuilder.AddColumn<string>(
                name: "PolicySnapshot",
                schema: "admin",
                table: "ApprovalRequests",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Priority",
                schema: "admin",
                table: "ApprovalRequests",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "medium");

            migrationBuilder.AddColumn<List<string>>(
                name: "RequestedByRoles",
                schema: "admin",
                table: "ApprovalRequests",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "admin",
                table: "ApprovalPolicies",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisplayName",
                schema: "admin",
                table: "ApprovalPolicies",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "admin",
                table: "ApprovalPolicies",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "RowVersion",
                schema: "admin",
                table: "ApprovalPolicies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TargetModule",
                schema: "admin",
                table: "ApprovalPolicies",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                schema: "admin",
                table: "ApprovalPolicies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedBy",
                schema: "admin",
                table: "ApprovalPolicies",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FeePlans",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SupportedCurrencies = table.Column<List<string>>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    MerchantCategories = table.Column<List<string>>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    InternalNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeePlans", x => x.Id);
                    table.CheckConstraint("CK_FeePlans_Status", "\"Status\" IN ('draft','active','suspended','archived')");
                });

            migrationBuilder.CreateTable(
                name: "ProviderFeeSchedules",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    BasedOnScheduleId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EffectiveFromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EffectiveToUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RowVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProviderFeeSchedules", x => x.Id);
                    table.CheckConstraint("CK_ProviderFeeSchedules_Status", "\"Status\" IN ('draft','pending_approval','scheduled','active','retired','rejected')");
                });

            migrationBuilder.CreateTable(
                name: "FeePlanVersions",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FeePlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    BasedOnVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EffectiveFromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EffectiveToUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ChangeSummary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RowVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeePlanVersions", x => x.Id);
                    table.CheckConstraint("CK_FeePlanVersions_Status", "\"Status\" IN ('draft','pending_approval','scheduled','active','retired','rejected')");
                    table.ForeignKey(
                        name: "FK_FeePlanVersions_FeePlans_FeePlanId",
                        column: x => x.FeePlanId,
                        principalSchema: "admin",
                        principalTable: "FeePlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProviderFeeRules",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    TransactionType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CalculationType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PercentageBps = table.Column<int>(type: "integer", nullable: true),
                    FixedAmountMinor = table.Column<long>(type: "bigint", nullable: true),
                    MinFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    MaxFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProviderFeeRules", x => x.Id);
                    table.CheckConstraint("CK_ProviderFeeRules_CalculationType", "\"CalculationType\" IN ('percentage','fixed','percentage_plus_fixed','tiered')");
                    table.CheckConstraint("CK_ProviderFeeRules_PercentageBps", "\"PercentageBps\" IS NULL OR (\"PercentageBps\" >= 0 AND \"PercentageBps\" <= 10000)");
                    table.ForeignKey(
                        name: "FK_ProviderFeeRules_ProviderFeeSchedules_ScheduleId",
                        column: x => x.ScheduleId,
                        principalSchema: "admin",
                        principalTable: "ProviderFeeSchedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FeeRules",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FeePlanVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    TransactionType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ProviderCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    CalculationType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PercentageBps = table.Column<int>(type: "integer", nullable: true),
                    FixedAmountMinor = table.Column<long>(type: "bigint", nullable: true),
                    MinFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    MaxFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    Tiers = table.Column<string>(type: "jsonb", nullable: true),
                    FeeBearer = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    EffectiveFromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EffectiveToUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeRules", x => x.Id);
                    table.CheckConstraint("CK_FeeRules_CalculationType", "\"CalculationType\" IN ('percentage','fixed','percentage_plus_fixed','tiered')");
                    table.CheckConstraint("CK_FeeRules_FeeBearer", "\"FeeBearer\" IN ('merchant','customer','split')");
                    table.CheckConstraint("CK_FeeRules_PercentageBps", "\"PercentageBps\" IS NULL OR (\"PercentageBps\" >= 0 AND \"PercentageBps\" <= 10000)");
                    table.CheckConstraint("CK_FeeRules_Status", "\"Status\" IN ('active','inactive')");
                    table.CheckConstraint("CK_FeeRules_TransactionType", "\"TransactionType\" IN ('payment','refund','payout')");
                    table.ForeignKey(
                        name: "FK_FeeRules_FeePlanVersions_FeePlanVersionId",
                        column: x => x.FeePlanVersionId,
                        principalSchema: "admin",
                        principalTable: "FeePlanVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MerchantFeeOverrides",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MerchantNameSnapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    FeeRuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalPercentageBps = table.Column<int>(type: "integer", nullable: true),
                    OriginalFixedAmountMinor = table.Column<long>(type: "bigint", nullable: true),
                    OverridePercentageBps = table.Column<int>(type: "integer", nullable: true),
                    OverrideFixedAmountMinor = table.Column<long>(type: "bigint", nullable: true),
                    OverrideMinFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    OverrideMaxFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    EffectiveFromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantFeeOverrides", x => x.Id);
                    table.CheckConstraint("CK_MerchantFeeOverrides_Status", "\"Status\" IN ('pending_approval','active','expired','revoked','rejected')");
                    table.ForeignKey(
                        name: "FK_MerchantFeeOverrides_FeeRules_FeeRuleId",
                        column: x => x.FeeRuleId,
                        principalSchema: "admin",
                        principalTable: "FeeRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_Priority",
                schema: "admin",
                table: "ApprovalRequests",
                sql: "\"Priority\" IN ('low','medium','high','critical')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_Status",
                schema: "admin",
                table: "ApprovalRequests",
                sql: "\"Status\" IN ('pending','approved','rejected','cancelled','expired','changes_requested')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalDecisions_Decision",
                schema: "admin",
                table: "ApprovalDecisions",
                sql: "\"Decision\" IN ('approved','rejected','cancelled','changes_requested')");

            migrationBuilder.CreateIndex(
                name: "IX_FeePlans_PlanCode",
                schema: "admin",
                table: "FeePlans",
                column: "PlanCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeePlans_Status",
                schema: "admin",
                table: "FeePlans",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_FeePlanVersions_ApprovalRequestId",
                schema: "admin",
                table: "FeePlanVersions",
                column: "ApprovalRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_FeePlanVersions_FeePlanId_VersionNumber",
                schema: "admin",
                table: "FeePlanVersions",
                columns: new[] { "FeePlanId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeePlanVersions_Status",
                schema: "admin",
                table: "FeePlanVersions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_FeeRules_FeePlanVersionId",
                schema: "admin",
                table: "FeeRules",
                column: "FeePlanVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantFeeOverrides_ApprovalRequestId",
                schema: "admin",
                table: "MerchantFeeOverrides",
                column: "ApprovalRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantFeeOverrides_FeeRuleId",
                schema: "admin",
                table: "MerchantFeeOverrides",
                column: "FeeRuleId");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantFeeOverrides_MerchantId_Status",
                schema: "admin",
                table: "MerchantFeeOverrides",
                columns: new[] { "MerchantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ProviderFeeRules_ScheduleId",
                schema: "admin",
                table: "ProviderFeeRules",
                column: "ScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_ProviderFeeSchedules_ApprovalRequestId",
                schema: "admin",
                table: "ProviderFeeSchedules",
                column: "ApprovalRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ProviderFeeSchedules_ProviderCode_VersionNumber",
                schema: "admin",
                table: "ProviderFeeSchedules",
                columns: new[] { "ProviderCode", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MerchantFeeOverrides",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "ProviderFeeRules",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "FeeRules",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "ProviderFeeSchedules",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "FeePlanVersions",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "FeePlans",
                schema: "admin");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_Priority",
                schema: "admin",
                table: "ApprovalRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_Status",
                schema: "admin",
                table: "ApprovalRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalDecisions_Decision",
                schema: "admin",
                table: "ApprovalDecisions");

            migrationBuilder.DropColumn(
                name: "PolicySnapshot",
                schema: "admin",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "Priority",
                schema: "admin",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "RequestedByRoles",
                schema: "admin",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "admin",
                table: "ApprovalPolicies");

            migrationBuilder.DropColumn(
                name: "DisplayName",
                schema: "admin",
                table: "ApprovalPolicies");

            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "admin",
                table: "ApprovalPolicies");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "admin",
                table: "ApprovalPolicies");

            migrationBuilder.DropColumn(
                name: "TargetModule",
                schema: "admin",
                table: "ApprovalPolicies");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                schema: "admin",
                table: "ApprovalPolicies");

            migrationBuilder.DropColumn(
                name: "UpdatedBy",
                schema: "admin",
                table: "ApprovalPolicies");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_Status",
                schema: "admin",
                table: "ApprovalRequests",
                sql: "\"Status\" IN ('pending','approved','rejected','cancelled','expired')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalDecisions_Decision",
                schema: "admin",
                table: "ApprovalDecisions",
                sql: "\"Decision\" IN ('approved','rejected','cancelled')");
        }
    }
}
