using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Notifications;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

public sealed class MerchantNotificationOutboxMessageConfiguration : IEntityTypeConfiguration<MerchantNotificationOutboxMessage>
{
    public void Configure(EntityTypeBuilder<MerchantNotificationOutboxMessage> builder)
    {
        builder.ToTable("MerchantNotificationOutboxMessages", t =>
        {
            t.HasCheckConstraint(
                "CK_MerchantNotificationOutboxMessages_PayloadVersion_Positive",
                "[PayloadVersion] >= 1");
            t.HasCheckConstraint(
                "CK_MerchantNotificationOutboxMessages_AttemptCount_NonNegative",
                "[AttemptCount] >= 0");
        });

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.StoreId).IsRequired();
        builder.Property(m => m.EventType).HasConversion<byte>().IsRequired();
        builder.Property(m => m.PayloadVersion).IsRequired();
        builder.Property(m => m.AggregateType).HasMaxLength(MerchantNotificationOutboxMessage.MaxAggregateTypeLength).IsRequired();
        builder.Property(m => m.AggregateId).IsRequired();
        builder.Property(m => m.PayloadJson).HasMaxLength(MerchantNotificationOutboxMessage.MaxPayloadJsonLength).IsRequired();
        builder.Property(m => m.DeduplicationKey).HasMaxLength(MerchantNotificationOutboxMessage.MaxDeduplicationKeyLength).IsRequired();
        builder.Property(m => m.Status).HasConversion<byte>().IsRequired();
        builder.Property(m => m.CreatedAtUtc).IsRequired();
        builder.Property(m => m.NextAttemptAtUtc).IsRequired();
        builder.Property(m => m.AttemptCount).IsRequired();
        builder.Property(m => m.ClaimToken).IsRequired(false);
        builder.Property(m => m.LeaseExpiresAtUtc).IsRequired(false);
        builder.Property(m => m.CompletedAtUtc).IsRequired(false);
        builder.Property(m => m.DeadLetteredAtUtc).IsRequired(false);
        builder.Property(m => m.TerminalAtUtc).IsRequired(false);
        builder.Property(m => m.LastFailureCode).HasMaxLength(MerchantNotificationOutboxMessage.MaxFailureCodeLength).IsRequired(false);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(m => m.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => new { m.StoreId, m.DeduplicationKey })
            .IsUnique()
            .HasDatabaseName("UX_MerchantNotificationOutbox_StoreId_DeduplicationKey");

        builder.HasIndex(m => new { m.Status, m.NextAttemptAtUtc, m.CreatedAtUtc })
            .HasDatabaseName("IX_MerchantNotificationOutbox_Status_NextAttempt_Created");

        builder.HasIndex(m => new { m.Status, m.TerminalAtUtc })
            .HasDatabaseName("IX_MerchantNotificationOutbox_Status_TerminalAtUtc");
    }
}

public sealed class MerchantNotificationConfiguration : IEntityTypeConfiguration<MerchantNotification>
{
    public void Configure(EntityTypeBuilder<MerchantNotification> builder)
    {
        builder.ToTable("MerchantNotifications");

        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.StoreId).IsRequired();
        builder.Property(n => n.RecipientUserId).IsRequired();
        builder.Property(n => n.OutboxEventId).IsRequired();
        builder.Property(n => n.EventType).HasConversion<byte>().IsRequired();
        builder.Property(n => n.Severity).HasConversion<byte>().IsRequired();
        builder.Property(n => n.ResourceType).HasMaxLength(MerchantNotification.MaxResourceTypeLength).IsRequired();
        builder.Property(n => n.ResourceId).IsRequired();
        builder.Property(n => n.TitleKey).HasMaxLength(MerchantNotification.MaxTitleKeyLength).IsRequired();
        builder.Property(n => n.BodyKey).HasMaxLength(MerchantNotification.MaxBodyKeyLength).IsRequired();
        builder.Property(n => n.DataJson).HasMaxLength(MerchantNotification.MaxDataJsonLength).IsRequired();
        builder.Property(n => n.DeduplicationKey).HasMaxLength(MerchantNotification.MaxDeduplicationKeyLength).IsRequired();
        builder.Property(n => n.CreatedAtUtc).IsRequired();
        builder.Property(n => n.ReadAtUtc).IsRequired(false);
        builder.Property(n => n.IsRead).IsRequired();

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(n => n.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RetailFlowIdentityUser>()
            .WithMany()
            .HasForeignKey(n => n.RecipientUserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(n => new { n.StoreId, n.RecipientUserId, n.DeduplicationKey })
            .IsUnique()
            .HasDatabaseName("UX_MerchantNotifications_StoreId_Recipient_DeduplicationKey");

        builder.HasIndex(n => new { n.StoreId, n.RecipientUserId, n.IsRead, n.CreatedAtUtc })
            .HasDatabaseName("IX_MerchantNotifications_StoreId_Recipient_IsRead_CreatedAtUtc");
    }
}
