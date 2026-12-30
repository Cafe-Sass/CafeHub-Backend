using System.Reflection;
using CafeHub.Infrastructure.Persistence.Tenant.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class AddPushSubscriptionsMigrationTests
    {
        [Fact]
        public void Up_CreatesOnlyThePushSubscriptionsTableAndItsIndexes()
        {
            var operations = Operations("Up");

            var table = Assert.Single(operations.OfType<CreateTableOperation>());
            Assert.Equal("push_subscriptions", table.Name);
            Assert.All(operations, operation =>
                Assert.True(operation is CreateTableOperation or CreateIndexOperation, operation.GetType().Name));
            Assert.Equal(4, operations.OfType<CreateIndexOperation>().Count());
        }

        [Fact]
        public void Up_AddsTheExpectedColumnsAndForeignKeyConstraints()
        {
            var table = Assert.Single(Operations("Up").OfType<CreateTableOperation>());

            Assert.Contains(table.Columns, column => column.Name == "id" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "user_id" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "endpoint" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "p256dh" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "auth" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "expires_at" && column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "created_at" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "updated_at" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "created_by" && column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "updated_by" && column.IsNullable);
            Assert.Contains(table.ForeignKeys, key => key.Name == "fk_push_subscriptions_user_id");
            Assert.Contains(table.ForeignKeys, key => key.Name == "fk_push_subscriptions_created_by");
            Assert.Contains(table.ForeignKeys, key => key.Name == "fk_push_subscriptions_updated_by");
        }

        [Fact]
        public void Up_AddsTheUniqueEndpointIndexAndExpectedIndexes()
        {
            var indexes = Operations("Up").OfType<CreateIndexOperation>().ToArray();

            Assert.Contains(indexes, index => index.Name == "uq_push_subscriptions_endpoint" && index.IsUnique);
            Assert.Contains(indexes, index => index.Name == "ix_push_subscriptions_user_id");
            Assert.Contains(indexes, index => index.Name == "ix_push_subscriptions_created_by");
            Assert.Contains(indexes, index => index.Name == "ix_push_subscriptions_updated_by");
        }

        [Fact]
        public void Down_DropsOnlyThePushSubscriptionsTable()
        {
            var dropped = Assert.Single(Operations("Down").OfType<DropTableOperation>());

            Assert.Equal("push_subscriptions", dropped.Name);
        }

        private static IReadOnlyList<MigrationOperation> Operations(string methodName)
        {
            var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            var method = typeof(Migration).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
            method.Invoke(new AddPushSubscriptions(), [builder]);
            return builder.Operations;
        }
    }
}
