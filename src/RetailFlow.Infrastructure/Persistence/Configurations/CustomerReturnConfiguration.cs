using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Returns;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

public sealed class CustomerReturnConfiguration : IEntityTypeConfiguration<CustomerReturn>
{
    public void Configure(EntityTypeBuilder<CustomerReturn> builder)
    {
        builder.ToTable("CustomerReturns", t =>
        {
            t.HasCheckConstraint("CK_CustomerReturns_Status", "[Status] IN (1, 2, 3, 4, 5, 6)");
            t.HasCheckConstraint("CK_CustomerReturns_RefundStatus", "[RefundStatus] IN (1, 2, 3, 4, 5, 6)");
            t.HasCheckConstraint("CK_CustomerReturns_EligibleRefundAmount_NonNegative", "[EligibleRefundAmount] >= 0");
        });

        builder.HasKey(r => r.Id);
        builder.HasAlternateKey(r => new { r.StoreId, r.Id })
            .HasName("AK_CustomerReturns_StoreId_Id");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.StoreId).IsRequired();
        builder.Property(r => r.OrderId).IsRequired();
        builder.Property(r => r.CustomerId).IsRequired();
        builder.Property(r => r.ReturnNumber).HasMaxLength(CustomerReturn.MaxReturnNumberLength).IsRequired();
        builder.Property(r => r.Status).HasConversion<byte>().IsRequired();
        builder.Property(r => r.Reason).HasMaxLength(CustomerReturn.MaxReasonLength).IsRequired();
        builder.Property(r => r.RejectionReason).HasMaxLength(CustomerReturn.MaxReasonLength).IsRequired(false);
        builder.Property(r => r.CurrencyCode).HasMaxLength(8).IsRequired();
        builder.Property(r => r.EligibleRefundAmount).HasPrecision(18, 3).IsRequired();
        builder.Property(r => r.RefundStatus).HasConversion<byte>().IsRequired();
        builder.Property(r => r.RefundReference).HasMaxLength(100).IsRequired(false);
        builder.Property(r => r.RefundIdempotencyKey).HasMaxLength(100).IsRequired(false);
        builder.Property(r => r.CreateIdempotencyKey).HasMaxLength(CustomerReturn.MaxIdempotencyKeyLength).IsRequired(false);
        builder.Property(r => r.CreateRequestHash).HasColumnType("char(64)").HasMaxLength(64).IsRequired(false);
        builder.Property(r => r.CreatedAtUtc).IsRequired();
        builder.Property(r => r.UpdatedAtUtc).IsRequired();
        builder.Property(r => r.CompletedAtUtc).IsRequired(false);
        builder.Property(r => r.RowVersion).IsRowVersion();

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(r => r.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(r => new { r.StoreId, r.OrderId })
            .HasPrincipalKey(o => new { o.StoreId, o.Id })
            .HasConstraintName("FK_CustomerReturns_Orders_StoreId_OrderId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(r => r.Items)
            .WithOne()
            .HasForeignKey(i => new { i.StoreId, i.CustomerReturnId })
            .HasPrincipalKey(parent => new { parent.StoreId, parent.Id })
            .HasConstraintName("FK_CustomerReturnItems_Returns_StoreId_CustomerReturnId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(r => new { r.StoreId, r.ReturnNumber })
            .IsUnique()
            .HasDatabaseName("UX_CustomerReturns_StoreId_ReturnNumber");

        builder.HasIndex(r => new { r.StoreId, r.OrderId, r.CreatedAtUtc })
            .HasDatabaseName("IX_CustomerReturns_StoreId_OrderId_CreatedAtUtc");

        builder.HasIndex(r => new { r.StoreId, r.OrderId, r.CreateIdempotencyKey })
            .IsUnique()
            .HasFilter("[CreateIdempotencyKey] IS NOT NULL")
            .HasDatabaseName("UX_CustomerReturns_StoreId_OrderId_CreateIdempotencyKey");
    }
}

public sealed class CustomerReturnItemConfiguration : IEntityTypeConfiguration<CustomerReturnItem>
{
    public void Configure(EntityTypeBuilder<CustomerReturnItem> builder)
    {
        builder.ToTable("CustomerReturnItems", t =>
        {
            t.HasCheckConstraint("CK_CustomerReturnItems_Quantity_Positive", "[Quantity] >= 1");
            t.HasCheckConstraint("CK_CustomerReturnItems_UnitPrice_NonNegative", "[UnitPrice] >= 0");
            t.HasCheckConstraint("CK_CustomerReturnItems_Disposition", "[Disposition] IN (0, 1, 2, 3, 4)");
        });

        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.StoreId).IsRequired();
        builder.Property(i => i.CustomerReturnId).IsRequired();
        builder.Property(i => i.OrderItemId).IsRequired();
        builder.Property(i => i.ProductId).IsRequired();
        builder.Property(i => i.VariantId).IsRequired(false);
        builder.Property(i => i.RestockedVariantId).IsRequired(false);
        builder.Property(i => i.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(i => i.UnitPrice).HasPrecision(18, 3).IsRequired();
        builder.Property(i => i.Quantity).IsRequired();
        builder.Property(i => i.Disposition).HasConversion<byte>().IsRequired();

        builder.HasOne<OrderItem>()
            .WithMany()
            .HasForeignKey(i => new { i.StoreId, i.OrderItemId })
            .HasPrincipalKey(orderItem => new { orderItem.StoreId, orderItem.Id })
            .HasConstraintName("FK_CustomerReturnItems_OrderItems_StoreId_OrderItemId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(i => new { i.StoreId, i.ProductId })
            .HasPrincipalKey(product => new { product.StoreId, product.Id })
            .HasConstraintName("FK_CustomerReturnItems_Products_StoreId_ProductId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(i => new { i.StoreId, i.ProductId, i.VariantId })
            .HasPrincipalKey(variant => new { variant.StoreId, variant.ProductId, variant.Id })
            .HasConstraintName("FK_CustomerReturnItems_Variants_StoreId_ProductId_VariantId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(i => new { i.StoreId, i.ProductId, i.RestockedVariantId })
            .HasPrincipalKey(variant => new { variant.StoreId, variant.ProductId, variant.Id })
            .HasConstraintName("FK_CustomerReturnItems_RestockedVariants_StoreId_ProductId_RestockedVariantId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(i => new { i.StoreId, i.OrderItemId })
            .HasDatabaseName("IX_CustomerReturnItems_StoreId_OrderItemId");
    }
}
