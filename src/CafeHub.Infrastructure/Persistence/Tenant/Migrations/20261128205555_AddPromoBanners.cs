using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafeHub.Infrastructure.Persistence.Tenant.Migrations
{
    /// <inheritdoc />
    public partial class AddPromoBanners : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "promo_banners",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    image_media_key = table.Column<string>(type: "text", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promo_banners", x => x.id);
                    table.CheckConstraint("ck_promo_banners_image_media_key_length", "char_length(image_media_key) BETWEEN 1 AND 512");
                    table.CheckConstraint("ck_promo_banners_sort_order", "sort_order >= 0");
                    table.CheckConstraint("ck_promo_banners_status", "status IN ('Active', 'Inactive')");
                    table.CheckConstraint("ck_promo_banners_text_length", "char_length(text) BETWEEN 1 AND 140");
                    table.CheckConstraint("ck_promo_banners_title_length", "char_length(title) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_promo_banners_window", "starts_at IS NULL OR ends_at IS NULL OR ends_at > starts_at");
                    table.ForeignKey(
                        name: "fk_promo_banners_created_by",
                        column: x => x.created_by,
                        principalTable: "tenant_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_promo_banners_updated_by",
                        column: x => x.updated_by,
                        principalTable: "tenant_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_promo_banners_created_by",
                table: "promo_banners",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_promo_banners_status_sort_order_id",
                table: "promo_banners",
                columns: new[] { "status", "sort_order", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_promo_banners_updated_by",
                table: "promo_banners",
                column: "updated_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "promo_banners");
        }
    }
}
