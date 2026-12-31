using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Tenant.Configurations
{
    public sealed class AiInsightRunConfiguration : IEntityTypeConfiguration<AiInsightRun>
    {
        public void Configure(EntityTypeBuilder<AiInsightRun> builder)
        {
            builder.ToTable("ai_insight_runs", table =>
            {
                table.HasCheckConstraint(
                    "ck_ai_insight_runs_run_id_length",
                    $"char_length(run_id) BETWEEN 1 AND {AiInsightCard.MaximumRunIdLength}");
                table.HasCheckConstraint("ck_ai_insight_runs_received_non_negative", "received >= 0");
                table.HasCheckConstraint("ck_ai_insight_runs_created_non_negative", "created >= 0");
                table.HasCheckConstraint("ck_ai_insight_runs_updated_non_negative", "updated >= 0");
                table.HasCheckConstraint(
                    "ck_ai_insight_runs_skipped_dismissed_non_negative",
                    "skipped_dismissed >= 0");
                table.HasCheckConstraint("ck_ai_insight_runs_expired_non_negative", "expired >= 0");
            });

            builder.HasKey(run => run.Id).HasName("pk_ai_insight_runs");
            builder.Property(run => run.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(run => run.RunId).HasColumnName("run_id").HasColumnType("text").IsRequired();
            builder.Property(run => run.ProcessedAt).HasColumnName("processed_at").HasColumnType("timestamptz").IsRequired();
            builder.Property(run => run.Received).HasColumnName("received").HasColumnType("integer").IsRequired();
            builder.Property(run => run.Created).HasColumnName("created").HasColumnType("integer").IsRequired();
            builder.Property(run => run.Updated).HasColumnName("updated").HasColumnType("integer").IsRequired();
            builder.Property(run => run.SkippedDismissed)
                .HasColumnName("skipped_dismissed")
                .HasColumnType("integer")
                .IsRequired();
            builder.Property(run => run.Expired).HasColumnName("expired").HasColumnType("integer").IsRequired();

            builder.HasIndex(run => run.RunId)
                .HasDatabaseName("uq_ai_insight_runs_run_id")
                .IsUnique();
        }
    }
}
