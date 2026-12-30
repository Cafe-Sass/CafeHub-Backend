using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Master.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Master.Configurations
{
    public sealed class AiServiceKeyConfiguration : IEntityTypeConfiguration<AiServiceKey>
    {
        public void Configure(EntityTypeBuilder<AiServiceKey> builder)
        {
            builder.ToTable("ai_service_keys", table =>
            {
                table.HasCheckConstraint(
                    "ck_ai_service_keys_name",
                    "char_length(name) BETWEEN 1 AND 64 AND name !~ '[[:cntrl:]]'");
                table.HasCheckConstraint(
                    "ck_ai_service_keys_key_hash",
                    "char_length(key_hash) = 64 AND key_hash ~ '^[0-9a-f]{64}$'");
                table.HasCheckConstraint(
                    "ck_ai_service_keys_status",
                    "status IN ('Active', 'Revoked')");
            });

            builder.HasKey(key => key.Id).HasName("pk_ai_service_keys");
            builder.Property(key => key.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(key => key.TenantId).HasColumnName("tenant_id").HasColumnType("uuid").IsRequired();
            builder.Property(key => key.Name).HasColumnName("name").HasColumnType("text").IsRequired();
            builder.Property(key => key.KeyHash).HasColumnName("key_hash").HasColumnType("text").IsRequired();
            builder.Property(key => key.Status)
                .HasColumnName("status").HasColumnType("text").HasConversion<string>().IsRequired();
            builder.Property(key => key.RevokedAt).HasColumnName("revoked_at").HasColumnType("timestamptz").IsRequired(false);
            builder.Property(key => key.RevokedBy).HasColumnName("revoked_by").HasColumnType("uuid").IsRequired(false);
            builder.Property(key => key.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
            builder.Property(key => key.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
            builder.Property(key => key.CreatedBy).HasColumnName("created_by").HasColumnType("uuid").IsRequired(false);
            builder.Property(key => key.UpdatedBy).HasColumnName("updated_by").HasColumnType("uuid").IsRequired(false);

            builder.HasIndex(key => key.TenantId).HasDatabaseName("ix_ai_service_keys_tenant_id");
            builder.HasIndex(key => key.KeyHash)
                .IsUnique()
                .HasDatabaseName("uq_ai_service_keys_key_hash");
            builder.HasIndex(key => key.CreatedBy).HasDatabaseName("ix_ai_service_keys_created_by");
            builder.HasIndex(key => key.UpdatedBy).HasDatabaseName("ix_ai_service_keys_updated_by");
            builder.HasIndex(key => key.RevokedBy).HasDatabaseName("ix_ai_service_keys_revoked_by");

            builder.HasOne<global::CafeHub.Domain.Tenants.Tenant>()
                .WithMany()
                .HasForeignKey(key => key.TenantId)
                .HasConstraintName("fk_ai_service_keys_tenant_id")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<PlatformAdminUser>()
                .WithMany()
                .HasForeignKey(key => key.CreatedBy)
                .HasConstraintName("fk_ai_service_keys_created_by")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<PlatformAdminUser>()
                .WithMany()
                .HasForeignKey(key => key.UpdatedBy)
                .HasConstraintName("fk_ai_service_keys_updated_by")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<PlatformAdminUser>()
                .WithMany()
                .HasForeignKey(key => key.RevokedBy)
                .HasConstraintName("fk_ai_service_keys_revoked_by")
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
