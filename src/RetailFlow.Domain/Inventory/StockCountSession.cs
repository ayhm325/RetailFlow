namespace RetailFlow.Domain.Inventory;

public enum StockCountStatus : byte
{
    Draft = 1,
    Counting = 2,
    PendingReview = 3,
    Completed = 4,
    Cancelled = 5
}

public enum StockCountLineStatus : byte
{
    PendingCount = 1,
    Counted = 2,
    ApprovedApplied = 3,
    Rejected = 4
}

public sealed class StockCountSession
{
    public const int MaxReferenceLength = 60;
    public const int MaxNoteLength = 500;

    private readonly List<StockCountLine> _lines = [];

    private StockCountSession()
    {
        CountReference = string.Empty;
        RowVersion = [];
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public string CountReference { get; private set; }
    public StockCountStatus Status { get; private set; }
    public string? Note { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public Guid? CompletedByUserId { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; }

    public IReadOnlyCollection<StockCountLine> Lines => _lines.AsReadOnly();

    public static StockCountSession Create(
        Guid id,
        Guid storeId,
        string countReference,
        string? note,
        Guid createdByUserId,
        IEnumerable<StockCountLine> lines,
        DateTimeOffset nowUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id is required.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId is required.", nameof(storeId));
        if (createdByUserId == Guid.Empty) throw new ArgumentException("CreatedByUserId is required.", nameof(createdByUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(countReference);

        var lineList = lines?.ToList() ?? [];
        if (lineList.Count == 0)
        {
            throw new InvalidOperationException("At least one product/variant line is required for a stock count.");
        }

        var session = new StockCountSession
        {
            Id = id,
            StoreId = storeId,
            CountReference = countReference.Trim(),
            Status = StockCountStatus.Counting,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = nowUtc.ToUniversalTime()
        };
        session._lines.AddRange(lineList);
        return session;
    }

    public void SubmitCounts(IReadOnlyDictionary<Guid, int> countedQuantities)
    {
        if (Status is not (StockCountStatus.Counting or StockCountStatus.PendingReview))
        {
            throw new InvalidOperationException($"Cannot submit counts when session status is '{Status}'.");
        }

        foreach (var line in _lines)
        {
            if (countedQuantities.TryGetValue(line.Id, out var qty))
            {
                line.RecordCount(qty);
            }
        }

        Status = StockCountStatus.PendingReview;
    }

    public void Complete(Guid completedByUserId, DateTimeOffset completedAtUtc)
    {
        if (Status != StockCountStatus.PendingReview)
        {
            throw new InvalidOperationException($"Stock count must be PendingReview before completion (current: '{Status}').");
        }

        if (completedByUserId == Guid.Empty)
        {
            throw new ArgumentException("CompletedByUserId is required.", nameof(completedByUserId));
        }

        Status = StockCountStatus.Completed;
        CompletedByUserId = completedByUserId;
        CompletedAtUtc = completedAtUtc.ToUniversalTime();
    }

    public void Cancel(DateTimeOffset nowUtc)
    {
        if (Status is StockCountStatus.Completed or StockCountStatus.Cancelled)
        {
            throw new InvalidOperationException($"Cannot cancel stock count in status '{Status}'.");
        }

        Status = StockCountStatus.Cancelled;
        CompletedAtUtc = nowUtc.ToUniversalTime();
    }
}

public sealed class StockCountLine
{
    private StockCountLine()
    {
        ProductName = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StockCountSessionId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }
    public string ProductName { get; private set; }
    public string? Sku { get; private set; }
    public int SnapshotOnHand { get; private set; }
    public int SnapshotReserved { get; private set; }
    public int? CountedOnHand { get; private set; }
    public int? VarianceAtCount { get; private set; }
    public int? LiveOnHandAtReconciliation { get; private set; }
    public int? AppliedAdjustmentDelta { get; private set; }
    public Guid? InventoryAdjustmentId { get; private set; }
    public StockCountLineStatus LineStatus { get; private set; }
    public string? DecisionNote { get; private set; }

    public static StockCountLine Create(
        Guid id,
        Guid storeId,
        Guid sessionId,
        Guid productId,
        Guid? variantId,
        string productName,
        string? sku,
        int snapshotOnHand,
        int snapshotReserved)
    {
        return new StockCountLine
        {
            Id = id,
            StoreId = storeId,
            StockCountSessionId = sessionId,
            ProductId = productId,
            VariantId = variantId,
            ProductName = productName.Trim(),
            Sku = string.IsNullOrWhiteSpace(sku) ? null : sku.Trim(),
            SnapshotOnHand = snapshotOnHand,
            SnapshotReserved = snapshotReserved,
            LineStatus = StockCountLineStatus.PendingCount
        };
    }

    public void RecordCount(int countedOnHand)
    {
        if (countedOnHand < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(countedOnHand), "Counted physical quantity cannot be negative.");
        }

        CountedOnHand = countedOnHand;
        VarianceAtCount = countedOnHand - SnapshotOnHand;
        LineStatus = StockCountLineStatus.Counted;
    }

    public void MarkApprovedApplied(int liveOnHand, int appliedDelta, Guid? adjustmentId, string? note)
    {
        if (LineStatus == StockCountLineStatus.ApprovedApplied)
        {
            throw new InvalidOperationException("Adjustment has already been applied for this stock count line.");
        }

        LiveOnHandAtReconciliation = liveOnHand;
        AppliedAdjustmentDelta = appliedDelta;
        InventoryAdjustmentId = adjustmentId;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        LineStatus = StockCountLineStatus.ApprovedApplied;
    }

    public void MarkRejected(string? note)
    {
        if (LineStatus == StockCountLineStatus.ApprovedApplied)
        {
            throw new InvalidOperationException("Cannot reject a line whose adjustment was already applied.");
        }

        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        LineStatus = StockCountLineStatus.Rejected;
    }
}
