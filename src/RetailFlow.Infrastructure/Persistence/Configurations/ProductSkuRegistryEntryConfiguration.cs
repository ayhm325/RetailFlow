using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Catalog;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class ProductSkuRegistryEntryConfiguration : IEntityTypeConfiguration<ProductSkuRegistryEntry>
{
    public void Configure(EntityTypeBuilder<ProductSkuRegistryEntry> builder)
    {
        builder.ToTable("ProductSkuRegistry", table =>
            table.HasCheckConstraint("CK_ProductSkuRegistry_Owner", "[ProductId] <> '00000000-0000-0000-0000-000000000000'"));

        builder.HasKey(x => new { x.StoreId, x.NormalizedSku })
            .HasName("PK_ProductSkuRegistry");

        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.NormalizedSku).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.VariantId);

        builder.HasIndex(x => new { x.StoreId, x.ProductId })
            .IsUnique()
            .HasFilter("[VariantId] IS NULL")
            .HasDatabaseName("UX_ProductSkuRegistry_ProductOwner");

        builder.HasIndex(x => new { x.StoreId, x.VariantId })
            .IsUnique()
            .HasFilter("[VariantId] IS NOT NULL")
            .HasDatabaseName("UX_ProductSkuRegistry_VariantOwner");

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.ProductId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .HasConstraintName("FK_ProductSkuRegistry_Products")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.ProductId, x.VariantId })
            .HasPrincipalKey(x => new { x.StoreId, x.ProductId, x.Id })
            .HasConstraintName("FK_ProductSkuRegistry_ProductVariants")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
