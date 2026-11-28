using System.Reflection;
using CafeHub.Infrastructure.Persistence.Tenant.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace CafeHub.UnitTests.Menu
{
    public sealed class AddMenuImportDraftsMigrationTests
    {
        [Fact]
        public void Up_CreatesOnlyTheTwoImportTablesAndTheirIndexes()
        {
            var operations = Operations("Up");

            var tables = operations.OfType<CreateTableOperation>().Select(table => table.Name).ToArray();
            Assert.Equal(["menu_import_sessions", "menu_import_draft_items"], tables);
            Assert.All(operations, operation =>
                Assert.True(operation is CreateTableOperation or CreateIndexOperation, operation.GetType().Name));
        }

        [Fact]
        public void Up_AddsTheSessionColumnsForeignKeysAndIndexes()
        {
            var operations = Operations("Up");
            var session = Assert.Single(operations.OfType<CreateTableOperation>(), table => table.Name == "menu_import_sessions");

            Assert.Contains(session.Columns, column => column.Name == "media_key" && !column.IsNullable);
            Assert.Contains(session.Columns, column => column.Name == "status" && !column.IsNullable);
            Assert.Contains(session.Columns, column => column.Name == "failure_code" && column.IsNullable);
            Assert.Contains(session.Columns, column => column.Name == "created_by" && !column.IsNullable);
            Assert.Contains(session.Columns, column => column.Name == "applied_by" && column.IsNullable);
            Assert.Contains(session.Columns, column => column.Name == "applied_at" && column.IsNullable);
            Assert.Contains(session.Columns, column => column.Name == "created_category_count");
            Assert.Contains(session.Columns, column => column.Name == "created_product_count");
            Assert.Contains(session.ForeignKeys, key => key.Name == "fk_menu_import_sessions_created_by");
            Assert.Contains(session.ForeignKeys, key => key.Name == "fk_menu_import_sessions_applied_by");

            var indexes = operations.OfType<CreateIndexOperation>().Select(index => index.Name).ToArray();
            Assert.Contains("ix_menu_import_sessions_created_by", indexes);
            Assert.Contains("ix_menu_import_sessions_applied_by", indexes);
            Assert.Contains("ix_menu_import_sessions_status_created_at", indexes);
            Assert.Contains("ix_menu_import_draft_items_session_id", indexes);
        }

        [Fact]
        public void Up_DraftItemsHoldTheReviewedTextAndTheSessionReference()
        {
            var operations = Operations("Up");
            var draft = Assert.Single(operations.OfType<CreateTableOperation>(), table => table.Name == "menu_import_draft_items");

            Assert.Contains(draft.Columns, column => column.Name == "session_id" && !column.IsNullable);
            Assert.Contains(draft.Columns, column => column.Name == "category_name" && column.IsNullable);
            Assert.Contains(draft.Columns, column => column.Name == "parent_category_name" && column.IsNullable);
            Assert.Contains(draft.Columns, column => column.Name == "product_name" && column.IsNullable);
            Assert.Contains(draft.Columns, column => column.Name == "size_name" && column.IsNullable);
            Assert.Contains(draft.Columns, column => column.Name == "price" && column.IsNullable);
            Assert.Contains(draft.Columns, column => column.Name == "validation_errors" && column.IsNullable);
            Assert.Contains(draft.ForeignKeys, key => key.Name == "fk_menu_import_draft_items_session_id");
        }

        [Fact]
        public void Down_DropsOnlyTheTwoImportTables()
        {
            var operations = Operations("Down");

            var dropped = operations.OfType<DropTableOperation>().Select(table => table.Name).ToArray();
            Assert.Equal(["menu_import_draft_items", "menu_import_sessions"], dropped);
        }

        private static IReadOnlyList<MigrationOperation> Operations(string methodName)
        {
            var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            var method = typeof(Migration).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
            method.Invoke(new AddMenuImportDrafts(), [builder]);
            return builder.Operations;
        }
    }
}
