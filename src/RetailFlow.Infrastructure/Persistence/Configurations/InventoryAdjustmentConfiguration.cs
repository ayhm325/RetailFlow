using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class InventoryAdjustmentConfiguration : IEntityTypeConfiguration<InventoryAdjustment>
{
    public void Configure(EntityTypeBuilder<InventoryAdjustment> builder)
    {
        builder.ToTable("InventoryAdjustments", t =>
        {
            t.HasCheckConstraint("CK_InventoryAdjustments_OperationType", "[OperationType] IN (1, 2, 3, 4, 5, 6)");
            t.HasCheckConstraint(
                "CK_InventoryAdjustments_Deltas_ByOperationType",
                "([OperationType] IN (1, 2, 6) AND [OnHandDelta] < 0 AND [ReservedDelta] = [OnHandDelta]) OR ([OperationType] IN (3, 4) AND [OnHandDelta] > 0 AND [ReservedDelta] = 0) OR ([OperationType] = 5 AND [OnHandDelta] < 0 AND [ReservedDelta] = 0)");
            t.HasCheckConstraint(
                "CK_InventoryAdjustments_OrderReference_ByOperationType",
                "([OperationType] IN (1, 2, 6) AND [OrderId] IS NOT NULL AND [OrderItemId] IS NOT NULL) OR ([OperationType] IN (3, 4, 5) AND [OrderId] IS NULL AND [OrderItemId] IS NULL)");
        });

        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.StoreId, x.Id })
            .HasName("AK_InventoryAdjustments_StoreId_Id");
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.OrderId);
        builder.Property(x => x.OrderItemId);
        builder.Property(x => x.FulfillmentAttemptItemId);
        builder.Property(x => x.OperationType).HasConversion<int>().IsRequired();
        builder.Property(x => x.OnHandDelta).IsRequired();
        builder.Property(x => x.ReservedDelta).IsRequired();
        builder.Property(x => x.ReasonCode).HasConversion<int?>();
        builder.Property(x => x.ActorUserId);
        builder.Property(x => x.OccurredAtUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property(x => x.Note).HasMaxLength(500);

        builder.HasIndex([nameof(InventoryAdjustment.StoreId), nameof(InventoryAdjustment.OrderItemId)], "UX_InventoryAdjustments_OrderItem_WriteOff")
            .IsUnique()
            .HasFilter("[OperationType] IN (1, 2)");

        builder.HasIndex([nameof(InventoryAdjustment.StoreId), nameof(InventoryAdjustment.OrderItemId)], "UX_InventoryAdjustments_OrderItem_Commit")
            .IsUnique()
            .HasFilter("[OperationType] = 6");

        builder.HasIndex(x => new { x.StoreId, x.OccurredAtUtc })
            .HasDatabaseName("IX_InventoryAdjustments_StoreId_OccurredAtUtc");

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.ProductId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.ProductId, x.VariantId })
            .HasPrincipalKey(x => new { x.StoreId, x.ProductId, x.Id })
            .HasConstraintName("FK_InventoryAdjustments_ProductVariants")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.OrderId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderItem>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.OrderId, x.OrderItemId })
            .HasPrincipalKey(x => new { x.StoreId, x.OrderId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<FulfillmentAttemptItem>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.FulfillmentAttemptItemId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
