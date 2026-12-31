using System.Reflection;
using CafeHub.Infrastructure.Persistence.Tenant.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace CafeHub.UnitTests.Insights
{
    public sealed class AddAiInsightsMigrationTests
    {
        [Fact]
        public void Up_CreatesTheTwoInsightTablesAndTheirIndexes()
        {
            var operations = Operations("Up");

            var tables = operations.OfType<CreateTableOperation>().ToArray();
            Assert.Equal(2, tables.Length);
            Assert.Contains(tables, table => table.Name == "ai_insight_cards");
            Assert.Contains(tables, table => table.Name == "ai_insight_runs");
            Assert.All(operations, operation =>
                Assert.True(
                    operation is CreateTableOperation or CreateIndexOperation,
                    operation.GetType().Name));
            var indexes = operations.OfType<CreateIndexOperation>().ToArray();
            Assert.Equal(5, indexes.Length);
            Assert.Contains(indexes, index => index.Name == "uq_ai_insight_cards_card_key" && index.IsUnique);
            Assert.Contains(indexes, index => index.Name == "uq_ai_insight_runs_run_id" && index.IsUnique);
        }

        [Fact]
        public void Up_AddsExpectedColumnsChecksAndForeignKeys()
        {
            var tables = Operations("Up").OfType<CreateTableOperation>().ToDictionary(table => table.Name);
            var cards = tables["ai_insight_cards"];
            var runs = tables["ai_insight_runs"];

            Assert.Contains(cards.Columns, column => column.Name == "id" && !column.IsNullable);
            Assert.Contains(cards.Columns, column => column.Name == "card_key" && !column.IsNullable);
            Assert.Contains(cards.Columns, column => column.Name == "branch_id" && column.IsNullable);
            Assert.Contains(cards.Columns, column => column.Name == "evidence" && column.ColumnType == "jsonb");
            Assert.Contains(cards.Columns, column => column.Name == "status" && !column.IsNullable);
            Assert.Contains(cards.Columns, column => column.Name == "valid_until" && !column.IsNullable);
            Assert.Contains(cards.Columns, column => column.Name == "dismissed_at" && column.IsNullable);
            Assert.Contains(cards.Columns, column => column.Name == "dismissed_by_user_id" && column.IsNullable);
            Assert.Contains(cards.ForeignKeys, key => key.Name == "fk_ai_insight_cards_branch_id");
            Assert.Contains(cards.ForeignKeys, key => key.Name == "fk_ai_insight_cards_dismissed_by_user_id");
            Assert.Contains(cards.CheckConstraints, check => check.Name == "ck_ai_insight_cards_status");
            Assert.Contains(cards.CheckConstraints, check => check.Name == "ck_ai_insight_cards_severity");

            Assert.Contains(runs.Columns, column => column.Name == "run_id" && !column.IsNullable);
            Assert.Contains(runs.Columns, column => column.Name == "processed_at" && !column.IsNullable);
            Assert.Contains(runs.Columns, column => column.Name == "skipped_dismissed" && !column.IsNullable);
            Assert.Contains(runs.CheckConstraints, check => check.Name == "ck_ai_insight_runs_run_id_length");
        }

        [Fact]
        public void Down_DropsBothInsightTables()
        {
            var dropped = Operations("Down").OfType<DropTableOperation>().ToArray();

            Assert.Equal(2, dropped.Length);
            Assert.Contains(dropped, operation => operation.Name == "ai_insight_cards");
            Assert.Contains(dropped, operation => operation.Name == "ai_insight_runs");
        }

        private static IReadOnlyList<MigrationOperation> Operations(string methodName)
        {
            var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            var method = typeof(Migration).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
            method.Invoke(new AddAiInsights(), [builder]);
            return builder.Operations;
        }
    }
}
