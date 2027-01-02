using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Tenant.Configurations
{
    public sealed class MediaUploadConfiguration : IEntityTypeConfiguration<MediaUpload>
    {
        public void Configure(EntityTypeBuilder<MediaUpload> builder)
        {
            builder.ToTable("media_uploads", table =>
            {
                table.HasCheckConstraint("ck_media_uploads_temporary_media_key_length", "char_length(temporary_media_key) BETWEEN 1 AND 512");
                table.HasCheckConstraint("ck_media_uploads_final_media_key_length", "char_length(final_media_key) BETWEEN 1 AND 512");
                table.HasCheckConstraint("ck_media_uploads_distinct_keys", "temporary_media_key <> final_media_key");
                table.HasCheckConstraint("ck_media_uploads_purpose_length", "char_length(purpose) BETWEEN 1 AND 64");
                table.HasCheckConstraint("ck_media_uploads_content_type_length", "char_length(content_type) BETWEEN 1 AND 128");
                table.HasCheckConstraint("ck_media_uploads_max_bytes_positive", "max_bytes > 0");
                table.HasCheckConstraint("ck_media_uploads_status", "status IN ('Pending', 'Confirmed', 'Rejected')");
                table.HasCheckConstraint("ck_media_uploads_expiry_after_creation", "expires_at > created_at");
                table.HasCheckConstraint(
                    "ck_media_uploads_confirmation_fields",
                    "(status = 'Confirmed' AND confirmed_at IS NOT NULL AND confirmed_size_bytes IS NOT NULL AND confirmed_size_bytes > 0 AND confirmed_sha256 ~ '^[0-9a-f]{64}$') OR (status <> 'Confirmed' AND confirmed_at IS NULL AND confirmed_size_bytes IS NULL AND confirmed_sha256 IS NULL)");
            });

            builder.HasKey(upload => upload.Id).HasName("pk_media_uploads");
            builder.Property(upload => upload.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(upload => upload.TemporaryMediaKey).HasColumnName("temporary_media_key").HasColumnType("text").IsRequired();
            builder.Property(upload => upload.FinalMediaKey).HasColumnName("final_media_key").HasColumnType("text").IsRequired();
            builder.Property(upload => upload.Purpose).HasColumnName("purpose").HasColumnType("text").IsRequired();
            builder.Property(upload => upload.ContentType).HasColumnName("content_type").HasColumnType("text").IsRequired();
            builder.Property(upload => upload.MaxBytes).HasColumnName("max_bytes").HasColumnType("bigint").IsRequired();
            builder.Property(upload => upload.Status).HasColumnName("status").HasColumnType("text").HasConversion<string>().IsRequired();
            builder.Property(upload => upload.CreatedBy).HasColumnName("created_by_user_id").HasColumnType("uuid").IsRequired();
            builder.Property(upload => upload.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
            builder.Property(upload => upload.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamptz").IsRequired();
            builder.Property(upload => upload.ConfirmedAt).HasColumnName("confirmed_at").HasColumnType("timestamptz");
            builder.Property(upload => upload.ConfirmedSizeBytes).HasColumnName("confirmed_size_bytes").HasColumnType("bigint");
            builder.Property(upload => upload.ConfirmedSha256).HasColumnName("confirmed_sha256").HasColumnType("text");

            builder.HasIndex(upload => upload.TemporaryMediaKey)
                .IsUnique()
                .HasDatabaseName("uq_media_uploads_temporary_media_key");
            builder.HasIndex(upload => upload.FinalMediaKey)
                .IsUnique()
                .HasDatabaseName("uq_media_uploads_final_media_key");
            builder.HasIndex(upload => upload.CreatedBy)
                .HasDatabaseName("ix_media_uploads_created_by_user_id");
            builder.HasIndex(upload => new { upload.Status, upload.ExpiresAt })
                .HasDatabaseName("ix_media_uploads_status_expires_at");

            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(upload => upload.CreatedBy)
                .HasConstraintName("fk_media_uploads_created_by_user_id")
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
