using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class MembershipAuditLogConfiguration : IEntityTypeConfiguration<MembershipAuditLog>
{
    public void Configure(EntityTypeBuilder<MembershipAuditLog> builder)
    {
        builder.ToTable("MembershipAuditLogs", table =>
        {
            table.HasCheckConstraint(
                "CK_MembershipAuditLogs_TargetNotNull",
                "[MerchantAccountMembershipId] IS NOT NULL OR [StoreMembershipId] IS NOT NULL");
            table.HasCheckConstraint(
                "CK_MembershipAuditLogs_PreviousStatus",
                "[PreviousStatus] IS NULL OR [PreviousStatus] IN (1, 2, 3)");
            table.HasCheckConstraint(
                "CK_MembershipAuditLogs_NewStatus",
                "[NewStatus] IS NULL OR [NewStatus] IN (1, 2, 3)");
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_MembershipAuditLogs");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.MerchantAccountId)
            .IsRequired();

        builder.Property(x => x.StoreId);
        builder.Property(x => x.MerchantAccountMembershipId);
        builder.Property(x => x.StoreMembershipId);

        builder.Property(x => x.ActorUserId)
            .IsRequired();

        builder.Property(x => x.Action)
            .HasMaxLength(MembershipAuditLog.MaxActionLength)
            .IsRequired();

        builder.Property(x => x.PreviousRole);
        builder.Property(x => x.NewRole);

        builder.Property(x => x.PreviousStatus)
            .HasConversion<short?>();

        builder.Property(x => x.NewStatus)
            .HasConversion<short?>();

        builder.Property(x => x.Reason)
            .HasMaxLength(MembershipAuditLog.MaxReasonLength);

        builder.Property(x => x.CreatedAtUtc)
            .HasPrecision(3)
            .IsRequired();

        builder.HasIndex(x => new { x.MerchantAccountId, x.CreatedAtUtc })
            .HasDatabaseName("IX_MembershipAuditLogs_MerchantAccountId_CreatedAtUtc");

        builder.HasIndex(x => new { x.MerchantAccountMembershipId, x.CreatedAtUtc })
            .HasDatabaseName("IX_MembershipAuditLogs_AccountMembershipId_CreatedAtUtc");

        builder.HasIndex(x => new { x.StoreMembershipId, x.CreatedAtUtc })
            .HasDatabaseName("IX_MembershipAuditLogs_StoreMembershipId_CreatedAtUtc");

        builder.HasOne<MerchantAccount>()
            .WithMany()
            .HasForeignKey(x => x.MerchantAccountId)
            .HasConstraintName("FK_MembershipAuditLogs_MerchantAccounts_MerchantAccountId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_MembershipAuditLogs_Stores_StoreId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MerchantAccountMembership>()
            .WithMany()
            .HasForeignKey(x => x.MerchantAccountMembershipId)
            .HasConstraintName("FK_MembershipAuditLogs_MerchantAccountMemberships_MembershipId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StoreMembership>()
            .WithMany()
            .HasForeignKey(x => x.StoreMembershipId)
            .HasConstraintName("FK_MembershipAuditLogs_StoreMemberships_StoreMembershipId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RetailFlowIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .HasConstraintName("FK_MembershipAuditLogs_AspNetUsers_ActorUserId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
