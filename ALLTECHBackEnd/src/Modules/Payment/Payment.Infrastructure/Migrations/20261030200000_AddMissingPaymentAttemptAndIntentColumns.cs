using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AllTech.Payments.Infrastructure.DataContexts;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    /// <summary>
    /// Adds columns that the PaymentIntent and PaymentAttempt models map but no earlier
    /// migration created. All columns are nullable, so existing rows are unaffected.
    /// </summary>
    [DbContext(typeof(PaymentDbContext))]
    [Migration("20261030200000_AddMissingPaymentAttemptAndIntentColumns")]
    public partial class AddMissingPaymentAttemptAndIntentColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProviderCode",
                schema: "payment",
                table: "PaymentAttempts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayerIdentifier",
                schema: "payment",
                table: "PaymentAttempts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RedirectUrl",
                schema: "payment",
                table: "PaymentAttempts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredProvider",
                schema: "payment",
                table: "PaymentIntents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CallbackUrl",
                schema: "payment",
                table: "PaymentIntents",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CallbackUrl",
                schema: "payment",
                table: "PaymentIntents");

            migrationBuilder.DropColumn(
                name: "PreferredProvider",
                schema: "payment",
                table: "PaymentIntents");

            migrationBuilder.DropColumn(
                name: "RedirectUrl",
                schema: "payment",
                table: "PaymentAttempts");

            migrationBuilder.DropColumn(
                name: "PayerIdentifier",
                schema: "payment",
                table: "PaymentAttempts");

            migrationBuilder.DropColumn(
                name: "ProviderCode",
                schema: "payment",
                table: "PaymentAttempts");
        }
    }
}
