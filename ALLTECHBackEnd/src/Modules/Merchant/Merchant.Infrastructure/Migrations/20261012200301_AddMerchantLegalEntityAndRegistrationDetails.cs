using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantLegalEntityAndRegistrationDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BusinessSector",
                schema: "merchant",
                table: "Merchants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalEntityType",
                schema: "merchant",
                table: "Merchants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PhysicalAddress",
                schema: "merchant",
                table: "Merchants",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationNumber",
                schema: "merchant",
                table: "Merchants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BusinessSector",
                schema: "merchant",
                table: "Merchants");

            migrationBuilder.DropColumn(
                name: "LegalEntityType",
                schema: "merchant",
                table: "Merchants");

            migrationBuilder.DropColumn(
                name: "PhysicalAddress",
                schema: "merchant",
                table: "Merchants");

            migrationBuilder.DropColumn(
                name: "RegistrationNumber",
                schema: "merchant",
                table: "Merchants");
        }
    }
}
