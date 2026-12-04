using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantUserIsHeadAndDepartmentIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsHead",
                schema: "merchant",
                table: "MerchantUsers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_MerchantUsers_MerchantId_Role",
                schema: "merchant",
                table: "MerchantUsers",
                columns: new[] { "MerchantId", "Role" },
                unique: true,
                filter: "\"MerchantId\" IS NOT NULL AND \"IsHead\" = TRUE AND \"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantUsers_MerchantId_SingleActiveOwner",
                schema: "merchant",
                table: "MerchantUsers",
                column: "MerchantId",
                unique: true,
                filter: "\"MerchantId\" IS NOT NULL AND \"Role\" = 'Owner' AND \"Status\" = 'Active'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MerchantUsers_MerchantId_Role",
                schema: "merchant",
                table: "MerchantUsers");

            migrationBuilder.DropIndex(
                name: "IX_MerchantUsers_MerchantId_SingleActiveOwner",
                schema: "merchant",
                table: "MerchantUsers");

            migrationBuilder.DropColumn(
                name: "IsHead",
                schema: "merchant",
                table: "MerchantUsers");
        }
    }
}
