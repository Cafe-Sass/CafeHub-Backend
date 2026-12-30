using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Tenant.Configurations
{
    public sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
    {
        public void Configure(EntityTypeBuilder<PushSubscription> builder)
        {
            builder.ToTable("push_subscriptions", table =>
            {
                table.HasCheckConstraint(
                    "ck_push_subscriptions_endpoint_length",
                    $"char_length(endpoint) BETWEEN 1 AND {PushSubscription.MaximumEndpointLength}");
                table.HasCheckConstraint(
                    "ck_push_subscriptions_p256dh_length",
                    $"char_length(p256dh) BETWEEN 1 AND {PushSubscription.MaximumKeyLength}");
                table.HasCheckConstraint(
                    "ck_push_subscriptions_auth_length",
                    $"char_length(auth) BETWEEN 1 AND {PushSubscription.MaximumKeyLength}");
            });

            builder.HasKey(subscription => subscription.Id).HasName("pk_push_subscriptions");
            builder.Property(subscription => subscription.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(subscription => subscription.UserId).HasColumnName("user_id").HasColumnType("uuid");
            builder.Property(subscription => subscription.Endpoint).HasColumnName("endpoint").HasColumnType("text");
            builder.Property(subscription => subscription.P256dh).HasColumnName("p256dh").HasColumnType("text");
            builder.Property(subscription => subscription.Auth).HasColumnName("auth").HasColumnType("text");
            builder.Property(subscription => subscription.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamptz");
            builder.Property(subscription => subscription.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
            builder.Property(subscription => subscription.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
            builder.Property(subscription => subscription.CreatedBy).HasColumnName("created_by").HasColumnType("uuid");
            builder.Property(subscription => subscription.UpdatedBy).HasColumnName("updated_by").HasColumnType("uuid");

            builder.HasIndex(subscription => subscription.Endpoint)
                .HasDatabaseName("uq_push_subscriptions_endpoint")
                .IsUnique();
            builder.HasIndex(subscription => subscription.UserId)
                .HasDatabaseName("ix_push_subscriptions_user_id");
            builder.HasIndex(subscription => subscription.CreatedBy)
                .HasDatabaseName("ix_push_subscriptions_created_by");
            builder.HasIndex(subscription => subscription.UpdatedBy)
                .HasDatabaseName("ix_push_subscriptions_updated_by");

            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(subscription => subscription.UserId)
                .HasConstraintName("fk_push_subscriptions_user_id")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(subscription => subscription.CreatedBy)
                .HasConstraintName("fk_push_subscriptions_created_by")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(subscription => subscription.UpdatedBy)
                .HasConstraintName("fk_push_subscriptions_updated_by")
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
