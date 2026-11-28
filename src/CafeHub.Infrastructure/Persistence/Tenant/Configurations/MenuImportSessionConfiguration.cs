using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Tenant.Configurations
{
    public sealed class MenuImportSessionConfiguration : IEntityTypeConfiguration<MenuImportSession>
    {
        public void Configure(EntityTypeBuilder<MenuImportSession> builder)
        {
            builder.ToTable("menu_import_sessions", table =>
            {
                table.HasCheckConstraint("ck_menu_import_sessions_media_key_length", "char_length(media_key) BETWEEN 1 AND 512");
                table.HasCheckConstraint("ck_menu_import_sessions_status", "status IN ('Uploaded', 'Extracted', 'Applied', 'Discarded', 'Failed')");
                table.HasCheckConstraint("ck_menu_import_sessions_failure_code_length", "failure_code IS NULL OR char_length(failure_code) BETWEEN 1 AND 128");
                table.HasCheckConstraint("ck_menu_import_sessions_category_count", "created_category_count >= 0");
                table.HasCheckConstraint("ck_menu_import_sessions_product_count", "created_product_count >= 0");
            });

            builder.HasKey(session => session.Id).HasName("pk_menu_import_sessions");
            builder.Property(session => session.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(session => session.MediaKey).HasColumnName("media_key").HasColumnType("text").IsRequired();
            builder.Property(session => session.Status).HasColumnName("status").HasColumnType("text").HasConversion<string>();
            builder.Property(session => session.FailureCode).HasColumnName("failure_code").HasColumnType("text");
            builder.Property(session => session.CreatedBy).HasColumnName("created_by").HasColumnType("uuid");
            builder.Property(session => session.AppliedBy).HasColumnName("applied_by").HasColumnType("uuid");
            builder.Property(session => session.AppliedAt).HasColumnName("applied_at").HasColumnType("timestamptz");
            builder.Property(session => session.CreatedCategoryCount).HasColumnName("created_category_count").HasColumnType("integer");
            builder.Property(session => session.CreatedProductCount).HasColumnName("created_product_count").HasColumnType("integer");
            builder.Property(session => session.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
            builder.Property(session => session.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");

            builder.HasIndex(session => session.CreatedBy).HasDatabaseName("ix_menu_import_sessions_created_by");
            builder.HasIndex(session => session.AppliedBy).HasDatabaseName("ix_menu_import_sessions_applied_by");
            builder.HasIndex(session => new { session.Status, session.CreatedAt })
                .HasDatabaseName("ix_menu_import_sessions_status_created_at");

            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(session => session.CreatedBy)
                .HasConstraintName("fk_menu_import_sessions_created_by")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(session => session.AppliedBy)
                .HasConstraintName("fk_menu_import_sessions_applied_by")
                .OnDelete(DeleteBehavior.Restrict);

            builder.Property<uint>("xmin").IsRowVersion();
        }
    }
}
