using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class MerchantAccountConfiguration : IEntityTypeConfiguration<MerchantAccount>
{
    public void Configure(EntityTypeBuilder<MerchantAccount> builder)
    {
        builder.ToTable("MerchantAccounts", table =>
        {
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint(
                "CK_MerchantAccounts_Status",
                "[Status] IN (1, 2, 3)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Name)
            .HasMaxLength(MerchantAccount.MaxNameLength)
            .IsRequired();

        builder.Property(x => x.Slug)
            .HasMaxLength(MerchantAccount.MaxSlugLength)
            .IsRequired();

        builder.HasIndex(x => x.Slug)
            .IsUnique()
            .HasDatabaseName("UX_MerchantAccounts_Slug");

        builder.Property(x => x.LogoUrl)
            .HasMaxLength(MerchantAccount.MaxLogoUrlLength);

        builder.Property(x => x.Status)
            .HasConversion<short>()
            .HasDefaultValue(MerchantAccountStatus.Active)
            .IsRequired();

        builder.Property(x => x.FoundingOwnerMembershipId);

        builder.Property(x => x.CreatedAtUtc)
            .HasPrecision(3)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasOne<MerchantAccountMembership>()
            .WithMany()
            .HasForeignKey(x => new { x.Id, x.FoundingOwnerMembershipId })
            .HasPrincipalKey(m => new { m.MerchantAccountId, m.Id })
            .HasConstraintName("FK_MerchantAccounts_FoundingOwnerMembership")
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
