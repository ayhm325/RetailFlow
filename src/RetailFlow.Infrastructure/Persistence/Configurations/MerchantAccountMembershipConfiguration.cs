using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class MerchantAccountMembershipConfiguration : IEntityTypeConfiguration<MerchantAccountMembership>
{
    public void Configure(EntityTypeBuilder<MerchantAccountMembership> builder)
    {
        builder.ToTable("MerchantAccountMemberships", table =>
        {
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint(
                "CK_MerchantAccountMemberships_Role",
                "[Role] IN (1, 2, 3)");
            table.HasCheckConstraint(
                "CK_MerchantAccountMemberships_Status",
                "[Status] IN (1, 2, 3)");
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_MerchantAccountMemberships");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.MerchantAccountId)
            .IsRequired();

        builder.Property(x => x.UserId)
            .IsRequired();

        builder.Property(x => x.Role)
            .HasConversion<short>()
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<short>()
            .IsRequired();

        builder.Property(x => x.StatusReason)
            .HasMaxLength(MerchantAccountMembership.MaxStatusReasonLength);

        builder.Property(x => x.StatusChangedAtUtc)
            .HasPrecision(3);

        builder.Property(x => x.CreatedAtUtc)
            .HasPrecision(3)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasAlternateKey(x => new { x.MerchantAccountId, x.Id })
            .HasName("AK_MerchantAccountMemberships_AccountId_Id");

        builder.HasIndex(x => new { x.MerchantAccountId, x.UserId })
            .IsUnique()
            .HasDatabaseName("UX_MerchantAccountMemberships_MerchantAccountId_UserId");

        builder.HasIndex(x => new { x.UserId, x.Status })
            .HasDatabaseName("IX_MerchantAccountMemberships_UserId_Status");

        // Enforces at most one active Owner membership (Role = 1 AND Status = 1) per MerchantAccount.
        // Note (DB-01): Does not by itself guarantee equality with MerchantAccounts.FoundingOwnerMembershipId
        // or block a single orphaned active Owner when FoundingOwnerMembershipId IS NULL via direct SQL.
        builder.HasIndex(x => x.MerchantAccountId)
            .IsUnique()
            .HasFilter("[Role] = 1 AND [Status] = 1")
            .HasDatabaseName("UX_MerchantAccountMemberships_MerchantAccountId_ActiveOwner");

        builder.HasOne<MerchantAccount>()
            .WithMany()
            .HasForeignKey(x => x.MerchantAccountId)
            .HasConstraintName("FK_MerchantAccountMemberships_MerchantAccounts_MerchantAccountId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RetailFlowIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("FK_MerchantAccountMemberships_AspNetUsers_UserId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
