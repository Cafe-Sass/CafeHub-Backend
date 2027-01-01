using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafeHub.Infrastructure.Persistence.Tenant.Migrations
{
    /// <inheritdoc />
    public partial class AddAiInsights : Migration
    {
        private static readonly string[] StatusValidUntilColumns = ["status", "valid_until"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_insight_cards",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    card_key = table.Column<string>(type: "text", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "text", nullable: false),
                    observation = table.Column<string>(type: "text", nullable: false),
                    why_it_matters = table.Column<string>(type: "text", nullable: false),
                    suggested_action = table.Column<string>(type: "text", nullable: false),
                    evidence = table.Column<string>(type: "jsonb", nullable: false),
                    evidence_strength = table.Column<string>(type: "text", nullable: false),
                    severity = table.Column<string>(type: "text", nullable: false),
                    link_target = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    last_run_id = table.Column<string>(type: "text", nullable: false),
                    dismissed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    dismissed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_insight_cards", x => x.id);
                    table.CheckConstraint("ck_ai_insight_cards_card_key_length", "char_length(card_key) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_ai_insight_cards_evidence_strength", "evidence_strength IN ('Low', 'Medium', 'High')");
                    table.CheckConstraint("ck_ai_insight_cards_last_run_id_length", "char_length(last_run_id) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_ai_insight_cards_link_target_length", "char_length(link_target) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_ai_insight_cards_observation_length", "char_length(observation) BETWEEN 1 AND 1000");
                    table.CheckConstraint("ck_ai_insight_cards_severity", "severity IN ('Low', 'Medium', 'High', 'Critical')");
                    table.CheckConstraint("ck_ai_insight_cards_status", "status IN ('Open', 'Dismissed', 'Expired')");
                    table.CheckConstraint("ck_ai_insight_cards_suggested_action_length", "char_length(suggested_action) BETWEEN 1 AND 600");
                    table.CheckConstraint("ck_ai_insight_cards_title_length", "char_length(title) BETWEEN 1 AND 160");
                    table.CheckConstraint("ck_ai_insight_cards_why_it_matters_length", "char_length(why_it_matters) BETWEEN 1 AND 600");
                    table.ForeignKey(
                        name: "fk_ai_insight_cards_branch_id",
                        column: x => x.branch_id,
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ai_insight_cards_dismissed_by_user_id",
                        column: x => x.dismissed_by_user_id,
                        principalTable: "tenant_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ai_insight_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<string>(type: "text", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    received = table.Column<int>(type: "integer", nullable: false),
                    created = table.Column<int>(type: "integer", nullable: false),
                    updated = table.Column<int>(type: "integer", nullable: false),
                    skipped_dismissed = table.Column<int>(type: "integer", nullable: false),
                    expired = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_insight_runs", x => x.id);
                    table.CheckConstraint("ck_ai_insight_runs_created_non_negative", "created >= 0");
                    table.CheckConstraint("ck_ai_insight_runs_expired_non_negative", "expired >= 0");
                    table.CheckConstraint("ck_ai_insight_runs_received_non_negative", "received >= 0");
                    table.CheckConstraint("ck_ai_insight_runs_run_id_length", "char_length(run_id) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_ai_insight_runs_skipped_dismissed_non_negative", "skipped_dismissed >= 0");
                    table.CheckConstraint("ck_ai_insight_runs_updated_non_negative", "updated >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_ai_insight_cards_branch_id",
                table: "ai_insight_cards",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_ai_insight_cards_dismissed_by_user_id",
                table: "ai_insight_cards",
                column: "dismissed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_ai_insight_cards_status_valid_until",
                table: "ai_insight_cards",
                columns: StatusValidUntilColumns);

            migrationBuilder.CreateIndex(
                name: "uq_ai_insight_cards_card_key",
                table: "ai_insight_cards",
                column: "card_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_ai_insight_runs_run_id",
                table: "ai_insight_runs",
                column: "run_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_insight_cards");

            migrationBuilder.DropTable(
                name: "ai_insight_runs");
        }
    }
}
