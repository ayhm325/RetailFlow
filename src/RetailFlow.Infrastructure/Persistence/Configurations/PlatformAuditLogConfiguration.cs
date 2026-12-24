using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class PlatformAuditLogConfiguration : IEntityTypeConfiguration<PlatformAuditLog>
{
    public void Configure(EntityTypeBuilder<PlatformAuditLog> builder)
    {
        builder.ToTable("PlatformAuditLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ActorUserId);
        builder.Property(x => x.ActorEmail).HasMaxLength(PlatformAuditLog.MaxActorEmailLength);
        builder.Property(x => x.Action).HasMaxLength(PlatformAuditLog.MaxActionLength).IsRequired();
        builder.Property(x => x.TargetStoreId);
        builder.Property(x => x.TargetStoreSlug).HasMaxLength(PlatformAuditLog.MaxTargetStoreSlugLength);
        builder.Property(x => x.Summary).HasMaxLength(PlatformAuditLog.MaxSummaryLength).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(PlatformAuditLog.MaxReasonLength);
        builder.Property(x => x.CorrelationId).HasMaxLength(PlatformAuditLog.MaxCorrelationIdLength);
        builder.Property(x => x.IpAddress).HasMaxLength(PlatformAuditLog.MaxIpAddressLength);
        builder.Property(x => x.TargetType).HasMaxLength(PlatformAuditLog.MaxTargetTypeLength);
        builder.Property(x => x.TargetId).HasMaxLength(PlatformAuditLog.MaxTargetIdLength);
        builder.Property(x => x.Outcome)
            .HasMaxLength(PlatformAuditLog.MaxOutcomeLength)
            .HasDefaultValue(PlatformAuditLog.OutcomeSucceeded)
            .IsRequired();
        builder.Property(x => x.MetadataJson).HasMaxLength(PlatformAuditLog.MaxMetadataJsonLength);
        builder.Property(x => x.CreatedAtUtc).IsRequired();

        builder.HasIndex(x => x.CreatedAtUtc)
            .HasDatabaseName("IX_PlatformAuditLogs_CreatedAtUtc");
        builder.HasIndex(x => new { x.Action, x.CreatedAtUtc })
            .HasDatabaseName("IX_PlatformAuditLogs_Action_CreatedAtUtc");
        builder.HasIndex(x => new { x.TargetStoreId, x.CreatedAtUtc })
            .HasDatabaseName("IX_PlatformAuditLogs_TargetStoreId_CreatedAtUtc");
        builder.HasIndex(x => new { x.TargetType, x.TargetId })
            .HasDatabaseName("IX_PlatformAuditLogs_TargetType_TargetId");
        builder.HasIndex(x => x.ActorEmail)
            .HasDatabaseName("IX_PlatformAuditLogs_ActorEmail");
    }
}
