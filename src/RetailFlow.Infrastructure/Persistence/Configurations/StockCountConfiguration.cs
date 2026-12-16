using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

public sealed class StockCountSessionConfiguration : IEntityTypeConfiguration<StockCountSession>
{
    public void Configure(EntityTypeBuilder<StockCountSession> builder)
    {
        builder.ToTable("StockCountSessions");

        builder.HasKey(s => s.Id);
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
            .HasForeignKey(l => l.StockCountSessionId)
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

        builder.HasIndex(l => new { l.StoreId, l.StockCountSessionId })
            .HasDatabaseName("IX_StockCountLines_StoreId_SessionId");
    }
}
