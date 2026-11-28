using System.Reflection;
using CafeHub.Infrastructure.Persistence.Tenant.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace CafeHub.UnitTests.Promotions.Persistence
{
    public sealed class AddPromoBannersMigrationTests
    {
        [Fact]
        public void Up_CreatesOnlyTheBannerTableAndItsIndexes()
        {
            var operations = Operations("Up");

            var table = Assert.Single(operations.OfType<CreateTableOperation>());
            Assert.Equal("promo_banners", table.Name);
            Assert.All(operations, operation =>
                Assert.True(operation is CreateTableOperation or CreateIndexOperation, operation.GetType().Name));
            Assert.Equal(3, operations.OfType<CreateIndexOperation>().Count());
        }

        [Fact]
        public void Up_AddsTheWindowStatusAndConcurrencyColumns()
        {
            var table = Assert.Single(Operations("Up").OfType<CreateTableOperation>());

            Assert.Contains(table.Columns, column => column.Name == "title" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "text" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "image_media_key" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "starts_at" && column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "ends_at" && column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "sort_order");
            Assert.Contains(table.Columns, column => column.Name == "status");
            Assert.Contains(table.Columns, column => column.Name == "xmin");
            Assert.Contains(table.ForeignKeys, key => key.Name == "fk_promo_banners_created_by");
            Assert.Contains(table.ForeignKeys, key => key.Name == "fk_promo_banners_updated_by");
        }

        [Fact]
        public void Up_AddsTheExpectedIndexes()
        {
            var names = Operations("Up").OfType<CreateIndexOperation>().Select(index => index.Name).ToArray();

            Assert.Contains("ix_promo_banners_created_by", names);
            Assert.Contains("ix_promo_banners_updated_by", names);
            Assert.Contains("ix_promo_banners_status_sort_order_id", names);
        }

        [Fact]
        public void Down_DropsOnlyTheBannerTable()
        {
            var dropped = Assert.Single(Operations("Down").OfType<DropTableOperation>());

            Assert.Equal("promo_banners", dropped.Name);
        }

        private static IReadOnlyList<MigrationOperation> Operations(string methodName)
        {
            var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            var method = typeof(Migration).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
            method.Invoke(new AddPromoBanners(), [builder]);
            return builder.Operations;
        }
    }
}
