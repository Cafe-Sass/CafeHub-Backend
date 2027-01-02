using System.Reflection;
using CafeHub.Infrastructure.Persistence.Tenant.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace CafeHub.UnitTests.Media
{
    public sealed class AddMediaUploadsMigrationTests
    {
        [Fact]
        public void Up_CreatesMediaUploadsTableWithChecksAndIndexes()
        {
            var operations = Operations("Up");

            var table = Assert.Single(operations.OfType<CreateTableOperation>());
            Assert.Equal("media_uploads", table.Name);
            Assert.Contains(table.Columns, column => column.Name == "id" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "temporary_media_key" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "final_media_key" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "purpose" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "content_type" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "max_bytes" && column.ColumnType == "bigint");
            Assert.Contains(table.Columns, column => column.Name == "status" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "created_by_user_id" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "created_at" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "expires_at" && !column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "confirmed_at" && column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "confirmed_size_bytes" && column.IsNullable);
            Assert.Contains(table.Columns, column => column.Name == "confirmed_sha256" && column.IsNullable);
            Assert.Contains(table.CheckConstraints, check => check.Name == "ck_media_uploads_status");
            Assert.Contains(table.CheckConstraints, check => check.Name == "ck_media_uploads_distinct_keys");
            Assert.Contains(table.CheckConstraints, check => check.Name == "ck_media_uploads_confirmation_fields");
            Assert.Contains(table.ForeignKeys, key => key.Name == "fk_media_uploads_created_by_user_id");

            var indexes = operations.OfType<CreateIndexOperation>().ToArray();
            Assert.Contains(indexes, index => index.Name == "uq_media_uploads_temporary_media_key" && index.IsUnique);
            Assert.Contains(indexes, index => index.Name == "uq_media_uploads_final_media_key" && index.IsUnique);
            Assert.Contains(indexes, index => index.Name == "ix_media_uploads_status_expires_at");
            Assert.Contains(indexes, index => index.Name == "ix_media_uploads_created_by_user_id");
        }

        [Fact]
        public void Down_DropsMediaUploads()
        {
            var dropped = Operations("Down").OfType<DropTableOperation>().ToArray();

            Assert.Equal("media_uploads", Assert.Single(dropped).Name);
        }

        private static List<MigrationOperation> Operations(string methodName)
        {
            var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            var method = typeof(Migration).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
            method.Invoke(new AddMediaUploads(), [builder]);
            return builder.Operations;
        }
    }
}
