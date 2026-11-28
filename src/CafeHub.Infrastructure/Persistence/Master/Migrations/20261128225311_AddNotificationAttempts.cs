using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafeHub.Infrastructure.Persistence.Master.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notification_attempts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dedupe_key = table.Column<string>(type: "text", nullable: false),
                    template_key = table.Column<string>(type: "text", nullable: false),
                    recipient_email = table.Column<string>(type: "text", nullable: false),
                    values = table.Column<string>(type: "jsonb", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error_code = table.Column<string>(type: "text", nullable: true),
                    next_retry_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    lease_expires_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    leased_by = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_attempts", x => x.id);
                    table.CheckConstraint("ck_notification_attempts_attempts", "attempts >= 0");
                    table.CheckConstraint("ck_notification_attempts_dedupe_key", "char_length(dedupe_key) BETWEEN 1 AND 200 AND dedupe_key !~ '[[:cntrl:]]'");
                    table.CheckConstraint("ck_notification_attempts_error_code", "last_error_code IS NULL OR (char_length(last_error_code) BETWEEN 1 AND 128 AND last_error_code !~ '[[:cntrl:]]')");
                    table.CheckConstraint("ck_notification_attempts_kind", "kind IN ('TenantReady', 'InventoryAlert', 'RenewalRequested')");
                    table.CheckConstraint("ck_notification_attempts_next_retry", "(state = 'Failed' AND next_retry_at IS NOT NULL) OR (state <> 'Failed' AND next_retry_at IS NULL)");
                    table.CheckConstraint("ck_notification_attempts_recipient", "char_length(recipient_email) BETWEEN 3 AND 320 AND recipient_email !~ '[[:cntrl:]]'");
                    table.CheckConstraint("ck_notification_attempts_sent", "sent_at IS NULL OR state = 'Sent'");
                    table.CheckConstraint("ck_notification_attempts_state", "state IN ('Pending', 'Sent', 'Failed', 'Abandoned')");
                    table.CheckConstraint("ck_notification_attempts_template_key", "char_length(template_key) BETWEEN 1 AND 128 AND template_key !~ '[[:cntrl:]]'");
                    table.ForeignKey(
                        name: "fk_notification_attempts_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notification_attempts_due",
                table: "notification_attempts",
                columns: new[] { "state", "next_retry_at" });

            migrationBuilder.CreateIndex(
                name: "ix_notification_attempts_state_created_at",
                table: "notification_attempts",
                columns: new[] { "state", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_notification_attempts_tenant_id",
                table: "notification_attempts",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_notification_attempts_dedupe_key",
                table: "notification_attempts",
                column: "dedupe_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notification_attempts");
        }
    }
}
