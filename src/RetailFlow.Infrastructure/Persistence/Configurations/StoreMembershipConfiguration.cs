using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class StoreMembershipConfiguration : IEntityTypeConfiguration<StoreMembership>
{
    public void Configure(EntityTypeBuilder<StoreMembership> builder)
    {
        builder.ToTable("StoreMemberships", table =>
        {
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint(
                "CK_StoreMemberships_Role",
                "[Role] IN (1, 2)");
            table.HasCheckConstraint(
                "CK_StoreMemberships_Status",
                "[Status] IN (1, 2, 3)");
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_StoreMemberships");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.MerchantAccountId)
            .IsRequired();

        builder.Property(x => x.StoreId)
            .IsRequired();

        builder.Property(x => x.MerchantAccountMembershipId)
            .IsRequired();

        builder.Property(x => x.Role)
            .HasConversion<short>()
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<short>()
            .IsRequired();

        builder.Property(x => x.StatusReason)
            .HasMaxLength(StoreMembership.MaxStatusReasonLength);

        builder.Property(x => x.StatusChangedAtUtc)
            .HasPrecision(3);

        builder.Property(x => x.CreatedAtUtc)
            .HasPrecision(3)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.StoreId, x.MerchantAccountMembershipId })
            .IsUnique()
            .HasDatabaseName("UX_StoreMemberships_StoreId_AccountMembershipId");

        builder.HasIndex(x => new { x.MerchantAccountMembershipId, x.Status })
            .HasDatabaseName("IX_StoreMemberships_AccountMembershipId_Status");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => new { x.MerchantAccountId, x.StoreId })
            .HasPrincipalKey(s => new { s.MerchantAccountId, s.Id })
            .HasConstraintName("FK_StoreMemberships_Stores_AccountId_StoreId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MerchantAccountMembership>()
            .WithMany()
            .HasForeignKey(x => new { x.MerchantAccountId, x.MerchantAccountMembershipId })
            .HasPrincipalKey(m => new { m.MerchantAccountId, m.Id })
            .HasConstraintName("FK_StoreMemberships_MerchantAccountMemberships_AccountId_MembershipId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
