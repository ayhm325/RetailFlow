using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Returns;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

public sealed class CustomerReturnConfiguration : IEntityTypeConfiguration<CustomerReturn>
{
    public void Configure(EntityTypeBuilder<CustomerReturn> builder)
    {
        builder.ToTable("CustomerReturns");

        builder.HasKey(r => r.Id);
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
            .HasForeignKey(r => r.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(r => r.Items)
            .WithOne()
            .HasForeignKey(i => i.CustomerReturnId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(r => new { r.StoreId, r.ReturnNumber })
            .IsUnique()
            .HasDatabaseName("UX_CustomerReturns_StoreId_ReturnNumber");

        builder.HasIndex(r => new { r.StoreId, r.OrderId, r.CreatedAtUtc })
            .HasDatabaseName("IX_CustomerReturns_StoreId_OrderId_CreatedAtUtc");
    }
}

public sealed class CustomerReturnItemConfiguration : IEntityTypeConfiguration<CustomerReturnItem>
{
    public void Configure(EntityTypeBuilder<CustomerReturnItem> builder)
    {
        builder.ToTable("CustomerReturnItems", t =>
        {
            t.HasCheckConstraint("CK_CustomerReturnItems_Quantity_Positive", "[Quantity] >= 1");
        });

        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.StoreId).IsRequired();
        builder.Property(i => i.CustomerReturnId).IsRequired();
        builder.Property(i => i.OrderItemId).IsRequired();
        builder.Property(i => i.ProductId).IsRequired();
        builder.Property(i => i.VariantId).IsRequired(false);
        builder.Property(i => i.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(i => i.UnitPrice).HasPrecision(18, 3).IsRequired();
        builder.Property(i => i.Quantity).IsRequired();
        builder.Property(i => i.Disposition).HasConversion<byte>().IsRequired();

        builder.HasIndex(i => new { i.StoreId, i.OrderItemId })
            .HasDatabaseName("IX_CustomerReturnItems_StoreId_OrderItemId");
    }
}
