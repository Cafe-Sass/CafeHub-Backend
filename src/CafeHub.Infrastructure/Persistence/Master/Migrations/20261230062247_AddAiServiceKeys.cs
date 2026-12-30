using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafeHub.Infrastructure.Persistence.Master.Migrations
{
    /// <inheritdoc />
    public partial class AddAiServiceKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_service_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    key_hash = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_service_keys", x => x.id);
                    table.CheckConstraint("ck_ai_service_keys_key_hash", "char_length(key_hash) = 64 AND key_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_ai_service_keys_name", "char_length(name) BETWEEN 1 AND 64 AND name !~ '[[:cntrl:]]'");
                    table.CheckConstraint("ck_ai_service_keys_status", "status IN ('Active', 'Revoked')");
                    table.ForeignKey(
                        name: "fk_ai_service_keys_created_by",
                        column: x => x.created_by,
                        principalTable: "platform_admins",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ai_service_keys_revoked_by",
                        column: x => x.revoked_by,
                        principalTable: "platform_admins",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ai_service_keys_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ai_service_keys_updated_by",
                        column: x => x.updated_by,
                        principalTable: "platform_admins",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ai_service_keys_created_by",
                table: "ai_service_keys",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_ai_service_keys_revoked_by",
                table: "ai_service_keys",
                column: "revoked_by");

            migrationBuilder.CreateIndex(
                name: "ix_ai_service_keys_tenant_id",
                table: "ai_service_keys",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_ai_service_keys_updated_by",
                table: "ai_service_keys",
                column: "updated_by");

            migrationBuilder.CreateIndex(
                name: "uq_ai_service_keys_key_hash",
                table: "ai_service_keys",
                column: "key_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_service_keys");
        }
    }
}
