using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> builder)
    {
        builder.ToTable("Brands", table =>
            table.HasCheckConstraint("CK_Brands_SortOrder_NonNegative", "[SortOrder] >= 0"));
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.StoreId, x.Id })
            .HasName("AK_Brands_StoreId_Id");
        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(Brand.MaxNameLength).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(Brand.MaxSlugLength).IsRequired();
        builder.Property(x => x.LogoUrl).HasMaxLength(Brand.MaxLogoUrlLength);
        builder.Property(x => x.Description).HasMaxLength(Brand.MaxDescriptionLength);
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.SortOrder).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_Brands_Stores_StoreId").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.StoreId, x.Slug }).IsUnique()
            .HasDatabaseName("UX_Brands_StoreId_Slug");
        builder.HasIndex(x => new { x.StoreId, x.IsActive, x.SortOrder, x.Name, x.Id })
            .HasDatabaseName("IX_Brands_StoreId_IsActive_SortOrder_Name_Id");
    }
}
