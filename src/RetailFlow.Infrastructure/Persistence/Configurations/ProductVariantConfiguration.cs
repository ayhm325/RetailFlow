using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Catalog;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class ProductOptionConfiguration : IEntityTypeConfiguration<ProductOption>
{
    public void Configure(EntityTypeBuilder<ProductOption> builder)
    {
        builder.ToTable("ProductOptions", t =>
            t.HasCheckConstraint("CK_ProductOptions_SortOrder_NonNegative", "[SortOrder] >= 0"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasAlternateKey(x => new { x.StoreId, x.ProductId, x.Id })
            .HasName("AK_ProductOptions_StoreId_ProductId_Id");

        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(ProductOption.MaxNameLength).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(ProductOption.MaxNameLength).IsRequired();
        builder.Property(x => x.SortOrder).IsRequired();

        builder.HasIndex(x => new { x.StoreId, x.ProductId, x.NormalizedName })
            .IsUnique()
            .HasDatabaseName("UX_ProductOptions_StoreId_ProductId_NormalizedName");

        builder.HasOne<Product>()
            .WithMany(x => x.Options)
            .HasForeignKey(x => new { x.StoreId, x.ProductId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .HasConstraintName("FK_ProductOptions_Products_StoreId_ProductId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        builder.ToTable("ProductVariants", t =>
        {
            t.HasTrigger("TR_ProductVariants_ProductSkuRegistry");
            t.UseSqlOutputClause(false);
            t.HasCheckConstraint("CK_ProductVariants_Price_NonNegative", "[Price] IS NULL OR [Price] >= 0");
            t.HasCheckConstraint("CK_ProductVariants_SortOrder_NonNegative", "[SortOrder] >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasAlternateKey(x => new { x.StoreId, x.ProductId, x.Id })
            .HasName("AK_ProductVariants_StoreId_ProductId_Id");
        builder.HasAlternateKey(x => new { x.StoreId, x.Id })
            .HasName("AK_ProductVariants_StoreId_Id");

        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.Sku).HasMaxLength(ProductVariant.MaxSkuLength);
        builder.Property(x => x.CombinationKey).HasMaxLength(ProductVariant.MaxCombinationKeyLength).IsRequired();
        builder.Property(x => x.OptionSummary).HasMaxLength(ProductVariant.MaxOptionSummaryLength).IsRequired();
        builder.Property(x => x.Price).HasPrecision(19, 4);
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.SortOrder).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion().IsRequired();

        builder.HasIndex(x => new { x.StoreId, x.ProductId, x.CombinationKey })
            .IsUnique()
            .HasDatabaseName("UX_ProductVariants_StoreId_ProductId_CombinationKey");

        builder.HasIndex(x => new { x.StoreId, x.Sku })
            .IsUnique()
            .HasFilter("[Sku] IS NOT NULL")
            .HasDatabaseName("UX_ProductVariants_StoreId_Sku");

        builder.HasOne<Product>()
            .WithMany(x => x.Variants)
            .HasForeignKey(x => new { x.StoreId, x.ProductId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .HasConstraintName("FK_ProductVariants_Products_StoreId_ProductId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductVariantOptionValueConfiguration : IEntityTypeConfiguration<ProductVariantOptionValue>
{
    public void Configure(EntityTypeBuilder<ProductVariantOptionValue> builder)
    {
        builder.ToTable("ProductVariantOptionValues");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.VariantId).IsRequired();
        builder.Property(x => x.OptionId).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(ProductVariantOptionValue.MaxValueLength).IsRequired();
        builder.Property(x => x.NormalizedValue).HasMaxLength(ProductVariantOptionValue.MaxValueLength).IsRequired();

        builder.HasIndex(x => new { x.StoreId, x.VariantId, x.OptionId })
            .IsUnique()
            .HasDatabaseName("UX_ProductVariantOptionValues_StoreId_VariantId_OptionId");

        builder.HasOne<ProductVariant>()
            .WithMany(x => x.OptionValues)
            .HasForeignKey(x => new { x.StoreId, x.ProductId, x.VariantId })
            .HasPrincipalKey(x => new { x.StoreId, x.ProductId, x.Id })
            .HasConstraintName("FK_ProductVariantOptionValues_ProductVariants")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductOption>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.ProductId, x.OptionId })
            .HasPrincipalKey(x => new { x.StoreId, x.ProductId, x.Id })
            .HasConstraintName("FK_ProductVariantOptionValues_ProductOptions")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
