using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentDemoSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: "payment_demo");

            migrationBuilder.Sql(@"
DO $$ 
DECLARE 
    tbl record;
BEGIN 
    CREATE SCHEMA IF NOT EXISTS payment_demo;

    FOR tbl IN 
        SELECT table_name 
        FROM information_schema.tables 
        WHERE table_schema = 'payment' AND table_type = 'BASE TABLE'
    LOOP 
        EXECUTE format('CREATE TABLE IF NOT EXISTS payment_demo.%I (LIKE payment.%I INCLUDING ALL)', tbl.table_name, tbl.table_name);
    END LOOP; 
END $$;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP SCHEMA IF EXISTS payment_demo CASCADE;");
        }
    }
}
