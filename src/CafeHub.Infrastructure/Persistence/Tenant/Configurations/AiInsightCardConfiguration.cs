using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeHub.Infrastructure.Persistence.Tenant.Configurations
{
    public sealed class AiInsightCardConfiguration : IEntityTypeConfiguration<AiInsightCard>
    {
        public void Configure(EntityTypeBuilder<AiInsightCard> builder)
        {
            builder.ToTable("ai_insight_cards", table =>
            {
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_card_key_length",
                    $"char_length(card_key) BETWEEN 1 AND {AiInsightCard.MaximumCardKeyLength}");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_title_length",
                    $"char_length(title) BETWEEN 1 AND {AiInsightCard.MaximumTitleLength}");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_observation_length",
                    $"char_length(observation) BETWEEN 1 AND {AiInsightCard.MaximumObservationLength}");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_why_it_matters_length",
                    $"char_length(why_it_matters) BETWEEN 1 AND {AiInsightCard.MaximumWhyItMattersLength}");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_suggested_action_length",
                    $"char_length(suggested_action) BETWEEN 1 AND {AiInsightCard.MaximumSuggestedActionLength}");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_link_target_length",
                    $"char_length(link_target) BETWEEN 1 AND {AiInsightCard.MaximumLinkTargetLength}");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_evidence_strength",
                    "evidence_strength IN ('Low', 'Medium', 'High')");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_severity",
                    "severity IN ('Low', 'Medium', 'High', 'Critical')");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_status",
                    "status IN ('Open', 'Dismissed', 'Expired')");
                table.HasCheckConstraint(
                    "ck_ai_insight_cards_last_run_id_length",
                    $"char_length(last_run_id) BETWEEN 1 AND {AiInsightCard.MaximumRunIdLength}");
            });

            builder.HasKey(card => card.Id).HasName("pk_ai_insight_cards");
            builder.Property(card => card.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
            builder.Property(card => card.CardKey).HasColumnName("card_key").HasColumnType("text").IsRequired();
            builder.Property(card => card.BranchId).HasColumnName("branch_id").HasColumnType("uuid");
            builder.Property(card => card.Title).HasColumnName("title").HasColumnType("text").IsRequired();
            builder.Property(card => card.Observation).HasColumnName("observation").HasColumnType("text").IsRequired();
            builder.Property(card => card.WhyItMatters).HasColumnName("why_it_matters").HasColumnType("text").IsRequired();
            builder.Property(card => card.SuggestedAction).HasColumnName("suggested_action").HasColumnType("text").IsRequired();
            builder.Property(card => card.Evidence).HasColumnName("evidence").HasColumnType("jsonb").IsRequired();
            builder.Property(card => card.EvidenceStrength).HasColumnName("evidence_strength").HasColumnType("text").IsRequired();
            builder.Property(card => card.Severity).HasColumnName("severity").HasColumnType("text").IsRequired();
            builder.Property(card => card.LinkTarget).HasColumnName("link_target").HasColumnType("text").IsRequired();
            builder.Property(card => card.Status)
                .HasColumnName("status")
                .HasColumnType("text")
                .HasConversion<string>()
                .IsRequired();
            builder.Property(card => card.ValidUntil).HasColumnName("valid_until").HasColumnType("timestamptz").IsRequired();
            builder.Property(card => card.LastRunId).HasColumnName("last_run_id").HasColumnType("text").IsRequired();
            builder.Property(card => card.DismissedAt).HasColumnName("dismissed_at").HasColumnType("timestamptz");
            builder.Property(card => card.DismissedByUserId)
                .HasColumnName("dismissed_by_user_id")
                .HasColumnType("uuid");
            builder.Property(card => card.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
            builder.Property(card => card.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();

            builder.HasIndex(card => card.CardKey)
                .HasDatabaseName("uq_ai_insight_cards_card_key")
                .IsUnique();
            builder.HasIndex(card => card.BranchId)
                .HasDatabaseName("ix_ai_insight_cards_branch_id");
            builder.HasIndex(card => card.DismissedByUserId)
                .HasDatabaseName("ix_ai_insight_cards_dismissed_by_user_id");
            builder.HasIndex(card => new { card.Status, card.ValidUntil })
                .HasDatabaseName("ix_ai_insight_cards_status_valid_until");

            builder.HasOne<Branch>()
                .WithMany()
                .HasForeignKey(card => card.BranchId)
                .HasConstraintName("fk_ai_insight_cards_branch_id")
                .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<TenantUser>()
                .WithMany()
                .HasForeignKey(card => card.DismissedByUserId)
                .HasConstraintName("fk_ai_insight_cards_dismissed_by_user_id")
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
