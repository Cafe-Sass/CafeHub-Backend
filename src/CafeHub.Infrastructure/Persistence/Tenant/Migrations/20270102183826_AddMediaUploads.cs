using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafeHub.Infrastructure.Persistence.Tenant.Migrations
{
    /// <inheritdoc />
    public partial class AddMediaUploads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "media_uploads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    temporary_media_key = table.Column<string>(type: "text", nullable: false),
                    final_media_key = table.Column<string>(type: "text", nullable: false),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    max_bytes = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    confirmed_size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    confirmed_sha256 = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_media_uploads", x => x.id);
                    table.CheckConstraint("ck_media_uploads_confirmation_fields", "(status = 'Confirmed' AND confirmed_at IS NOT NULL AND confirmed_size_bytes IS NOT NULL AND confirmed_size_bytes > 0 AND confirmed_sha256 ~ '^[0-9a-f]{64}$') OR (status <> 'Confirmed' AND confirmed_at IS NULL AND confirmed_size_bytes IS NULL AND confirmed_sha256 IS NULL)");
                    table.CheckConstraint("ck_media_uploads_content_type_length", "char_length(content_type) BETWEEN 1 AND 128");
                    table.CheckConstraint("ck_media_uploads_distinct_keys", "temporary_media_key <> final_media_key");
                    table.CheckConstraint("ck_media_uploads_expiry_after_creation", "expires_at > created_at");
                    table.CheckConstraint("ck_media_uploads_final_media_key_length", "char_length(final_media_key) BETWEEN 1 AND 512");
                    table.CheckConstraint("ck_media_uploads_max_bytes_positive", "max_bytes > 0");
                    table.CheckConstraint("ck_media_uploads_purpose_length", "char_length(purpose) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_media_uploads_status", "status IN ('Pending', 'Confirmed', 'Rejected')");
                    table.CheckConstraint("ck_media_uploads_temporary_media_key_length", "char_length(temporary_media_key) BETWEEN 1 AND 512");
                    table.ForeignKey(
                        name: "fk_media_uploads_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "tenant_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_media_uploads_created_by_user_id",
                table: "media_uploads",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_media_uploads_status_expires_at",
                table: "media_uploads",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "uq_media_uploads_final_media_key",
                table: "media_uploads",
                column: "final_media_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_media_uploads_temporary_media_key",
                table: "media_uploads",
                column: "temporary_media_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "media_uploads");
        }
    }
}
