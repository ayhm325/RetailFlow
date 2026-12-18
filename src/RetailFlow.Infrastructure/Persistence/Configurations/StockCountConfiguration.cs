using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

public sealed class StockCountSessionConfiguration : IEntityTypeConfiguration<StockCountSession>
{
    public void Configure(EntityTypeBuilder<StockCountSession> builder)
    {
        builder.ToTable("StockCountSessions");

        builder.HasKey(s => s.Id);
        builder.HasAlternateKey(s => new { s.StoreId, s.Id })
            .HasName("AK_StockCountSessions_StoreId_Id");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.StoreId).IsRequired();
        builder.Property(s => s.CountReference).HasMaxLength(StockCountSession.MaxReferenceLength).IsRequired();
        builder.Property(s => s.Status).HasConversion<byte>().IsRequired();
        builder.Property(s => s.Note).HasMaxLength(StockCountSession.MaxNoteLength).IsRequired(false);
        builder.Property(s => s.CreatedByUserId).IsRequired();
        builder.Property(s => s.CreatedAtUtc).IsRequired();
        builder.Property(s => s.CompletedByUserId).IsRequired(false);
        builder.Property(s => s.CompletedAtUtc).IsRequired(false);
        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(s => s.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Lines)
            .WithOne()
            .HasForeignKey(l => new { l.StoreId, l.StockCountSessionId })
            .HasPrincipalKey(parent => new { parent.StoreId, parent.Id })
            .HasConstraintName("FK_StockCountLines_Sessions_StoreId_StockCountSessionId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => new { s.StoreId, s.CountReference })
            .IsUnique()
            .HasDatabaseName("UX_StockCountSessions_StoreId_CountReference");

        builder.HasIndex(s => new { s.StoreId, s.Status, s.CreatedAtUtc })
            .HasDatabaseName("IX_StockCountSessions_StoreId_Status_CreatedAtUtc");
    }
}

public sealed class StockCountLineConfiguration : IEntityTypeConfiguration<StockCountLine>
{
    public void Configure(EntityTypeBuilder<StockCountLine> builder)
    {
        builder.ToTable("StockCountLines");

        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.StoreId).IsRequired();
        builder.Property(l => l.StockCountSessionId).IsRequired();
        builder.Property(l => l.ProductId).IsRequired();
        builder.Property(l => l.VariantId).IsRequired(false);
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Sku).HasMaxLength(80).IsRequired(false);
        builder.Property(l => l.SnapshotOnHand).IsRequired();
        builder.Property(l => l.SnapshotReserved).IsRequired();
        builder.Property(l => l.CountedOnHand).IsRequired(false);
        builder.Property(l => l.VarianceAtCount).IsRequired(false);
        builder.Property(l => l.LiveOnHandAtReconciliation).IsRequired(false);
        builder.Property(l => l.AppliedAdjustmentDelta).IsRequired(false);
        builder.Property(l => l.InventoryAdjustmentId).IsRequired(false);
        builder.Property(l => l.LineStatus).HasConversion<byte>().IsRequired();
        builder.Property(l => l.DecisionNote).HasMaxLength(StockCountSession.MaxNoteLength).IsRequired(false);
        builder.Property(l => l.ObservedOnHand).IsRequired(false);
        builder.Property(l => l.ObservedReserved).IsRequired(false);
        builder.Property(l => l.ObservedRowVersion).HasMaxLength(16).IsRequired(false);
        builder.Property(l => l.CountObservedAtUtc).IsRequired(false);
        builder.Property(l => l.HasActiveLease).HasDefaultValue(false).IsRequired();
        builder.Property(l => l.LeaseOwnerUserId).IsRequired(false);
        builder.Property(l => l.LeaseAcquiredAtUtc).IsRequired(false);
        builder.Property(l => l.LeaseExpiresAtUtc).IsRequired(false);
        builder.Property(l => l.VarianceReasonCode).HasConversion<byte>().IsRequired(false);
        builder.Property(l => l.ReconciledByUserId).IsRequired(false);
        builder.Property(l => l.ReconciledAtUtc).IsRequired(false);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(l => new { l.StoreId, l.ProductId })
            .HasPrincipalKey(product => new { product.StoreId, product.Id })
            .HasConstraintName("FK_StockCountLines_Products_StoreId_ProductId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(l => new { l.StoreId, l.ProductId, l.VariantId })
            .HasPrincipalKey(variant => new { variant.StoreId, variant.ProductId, variant.Id })
            .HasConstraintName("FK_StockCountLines_Variants_StoreId_ProductId_VariantId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<InventoryAdjustment>()
            .WithMany()
            .HasForeignKey(l => new { l.StoreId, l.InventoryAdjustmentId })
            .HasPrincipalKey(adjustment => new { adjustment.StoreId, adjustment.Id })
            .HasConstraintName("FK_StockCountLines_InventoryAdjustments_StoreId_InventoryAdjustmentId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.StoreId, l.StockCountSessionId })
            .HasDatabaseName("IX_StockCountLines_StoreId_SessionId");

        builder.HasIndex(l => new { l.StoreId, l.HasActiveLease, l.LeaseExpiresAtUtc })
            .HasDatabaseName("IX_StockCountLines_StoreId_ActiveLease");

        builder.HasIndex(l => new { l.StoreId, l.ProductId })
            .IsUnique()
            .HasFilter("[VariantId] IS NULL AND [HasActiveLease] = 1")
            .HasDatabaseName("UX_StockCountLines_ActiveLease_Simple");

        builder.HasIndex(l => new { l.StoreId, l.ProductId, l.VariantId })
            .IsUnique()
            .HasFilter("[VariantId] IS NOT NULL AND [HasActiveLease] = 1")
            .HasDatabaseName("UX_StockCountLines_ActiveLease_Variant");
    }
}
