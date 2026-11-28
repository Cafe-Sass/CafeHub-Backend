using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafeHub.Infrastructure.Persistence.Tenant.Migrations
{
    /// <inheritdoc />
    public partial class AddMenuImportDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "menu_import_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    media_key = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    failure_code = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    applied_by = table.Column<Guid>(type: "uuid", nullable: true),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    created_category_count = table.Column<int>(type: "integer", nullable: false),
                    created_product_count = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_menu_import_sessions", x => x.id);
                    table.CheckConstraint("ck_menu_import_sessions_category_count", "created_category_count >= 0");
                    table.CheckConstraint("ck_menu_import_sessions_failure_code_length", "failure_code IS NULL OR char_length(failure_code) BETWEEN 1 AND 128");
                    table.CheckConstraint("ck_menu_import_sessions_media_key_length", "char_length(media_key) BETWEEN 1 AND 512");
                    table.CheckConstraint("ck_menu_import_sessions_product_count", "created_product_count >= 0");
                    table.CheckConstraint("ck_menu_import_sessions_status", "status IN ('Uploaded', 'Extracted', 'Applied', 'Discarded', 'Failed')");
                    table.ForeignKey(
                        name: "fk_menu_import_sessions_applied_by",
                        column: x => x.applied_by,
                        principalTable: "tenant_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_menu_import_sessions_created_by",
                        column: x => x.created_by,
                        principalTable: "tenant_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "menu_import_draft_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_name = table.Column<string>(type: "text", nullable: true),
                    parent_category_name = table.Column<string>(type: "text", nullable: true),
                    product_name = table.Column<string>(type: "text", nullable: true),
                    size_name = table.Column<string>(type: "text", nullable: true),
                    price = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    validation_errors = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_menu_import_draft_items", x => x.id);
                    table.CheckConstraint("ck_menu_import_draft_items_category_name_length", "category_name IS NULL OR char_length(category_name) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_menu_import_draft_items_parent_category_name_length", "parent_category_name IS NULL OR char_length(parent_category_name) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_menu_import_draft_items_price_range", "price IS NULL OR (price >= 0 AND price <= 99999999.99)");
                    table.CheckConstraint("ck_menu_import_draft_items_product_name_length", "product_name IS NULL OR char_length(product_name) BETWEEN 1 AND 96");
                    table.CheckConstraint("ck_menu_import_draft_items_size_name_length", "size_name IS NULL OR char_length(size_name) BETWEEN 1 AND 32");
                    table.CheckConstraint("ck_menu_import_draft_items_status", "status IN ('Active', 'Removed', 'Applied')");
                    table.CheckConstraint("ck_menu_import_draft_items_validation_errors_length", "validation_errors IS NULL OR char_length(validation_errors) BETWEEN 1 AND 2000");
                    table.ForeignKey(
                        name: "fk_menu_import_draft_items_session_id",
                        column: x => x.session_id,
                        principalTable: "menu_import_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_menu_import_draft_items_session_id",
                table: "menu_import_draft_items",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_menu_import_sessions_applied_by",
                table: "menu_import_sessions",
                column: "applied_by");

            migrationBuilder.CreateIndex(
                name: "ix_menu_import_sessions_created_by",
                table: "menu_import_sessions",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_menu_import_sessions_status_created_at",
                table: "menu_import_sessions",
                columns: new[] { "status", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "menu_import_draft_items");

            migrationBuilder.DropTable(
                name: "menu_import_sessions");
        }
    }
}
