using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Tenant.Configurations
{
    public sealed class PromoBannerConfiguration : IEntityTypeConfiguration<PromoBanner>
    {
        public void Configure(EntityTypeBuilder<PromoBanner> builder)
        {
            builder.ToTable("promo_banners", table =>
            {
                table.HasCheckConstraint("ck_promo_banners_title_length", "char_length(title) BETWEEN 1 AND 64");
                table.HasCheckConstraint("ck_promo_banners_text_length", "char_length(text) BETWEEN 1 AND 140");
                table.HasCheckConstraint("ck_promo_banners_image_media_key_length", "char_length(image_media_key) BETWEEN 1 AND 512");
                table.HasCheckConstraint("ck_promo_banners_window", "starts_at IS NULL OR ends_at IS NULL OR ends_at > starts_at");
                table.HasCheckConstraint("ck_promo_banners_sort_order", "sort_order >= 0");
                table.HasCheckConstraint("ck_promo_banners_status", "status IN ('Active', 'Inactive')");
            });

            builder.HasKey(banner => banner.Id).HasName("pk_promo_banners");
            builder.Property(banner => banner.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(banner => banner.Title).HasColumnName("title").HasColumnType("text");
            builder.Property(banner => banner.Text).HasColumnName("text").HasColumnType("text");
            builder.Property(banner => banner.ImageMediaKey).HasColumnName("image_media_key").HasColumnType("text");
            builder.Property(banner => banner.StartsAt).HasColumnName("starts_at").HasColumnType("timestamptz");
            builder.Property(banner => banner.EndsAt).HasColumnName("ends_at").HasColumnType("timestamptz");
            builder.Property(banner => banner.SortOrder).HasColumnName("sort_order").HasColumnType("integer");
            builder.Property(banner => banner.Status).HasColumnName("status").HasColumnType("text").HasConversion<string>();
            builder.Property(banner => banner.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
            builder.Property(banner => banner.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
            builder.Property(banner => banner.CreatedBy).HasColumnName("created_by").HasColumnType("uuid");
            builder.Property(banner => banner.UpdatedBy).HasColumnName("updated_by").HasColumnType("uuid");

            builder.HasIndex(banner => banner.CreatedBy).HasDatabaseName("ix_promo_banners_created_by");
            builder.HasIndex(banner => banner.UpdatedBy).HasDatabaseName("ix_promo_banners_updated_by");
            builder.HasIndex(banner => new { banner.Status, banner.SortOrder, banner.Id })
                .HasDatabaseName("ix_promo_banners_status_sort_order_id");

            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(banner => banner.CreatedBy)
                .HasConstraintName("fk_promo_banners_created_by")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(banner => banner.UpdatedBy)
                .HasConstraintName("fk_promo_banners_updated_by")
                .OnDelete(DeleteBehavior.Restrict);

            builder.Property<uint>("xmin").IsRowVersion();
        }
    }
}
