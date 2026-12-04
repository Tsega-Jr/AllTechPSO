using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUniquePhoneIndexToMerchantUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_MerchantUsers_Phone",
                schema: "merchant",
                table: "MerchantUsers",
                column: "Phone",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MerchantUsers_Phone",
                schema: "merchant",
                table: "MerchantUsers");
        }
    }
}
