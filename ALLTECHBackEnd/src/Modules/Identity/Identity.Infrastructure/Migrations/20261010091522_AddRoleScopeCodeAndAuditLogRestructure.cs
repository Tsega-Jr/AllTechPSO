using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRoleScopeCodeAndAuditLogRestructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Roles_Name",
                schema: "identity",
                table: "Roles");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Action",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_ActorUserId",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_TargetId",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "ActorEmail",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "Detail",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.RenameColumn(
                name: "TargetType",
                schema: "identity",
                table: "AuditLogs",
                newName: "ResourceType");

            migrationBuilder.RenameColumn(
                name: "TargetId",
                schema: "identity",
                table: "AuditLogs",
                newName: "ResourceId");

            migrationBuilder.DropColumn(
                name: "ActorUserId",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.AddColumn<Guid>(
                name: "MerchantId",
                schema: "identity",
                table: "AuditLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                schema: "identity",
                table: "Roles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Scope",
                schema: "identity",
                table: "Roles",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(
                """TRUNCATE TABLE identity."AuditLogs";""");

            migrationBuilder.Sql(
                """ALTER TABLE identity."AuditLogs" DROP CONSTRAINT "PK_AuditLogs";""");

            migrationBuilder.Sql(
                """ALTER TABLE identity."AuditLogs" ALTER COLUMN "Id" TYPE bigint USING 0;""");

            migrationBuilder.Sql(
                """CREATE SEQUENCE identity."AuditLogs_Id_seq" AS bigint OWNED BY identity."AuditLogs"."Id";""");

            migrationBuilder.Sql(
                """ALTER TABLE identity."AuditLogs" ALTER COLUMN "Id" SET DEFAULT nextval('identity."AuditLogs_Id_seq"');""");

            migrationBuilder.Sql(
                """ALTER TABLE identity."AuditLogs" ADD CONSTRAINT "PK_AuditLogs" PRIMARY KEY ("Id");""");

            migrationBuilder.AddColumn<Guid>(
                name: "ActorId",
                schema: "identity",
                table: "AuditLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActorType",
                schema: "identity",
                table: "AuditLogs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorrelationId",
                schema: "identity",
                table: "AuditLogs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NewValues",
                schema: "identity",
                table: "AuditLogs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OldValues",
                schema: "identity",
                table: "AuditLogs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                schema: "identity",
                table: "AuditLogs",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            // Backfill Scope and Code for existing seeded roles before creating the unique index.
            migrationBuilder.Sql(
                """
                UPDATE identity."Roles"
                SET "Scope" = 'platform',
                    "Code"  = lower(replace("Name", ' ', '_'))
                WHERE "Scope" = '' OR "Code" = '';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Scope_Code",
                schema: "identity",
                table: "Roles",
                columns: new[] { "Scope", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_ActorId_CreatedAtUtc",
                schema: "identity",
                table: "AuditLogs",
                columns: new[] { "ActorId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_MerchantId_CreatedAtUtc",
                schema: "identity",
                table: "AuditLogs",
                columns: new[] { "MerchantId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_ResourceType_ResourceId",
                schema: "identity",
                table: "AuditLogs",
                columns: new[] { "ResourceType", "ResourceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Roles_Scope_Code",
                schema: "identity",
                table: "Roles");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_ActorId_CreatedAtUtc",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_MerchantId_CreatedAtUtc",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_ResourceType_ResourceId",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "Code",
                schema: "identity",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "Scope",
                schema: "identity",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "ActorId",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "ActorType",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "CorrelationId",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "NewValues",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "OldValues",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "UserAgent",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.RenameColumn(
                name: "ResourceType",
                schema: "identity",
                table: "AuditLogs",
                newName: "TargetType");

            migrationBuilder.RenameColumn(
                name: "ResourceId",
                schema: "identity",
                table: "AuditLogs",
                newName: "TargetId");

            migrationBuilder.DropColumn(
                name: "MerchantId",
                schema: "identity",
                table: "AuditLogs");

            migrationBuilder.AddColumn<Guid>(
                name: "ActorUserId",
                schema: "identity",
                table: "AuditLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                schema: "identity",
                table: "AuditLogs",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint")
                .OldAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn);

            migrationBuilder.AddColumn<string>(
                name: "ActorEmail",
                schema: "identity",
                table: "AuditLogs",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Detail",
                schema: "identity",
                table: "AuditLogs",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Name",
                schema: "identity",
                table: "Roles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Action",
                schema: "identity",
                table: "AuditLogs",
                column: "Action");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_ActorUserId",
                schema: "identity",
                table: "AuditLogs",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_TargetId",
                schema: "identity",
                table: "AuditLogs",
                column: "TargetId");
        }
    }
}
