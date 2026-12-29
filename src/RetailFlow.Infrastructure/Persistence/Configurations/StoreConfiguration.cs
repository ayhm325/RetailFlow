using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("Stores", table =>
        {
            table.HasCheckConstraint(
                "CK_Stores_Id_NotEmpty",
                "[Id] <> '00000000-0000-0000-0000-000000000000'");

            table.HasCheckConstraint(
                "CK_Stores_StoreType",
                "[StoreType] IN (1, 2)");

            table.HasCheckConstraint(
                "CK_Stores_Status",
                "[Status] IN (1, 2, 3, 4)");

            table.HasCheckConstraint(
                "CK_Stores_SuspensionKind",
                "[SuspensionKind] IN (0, 1, 2, 3)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MerchantAccountId)
            .IsRequired();

        builder.HasAlternateKey(x => new { x.MerchantAccountId, x.Id })
            .HasName("AK_Stores_MerchantAccountId_Id");

        builder.HasOne(x => x.MerchantAccount)
            .WithMany()
            .HasForeignKey(x => x.MerchantAccountId)
            .HasConstraintName("FK_Stores_MerchantAccounts_MerchantAccountId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.Slug)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.StoreType)
            .HasConversion<short>()
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<short>()
            .IsRequired();

        builder.Property(x => x.SuspensionKind)
            .HasConversion<short>()
            .HasDefaultValue(StoreSuspensionKind.None)
            .IsRequired();

        builder.Property(x => x.StatusReason)
            .HasMaxLength(Store.MaxStatusReasonLength);

        builder.Property(x => x.StatusChangedAtUtc)
            .HasPrecision(3);

        builder.Property(x => x.LogoUrl)
            .HasMaxLength(Store.MaxLogoUrlLength);

        builder.Property(x => x.PrimaryColor)
            .HasMaxLength(32);

        builder.Property(x => x.ContactEmail)
            .HasMaxLength(256);

        builder.Property(x => x.ContactPhone)
            .HasMaxLength(32);

        builder.Property(x => x.CreatedAtUtc)
            .HasPrecision(3)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.Slug)
            .IsUnique()
            .HasDatabaseName("UX_Stores_Slug");
    }
}
