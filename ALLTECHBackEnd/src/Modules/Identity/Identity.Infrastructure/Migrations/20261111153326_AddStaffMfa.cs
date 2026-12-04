using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStaffMfa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "MfaChallengeExpiresAtUtc",
                schema: "identity",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MfaChallengeFailures",
                schema: "identity",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "MfaChallengeHash",
                schema: "identity",
                table: "Users",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MfaEnabled",
                schema: "identity",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "MfaEnabledAtUtc",
                schema: "identity",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "MfaLastUsedStep",
                schema: "identity",
                table: "Users",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MfaPendingSecretProtected",
                schema: "identity",
                table: "Users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MfaRecoveryCodeHashes",
                schema: "identity",
                table: "Users",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MfaSecretProtected",
                schema: "identity",
                table: "Users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_MfaChallengeHash",
                schema: "identity",
                table: "Users",
                column: "MfaChallengeHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_MfaChallengeHash",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaChallengeExpiresAtUtc",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaChallengeFailures",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaChallengeHash",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaEnabled",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaEnabledAtUtc",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaLastUsedStep",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaPendingSecretProtected",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaRecoveryCodeHashes",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaSecretProtected",
                schema: "identity",
                table: "Users");
        }
    }
}
