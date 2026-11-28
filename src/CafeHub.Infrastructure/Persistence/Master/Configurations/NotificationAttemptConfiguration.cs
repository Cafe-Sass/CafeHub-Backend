using System.Text.Json;
using CafeHub.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CafeHub.Infrastructure.Persistence.Master.Configurations
{
    public sealed class NotificationAttemptConfiguration : IEntityTypeConfiguration<NotificationAttempt>
    {
        public void Configure(EntityTypeBuilder<NotificationAttempt> builder)
        {
            builder.ToTable("notification_attempts", table =>
            {
                table.HasCheckConstraint("ck_notification_attempts_kind", "kind IN ('TenantReady', 'InventoryAlert', 'RenewalRequested')");
                table.HasCheckConstraint("ck_notification_attempts_dedupe_key", "char_length(dedupe_key) BETWEEN 1 AND 200 AND dedupe_key !~ '[[:cntrl:]]'");
                table.HasCheckConstraint("ck_notification_attempts_template_key", "char_length(template_key) BETWEEN 1 AND 128 AND template_key !~ '[[:cntrl:]]'");
                table.HasCheckConstraint("ck_notification_attempts_recipient", "char_length(recipient_email) BETWEEN 3 AND 320 AND recipient_email !~ '[[:cntrl:]]'");
                table.HasCheckConstraint("ck_notification_attempts_state", "state IN ('Pending', 'Sent', 'Failed', 'Abandoned')");
                table.HasCheckConstraint("ck_notification_attempts_attempts", "attempts >= 0");
                table.HasCheckConstraint("ck_notification_attempts_error_code", "last_error_code IS NULL OR (char_length(last_error_code) BETWEEN 1 AND 128 AND last_error_code !~ '[[:cntrl:]]')");
                table.HasCheckConstraint("ck_notification_attempts_next_retry", "(state = 'Failed' AND next_retry_at IS NOT NULL) OR (state <> 'Failed' AND next_retry_at IS NULL)");
                table.HasCheckConstraint("ck_notification_attempts_sent", "sent_at IS NULL OR state = 'Sent'");
            });

            builder.HasKey(attempt => attempt.Id).HasName("pk_notification_attempts");
            builder.Property(attempt => attempt.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(attempt => attempt.Kind).HasColumnName("kind").HasColumnType("text").IsRequired();
            builder.Property(attempt => attempt.TenantId).HasColumnName("tenant_id").HasColumnType("uuid").IsRequired();
            builder.Property(attempt => attempt.DedupeKey).HasColumnName("dedupe_key").HasColumnType("text").IsRequired();
            builder.Property(attempt => attempt.TemplateKey).HasColumnName("template_key").HasColumnType("text").IsRequired();
            builder.Property(attempt => attempt.RecipientEmail).HasColumnName("recipient_email").HasColumnType("text").IsRequired();
            builder.Property(attempt => attempt.Values)
                .HasColumnName("values")
                .HasColumnType("jsonb")
                .HasConversion(new ValueConverter<IReadOnlyDictionary<string, string>, string>(
                    values => JsonSerializer.Serialize(
                        values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                        (JsonSerializerOptions?)null),
                    json => JsonSerializer.Deserialize<Dictionary<string, string>>(json, (JsonSerializerOptions?)null)
                        ?? new Dictionary<string, string>()))
                .IsRequired();
            builder.Property(attempt => attempt.State).HasColumnName("state").HasColumnType("text").HasConversion<string>().IsRequired();
            builder.Property(attempt => attempt.Attempts).HasColumnName("attempts").HasColumnType("integer").IsRequired();
            builder.Property(attempt => attempt.LastErrorCode).HasColumnName("last_error_code").HasColumnType("text").IsRequired(false);
            builder.Property(attempt => attempt.NextRetryAt).HasColumnName("next_retry_at").HasColumnType("timestamptz").IsRequired(false);
            builder.Property(attempt => attempt.SentAt).HasColumnName("sent_at").HasColumnType("timestamptz").IsRequired(false);
            builder.Property(attempt => attempt.LeaseExpiresAt).HasColumnName("lease_expires_at").HasColumnType("timestamptz").IsRequired(false);
            builder.Property(attempt => attempt.LeasedBy).HasColumnName("leased_by").HasColumnType("text").IsRequired(false);
            builder.Property(attempt => attempt.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
            builder.Property(attempt => attempt.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();

            builder.HasIndex(attempt => attempt.DedupeKey)
                .IsUnique()
                .HasDatabaseName("uq_notification_attempts_dedupe_key");

            builder.HasIndex(attempt => attempt.TenantId)
                .HasDatabaseName("ix_notification_attempts_tenant_id");

            builder.HasIndex(attempt => new { attempt.State, attempt.NextRetryAt })
                .HasDatabaseName("ix_notification_attempts_due");

            builder.HasIndex(attempt => new { attempt.State, attempt.CreatedAt })
                .HasDatabaseName("ix_notification_attempts_state_created_at");

            builder.HasOne<global::CafeHub.Domain.Tenants.Tenant>()
                .WithMany()
                .HasForeignKey(attempt => attempt.TenantId)
                .HasConstraintName("fk_notification_attempts_tenant_id")
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
