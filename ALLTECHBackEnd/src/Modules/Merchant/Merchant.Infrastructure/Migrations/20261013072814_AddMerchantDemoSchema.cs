using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AllTech.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantDemoSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: "merchant_demo");

            migrationBuilder.Sql(@"
DO $$ 
DECLARE 
    tbl record;
BEGIN 
    CREATE SCHEMA IF NOT EXISTS merchant_demo;

    FOR tbl IN 
        SELECT table_name 
        FROM information_schema.tables 
        WHERE table_schema = 'merchant' AND table_type = 'BASE TABLE'
    LOOP 
        EXECUTE format('CREATE TABLE IF NOT EXISTS merchant_demo.%I (LIKE merchant.%I INCLUDING ALL)', tbl.table_name, tbl.table_name);
    END LOOP; 
END $$;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP SCHEMA IF EXISTS merchant_demo CASCADE;");
        }
    }
}
