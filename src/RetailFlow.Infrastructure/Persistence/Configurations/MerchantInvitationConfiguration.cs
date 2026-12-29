using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class MerchantInvitationConfiguration : IEntityTypeConfiguration<MerchantInvitation>
{
    public void Configure(EntityTypeBuilder<MerchantInvitation> builder)
    {
        builder.ToTable("MerchantInvitations", table =>
        {
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint(
                "CK_MerchantInvitations_Status",
                "[Status] IN (1, 2, 3, 4)");
            table.HasCheckConstraint(
                "CK_MerchantInvitations_Role",
                "[Role] = 2");
            table.HasCheckConstraint(
                "CK_MerchantInvitations_TokenHash_Len",
                "DATALENGTH([TokenHash]) = 32");
            table.HasCheckConstraint(
                "CK_MerchantInvitations_ScopeAndRoles",
                "([InvitationScope] IS NULL AND [StoreId] IS NOT NULL AND [MerchantAccountRole] IS NULL AND [StoreMembershipRole] IS NULL) " +
                "OR ([InvitationScope] IS NOT NULL AND [InvitationScope] = 1 AND [TargetMerchantAccountId] IS NOT NULL AND [StoreId] IS NULL AND [MerchantAccountRole] IS NOT NULL AND [MerchantAccountRole] IN (1, 2, 3) AND [StoreMembershipRole] IS NULL) " +
                "OR ([InvitationScope] IS NOT NULL AND [InvitationScope] = 2 AND [TargetMerchantAccountId] IS NOT NULL AND [StoreId] IS NOT NULL AND [StoreMembershipRole] IS NOT NULL AND [StoreMembershipRole] IN (1, 2) AND ([MerchantAccountRole] IS NULL OR [MerchantAccountRole] IN (1, 2, 3)))");
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_MerchantInvitations");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.StoreId)
            .IsRequired(false);

        builder.Property(x => x.InvitationScope)
            .HasConversion<short?>()
            .IsRequired(false);

        builder.Property(x => x.TargetMerchantAccountId)
            .IsRequired(false);

        builder.Property(x => x.MerchantAccountRole)
            .HasConversion<short?>()
            .IsRequired(false);

        builder.Property(x => x.StoreMembershipRole)
            .HasConversion<short?>()
            .IsRequired(false);

        builder.Property(x => x.IntendedEmail)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.NormalizedEmail)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.Role)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.InvitedByUserId)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(x => x.TokenHash)
            .HasColumnType("binary(32)")
            .IsRequired();

        builder.Property(x => x.ProtectedDeliveryToken)
            .HasMaxLength(1024)
            .IsRequired(false);

        builder.Property(x => x.CreatedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.Property(x => x.ExpiresAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.Property(x => x.AcceptedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.AcceptedUserId)
            .IsRequired(false);

        builder.Property(x => x.RevokedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.StoreId, x.NormalizedEmail })
            .IsUnique()
            .HasFilter("[Status] = 1 AND [StoreId] IS NOT NULL")
            .HasDatabaseName("UX_MerchantInvitations_Store_NormalizedEmail_Pending");

        builder.HasIndex(x => new { x.TargetMerchantAccountId, x.NormalizedEmail })
            .IsUnique()
            .HasFilter("[Status] = 1 AND [InvitationScope] = 1 AND [TargetMerchantAccountId] IS NOT NULL")
            .HasDatabaseName("UX_MerchantInvitations_Account_NormalizedEmail_Pending");

        builder.HasIndex(x => x.TokenHash)
            .HasDatabaseName("IX_MerchantInvitations_TokenHash");

        builder.HasIndex(x => new { x.StoreId, x.Status })
            .HasDatabaseName("IX_MerchantInvitations_StoreId_Status");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_MerchantInvitations_Stores_StoreId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MerchantAccount>()
            .WithMany()
            .HasForeignKey(x => x.TargetMerchantAccountId)
            .HasConstraintName("FK_MerchantInvitations_MerchantAccounts_TargetMerchantAccountId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => new { x.TargetMerchantAccountId, x.StoreId })
            .HasPrincipalKey(s => new { s.MerchantAccountId, s.Id })
            .HasConstraintName("FK_MerchantInvitations_Stores_TargetMerchantAccountId_StoreId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
