using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantAuditLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MerchantAuditLogs",
                schema: "merchant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ActionType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FieldName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    OldValue = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    NewValue = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantAuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MerchantAuditLogs_Merchants_MerchantId",
                        column: x => x.MerchantId,
                        principalSchema: "merchant",
                        principalTable: "Merchants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAuditLogs_ActionType",
                schema: "merchant",
                table: "MerchantAuditLogs",
                column: "ActionType");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAuditLogs_CreatedAtUtc",
                schema: "merchant",
                table: "MerchantAuditLogs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAuditLogs_MerchantId",
                schema: "merchant",
                table: "MerchantAuditLogs",
                column: "MerchantId");

            migrationBuilder.Sql(@"
DO $$ 
BEGIN 
    IF EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = 'merchant_demo') THEN
        CREATE TABLE IF NOT EXISTS merchant_demo.""MerchantAuditLogs"" (LIKE merchant.""MerchantAuditLogs"" INCLUDING ALL);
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
    IF EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = 'merchant_demo') THEN
        DROP TABLE IF EXISTS merchant_demo.""MerchantAuditLogs"" CASCADE;
    END IF;
END $$;
");

            migrationBuilder.DropTable(
                name: "MerchantAuditLogs",
                schema: "merchant");
        }
    }
}
