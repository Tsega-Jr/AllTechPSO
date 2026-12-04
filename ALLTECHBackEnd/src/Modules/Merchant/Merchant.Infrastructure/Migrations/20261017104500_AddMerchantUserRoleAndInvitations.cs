using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantUserRoleAndInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Role",
                schema: "merchant",
                table: "MerchantUsers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Owner");

            migrationBuilder.AddColumn<string>(
                name: "InvitationToken",
                schema: "merchant",
                table: "MerchantUsers",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InvitationExpiresAtUtc",
                schema: "merchant",
                table: "MerchantUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InvitedByUserId",
                schema: "merchant",
                table: "MerchantUsers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MerchantUsers_InvitationToken",
                schema: "merchant",
                table: "MerchantUsers",
                column: "InvitationToken");

            migrationBuilder.Sql(@"
DO $$ 
BEGIN 
    IF EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = 'merchant_demo') THEN
        ALTER TABLE merchant_demo.""MerchantUsers"" ADD COLUMN IF NOT EXISTS ""Role"" character varying(32) NOT NULL DEFAULT 'Owner';
        ALTER TABLE merchant_demo.""MerchantUsers"" ADD COLUMN IF NOT EXISTS ""InvitationToken"" character varying(128);
        ALTER TABLE merchant_demo.""MerchantUsers"" ADD COLUMN IF NOT EXISTS ""InvitationExpiresAtUtc"" timestamp with time zone;
        ALTER TABLE merchant_demo.""MerchantUsers"" ADD COLUMN IF NOT EXISTS ""InvitedByUserId"" uuid;
        CREATE INDEX IF NOT EXISTS ""IX_MerchantUsers_InvitationToken"" ON merchant_demo.""MerchantUsers"" (""InvitationToken"");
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
        DROP INDEX IF EXISTS merchant_demo.""IX_MerchantUsers_InvitationToken"";
        ALTER TABLE merchant_demo.""MerchantUsers"" DROP COLUMN IF EXISTS ""InvitedByUserId"";
        ALTER TABLE merchant_demo.""MerchantUsers"" DROP COLUMN IF EXISTS ""InvitationExpiresAtUtc"";
        ALTER TABLE merchant_demo.""MerchantUsers"" DROP COLUMN IF EXISTS ""InvitationToken"";
        ALTER TABLE merchant_demo.""MerchantUsers"" DROP COLUMN IF EXISTS ""Role"";
    END IF;
END $$;
");

            migrationBuilder.DropIndex(
                name: "IX_MerchantUsers_InvitationToken",
                schema: "merchant",
                table: "MerchantUsers");

            migrationBuilder.DropColumn(
                name: "InvitationExpiresAtUtc",
                schema: "merchant",
                table: "MerchantUsers");

            migrationBuilder.DropColumn(
                name: "InvitationToken",
                schema: "merchant",
                table: "MerchantUsers");

            migrationBuilder.DropColumn(
                name: "InvitedByUserId",
                schema: "merchant",
                table: "MerchantUsers");

            migrationBuilder.DropColumn(
                name: "Role",
                schema: "merchant",
                table: "MerchantUsers");
        }
    }
}
