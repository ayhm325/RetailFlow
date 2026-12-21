using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class CartAddOperationConfiguration : IEntityTypeConfiguration<CartAddOperation>
{
    public void Configure(EntityTypeBuilder<CartAddOperation> builder)
    {
        builder.ToTable("CartAddOperations");
        builder.HasKey(x => new { x.StoreId, x.CustomerId, x.OperationId })
            .HasName("PK_CartAddOperations");
        builder.HasIndex(x => new { x.StoreId, x.ProductId, x.VariantId })
            .HasDatabaseName("IX_CartAddOperations_StoreId_ProductId_VariantId");
        builder.HasIndex(x => x.CreatedAtUtc)
            .HasDatabaseName("IX_CartAddOperations_CreatedAtUtc");
        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.CustomerId).IsRequired();
        builder.Property(x => x.OperationId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.Quantity).IsRequired();
        builder.Property(x => x.CreatedAtUtc)
            .HasPrecision(3)
            .HasDefaultValueSql("CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))")
            .IsRequired();
    }
}
