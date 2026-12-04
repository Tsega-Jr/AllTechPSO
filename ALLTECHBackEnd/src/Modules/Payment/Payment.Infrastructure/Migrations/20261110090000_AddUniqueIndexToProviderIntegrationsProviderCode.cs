using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AllTech.Payments.Infrastructure.DataContexts;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    [DbContext(typeof(PaymentDbContext))]
    [Migration("20261110090000_AddUniqueIndexToProviderIntegrationsProviderCode")]
    public partial class AddUniqueIndexToProviderIntegrationsProviderCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ProviderIntegrations_ProviderCode",
                schema: "payment",
                table: "ProviderIntegrations",
                column: "ProviderCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProviderIntegrations_ProviderCode",
                schema: "payment",
                table: "ProviderIntegrations");
        }
    }
}

