using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class CustomerSavedProductConfiguration : IEntityTypeConfiguration<CustomerSavedProduct>
{
    public void Configure(EntityTypeBuilder<CustomerSavedProduct> builder)
    {
        builder.ToTable("CustomerSavedProducts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.CustomerId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnType("datetimeoffset(3)").IsRequired();

        builder.HasIndex(x => new { x.StoreId, x.CustomerId, x.ProductId })
            .IsUnique()
            .HasDatabaseName("UX_CustomerSavedProducts_StoreId_CustomerId_ProductId");

        builder.HasIndex(x => new { x.StoreId, x.CustomerId, x.CreatedAtUtc })
            .HasDatabaseName("IX_CustomerSavedProducts_StoreId_CustomerId_CreatedAtUtc");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.ProductId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
