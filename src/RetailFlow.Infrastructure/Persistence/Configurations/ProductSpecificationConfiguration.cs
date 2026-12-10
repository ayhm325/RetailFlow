using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Catalog;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class ProductSpecificationConfiguration : IEntityTypeConfiguration<ProductSpecification>
{
    public void Configure(EntityTypeBuilder<ProductSpecification> builder)
    {
        builder.ToTable("ProductSpecifications", table =>
            table.HasCheckConstraint("CK_ProductSpecifications_SortOrder_NonNegative", "[SortOrder] >= 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.GroupName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(500).IsRequired();
        builder.Ignore(x => x.NormalizedName);
        builder.Ignore(x => x.NormalizedValue);
        builder.Property(x => x.SortOrder).IsRequired();
        builder.HasOne<Product>().WithMany(x => x.Specifications)
            .HasForeignKey(x => new { x.StoreId, x.ProductId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .HasConstraintName("FK_ProductSpecifications_Products_StoreId_ProductId")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.StoreId, x.ProductId, x.GroupName, x.SortOrder, x.Id })
            .HasDatabaseName("IX_ProductSpecifications_StoreId_ProductId_GroupName_SortOrder_Id");
        builder.HasIndex(x => new { x.StoreId, x.ProductId, x.GroupName, x.Name }).IsUnique()
            .HasDatabaseName("UX_ProductSpecifications_StoreId_ProductId_GroupName_Name");
        builder.HasIndex(x => new { x.StoreId, x.GroupName, x.Name, x.Value })
            .HasDatabaseName("IX_ProductSpecifications_StoreId_GroupName_Name_Value");
    }
}
