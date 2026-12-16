using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class MerchantSavedOrderViewConfiguration : IEntityTypeConfiguration<MerchantSavedOrderView>
{
    public void Configure(EntityTypeBuilder<MerchantSavedOrderView> builder)
    {
        builder.ToTable("MerchantSavedOrderViews", t =>
        {
            t.HasCheckConstraint(
                "CK_MerchantSavedOrderViews_Name_NotEmpty",
                "LEN(LTRIM(RTRIM([Name]))) > 0");
            t.HasCheckConstraint(
                "CK_MerchantSavedOrderViews_DefinitionVersion_Positive",
                "[DefinitionVersion] >= 1");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.OwnerUserId).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(MerchantSavedOrderView.MaxNameLength).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(MerchantSavedOrderView.MaxNameLength).IsRequired();
        builder.Property(x => x.DefinitionJson).HasMaxLength(MerchantSavedOrderView.MaxDefinitionJsonLength).IsRequired();
        builder.Property(x => x.DefinitionVersion).IsRequired();
        builder.Property(x => x.IsDefault).IsRequired();
        builder.Property(x => x.CreatedUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property(x => x.UpdatedUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.StoreId, x.OwnerUserId, x.NormalizedName })
            .IsUnique()
            .HasDatabaseName("UX_MerchantSavedOrderViews_StoreId_OwnerUserId_NormalizedName");

        builder.HasIndex(x => new { x.StoreId, x.OwnerUserId })
            .IsUnique()
            .HasFilter("[IsDefault] = 1")
            .HasDatabaseName("UX_MerchantSavedOrderViews_StoreId_OwnerUserId_Default");

        builder.HasIndex(x => new { x.StoreId, x.OwnerUserId, x.UpdatedUtc })
            .HasDatabaseName("IX_MerchantSavedOrderViews_StoreId_OwnerUserId_UpdatedUtc");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RetailFlowIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
