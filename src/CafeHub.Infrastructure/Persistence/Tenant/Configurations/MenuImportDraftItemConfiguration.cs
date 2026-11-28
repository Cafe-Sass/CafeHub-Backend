using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Tenant.Configurations
{
    public sealed class MenuImportDraftItemConfiguration : IEntityTypeConfiguration<MenuImportDraftItem>
    {
        public void Configure(EntityTypeBuilder<MenuImportDraftItem> builder)
        {
            builder.ToTable("menu_import_draft_items", table =>
            {
                table.HasCheckConstraint("ck_menu_import_draft_items_category_name_length", "category_name IS NULL OR char_length(category_name) BETWEEN 1 AND 64");
                table.HasCheckConstraint("ck_menu_import_draft_items_parent_category_name_length", "parent_category_name IS NULL OR char_length(parent_category_name) BETWEEN 1 AND 64");
                table.HasCheckConstraint("ck_menu_import_draft_items_product_name_length", "product_name IS NULL OR char_length(product_name) BETWEEN 1 AND 96");
                table.HasCheckConstraint("ck_menu_import_draft_items_size_name_length", "size_name IS NULL OR char_length(size_name) BETWEEN 1 AND 32");
                table.HasCheckConstraint("ck_menu_import_draft_items_price_range", "price IS NULL OR (price >= 0 AND price <= 99999999.99)");
                table.HasCheckConstraint("ck_menu_import_draft_items_status", "status IN ('Active', 'Removed', 'Applied')");
                table.HasCheckConstraint("ck_menu_import_draft_items_validation_errors_length", "validation_errors IS NULL OR char_length(validation_errors) BETWEEN 1 AND 2000");
            });

            builder.HasKey(item => item.Id).HasName("pk_menu_import_draft_items");
            builder.Property(item => item.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(item => item.SessionId).HasColumnName("session_id").HasColumnType("uuid");
            builder.Property(item => item.CategoryName).HasColumnName("category_name").HasColumnType("text");
            builder.Property(item => item.ParentCategoryName).HasColumnName("parent_category_name").HasColumnType("text");
            builder.Property(item => item.ProductName).HasColumnName("product_name").HasColumnType("text");
            builder.Property(item => item.SizeName).HasColumnName("size_name").HasColumnType("text");
            builder.Property(item => item.Price).HasColumnName("price").HasColumnType("numeric(12,2)");
            builder.Property(item => item.Status).HasColumnName("status").HasColumnType("text").HasConversion<string>();
            builder.Property(item => item.ValidationErrors).HasColumnName("validation_errors").HasColumnType("text");
            builder.Property(item => item.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
            builder.Property(item => item.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");

            builder.HasIndex(item => item.SessionId).HasDatabaseName("ix_menu_import_draft_items_session_id");

            builder.HasOne<MenuImportSession>()
                .WithMany()
                .HasForeignKey(item => item.SessionId)
                .HasConstraintName("fk_menu_import_draft_items_session_id")
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
