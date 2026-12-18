using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

public sealed class CodCollectionLedgerEntryConfiguration : IEntityTypeConfiguration<CodCollectionLedgerEntry>
{
    public void Configure(EntityTypeBuilder<CodCollectionLedgerEntry> builder)
    {
        builder.ToTable("CodCollectionLedgerEntries", table => table.UseSqlOutputClause(false));

        builder.HasKey(e => e.Id);
        builder.HasAlternateKey(e => new { e.StoreId, e.Id })
            .HasName("AK_CodCollectionLedger_StoreId_Id");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.StoreId).IsRequired();
        builder.Property(e => e.OrderId).IsRequired();
        builder.Property(e => e.EntryType).HasConversion<byte>().IsRequired();
        builder.Property(e => e.ExpectedAmount).HasPrecision(18, 3).IsRequired();
        builder.Property(e => e.CollectedAmount).HasPrecision(18, 3).IsRequired();
        builder.Property(e => e.CurrencyCode).HasMaxLength(CodCollectionLedgerEntry.MaxCurrencyLength).IsRequired();
        builder.Property(e => e.CollectionReference).HasMaxLength(CodCollectionLedgerEntry.MaxReferenceLength).IsRequired();
        builder.Property(e => e.ParentEntryId).IsRequired(false);
        builder.Property(e => e.CashSessionId).IsRequired(false);
        builder.Property(e => e.ActorUserId).IsRequired();
        builder.Property(e => e.Reason).HasMaxLength(CodCollectionLedgerEntry.MaxReasonLength).IsRequired(false);
        builder.Property(e => e.IdempotencyKey).HasMaxLength(CodCollectionLedgerEntry.MaxIdempotencyKeyLength).IsRequired(false);
        builder.Property(e => e.OccurredAtUtc).IsRequired();

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(e => new { e.StoreId, e.OrderId })
            .HasPrincipalKey(o => new { o.StoreId, o.Id })
            .HasConstraintName("FK_CodCollectionLedgerEntries_Orders_StoreId_OrderId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CashReconciliationSession>()
            .WithMany()
            .HasForeignKey(e => new { e.StoreId, e.CashSessionId })
            .HasPrincipalKey(s => new { s.StoreId, s.Id })
            .HasConstraintName("FK_CodCollectionLedgerEntries_CashSessions_StoreId_CashSessionId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CodCollectionLedgerEntry>()
            .WithMany()
            .HasForeignKey(e => new { e.StoreId, e.ParentEntryId })
            .HasPrincipalKey(parent => new { parent.StoreId, parent.Id })
            .HasConstraintName("FK_CodCollectionLedgerEntries_Parent_StoreId_ParentEntryId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.StoreId, e.CollectionReference })
            .IsUnique()
            .HasDatabaseName("UX_CodCollectionLedger_StoreId_CollectionReference");

        builder.HasIndex(e => new { e.StoreId, e.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL")
            .HasDatabaseName("UX_CodCollectionLedger_StoreId_IdempotencyKey");

        builder.HasIndex(e => new { e.StoreId, e.CashSessionId })
            .HasDatabaseName("IX_CodCollectionLedger_StoreId_CashSessionId");

        builder.HasIndex(e => new { e.StoreId, e.ParentEntryId })
            .HasDatabaseName("IX_CodCollectionLedger_StoreId_ParentEntryId");

        builder.HasIndex(e => new { e.StoreId, e.OrderId, e.OccurredAtUtc })
            .HasDatabaseName("IX_CodCollectionLedger_StoreId_OrderId_OccurredAtUtc");
    }
}

public sealed class CashReconciliationSessionConfiguration : IEntityTypeConfiguration<CashReconciliationSession>
{
    public void Configure(EntityTypeBuilder<CashReconciliationSession> builder)
    {
        builder.ToTable("CashReconciliationSessions", t =>
        {
            t.HasCheckConstraint(
                "CK_CashReconciliationSessions_Counted_NonNegative",
                "[CountedRemittedAmount] >= 0");
        });

        builder.HasKey(s => s.Id);
        builder.HasAlternateKey(s => new { s.StoreId, s.Id })
            .HasName("AK_CashReconciliationSessions_StoreId_Id");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.StoreId).IsRequired();
        builder.Property(s => s.SessionReference).HasMaxLength(CashReconciliationSession.MaxReferenceLength).IsRequired();
        builder.Property(s => s.Status).HasConversion<byte>().IsRequired();
        builder.Property(s => s.CurrencyCode).HasMaxLength(8).IsRequired();
        builder.Property(s => s.ExpectedAmount).HasPrecision(18, 3).IsRequired();
        builder.Property(s => s.CountedRemittedAmount).HasPrecision(18, 3).IsRequired();
        builder.Property(s => s.VarianceAmount).HasPrecision(18, 3).IsRequired();
        builder.Property(s => s.VarianceReason).HasMaxLength(CashReconciliationSession.MaxVarianceReasonLength).IsRequired(false);
        builder.Property(s => s.OpenedByUserId).IsRequired();
        builder.Property(s => s.OpenedAtUtc).IsRequired();
        builder.Property(s => s.ClosedByUserId).IsRequired(false);
        builder.Property(s => s.ClosedAtUtc).IsRequired(false);
        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(s => s.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.StoreId, s.SessionReference })
            .IsUnique()
            .HasDatabaseName("UX_CashReconciliationSessions_StoreId_SessionReference");

        builder.HasIndex(s => new { s.StoreId, s.Status, s.OpenedAtUtc })
            .HasDatabaseName("IX_CashReconciliationSessions_StoreId_Status_OpenedAtUtc");
    }
}
