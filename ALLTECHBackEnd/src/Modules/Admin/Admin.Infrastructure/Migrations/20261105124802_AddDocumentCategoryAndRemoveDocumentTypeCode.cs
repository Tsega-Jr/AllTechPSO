using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Admin.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentCategoryAndRemoveDocumentTypeCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing rows start as KybVerification; admins reclassify from the portal.
            migrationBuilder.AddColumn<string>(
                name: "document_category",
                schema: "admin",
                table: "document_types",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "KybVerification");

            migrationBuilder.Sql("""
                ALTER TABLE admin.document_types ALTER COLUMN document_category DROP DEFAULT;
                """);

            // Name replaces code as the unique key. Code is still available here to keep
            // duplicate names apart; the oldest row of each duplicate group keeps its name.
            migrationBuilder.Sql("""
                UPDATE admin.document_types AS d
                SET name = left(d.name, 150 - length(d.code) - 3) || ' (' || d.code || ')'
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY lower(name) ORDER BY created_at_utc, id) AS position
                    FROM admin.document_types
                ) AS ranked
                WHERE d.id = ranked.id AND ranked.position > 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_document_types_code",
                schema: "admin",
                table: "document_types");

            migrationBuilder.DropColumn(
                name: "code",
                schema: "admin",
                table: "document_types");

            migrationBuilder.CreateIndex(
                name: "IX_document_types_name",
                schema: "admin",
                table: "document_types",
                column: "name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_document_types_name",
                schema: "admin",
                table: "document_types");

            migrationBuilder.DropColumn(
                name: "document_category",
                schema: "admin",
                table: "document_types");

            migrationBuilder.AddColumn<string>(
                name: "code",
                schema: "admin",
                table: "document_types",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            // The original codes cannot be restored, so generate unique placeholders.
            migrationBuilder.Sql("""
                UPDATE admin.document_types SET code = 'doc_' || replace(id::text, '-', '');
                ALTER TABLE admin.document_types ALTER COLUMN code DROP DEFAULT;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_document_types_code",
                schema: "admin",
                table: "document_types",
                column: "code",
                unique: true);
        }
    }
}
