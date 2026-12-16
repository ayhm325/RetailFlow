namespace RetailFlow.Domain.Inventory;

public enum StockCountStatus : byte
{
    Draft = 1,
    Counting = 2,
    PendingReview = 3,
    Completed = 4,
    Cancelled = 5,
    CompletedWithExceptions = 6
}

public enum StockCountLineStatus : byte
{
    PendingCount = 1,
    Counted = 2,
    ApprovedApplied = 3,
    Rejected = 4
}

public enum VarianceReasonCode : byte
{
    None = 0,
    Miscount = 1,
    Damaged = 2,
    Shrinkage = 3,
    ReceivingCorrection = 4,
    Other = 5
}

public sealed class StockCountSession
{
    public const int MaxReferenceLength = 60;
    public const int MaxNoteLength = 500;
    public const int MaxPerSession = 200;
    public const int DefaultLeaseMinutes = 15;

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

    public void MarkPendingReviewIfCounting()
    {
        if (Status == StockCountStatus.Counting && _lines.Any(l => l.LineStatus == StockCountLineStatus.Counted))
        {
            Status = StockCountStatus.PendingReview;
        }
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

        if (_lines.Any(l => l.HasActiveLease))
        {
            throw new InvalidOperationException("Cannot complete stock count while one or more lines still hold an active count lock.");
        }

        Status = _lines.All(l => l.LineStatus == StockCountLineStatus.ApprovedApplied)
            ? StockCountStatus.Completed
            : StockCountStatus.CompletedWithExceptions;
        CompletedByUserId = completedByUserId;
        CompletedAtUtc = completedAtUtc.ToUniversalTime();
    }

    public void Cancel(DateTimeOffset nowUtc)
    {
        if (Status is StockCountStatus.Completed or StockCountStatus.CompletedWithExceptions or StockCountStatus.Cancelled)
        {
            throw new InvalidOperationException($"Cannot cancel stock count in status '{Status}'.");
        }

        foreach (var line in _lines)
        {
            line.ReleaseLease();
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
    public int? ObservedOnHand { get; private set; }
    public int? ObservedReserved { get; private set; }
    public byte[]? ObservedRowVersion { get; private set; }
    public DateTimeOffset? CountObservedAtUtc { get; private set; }
    public bool HasActiveLease { get; private set; }
    public Guid? LeaseOwnerUserId { get; private set; }
    public DateTimeOffset? LeaseAcquiredAtUtc { get; private set; }
    public DateTimeOffset? LeaseExpiresAtUtc { get; private set; }
    public VarianceReasonCode? VarianceReasonCode { get; private set; }
    public Guid? ReconciledByUserId { get; private set; }
    public DateTimeOffset? ReconciledAtUtc { get; private set; }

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

    public void BeginCount(
        Guid ownerUserId,
        int liveOnHand,
        int liveReserved,
        byte[] liveRowVersion,
        DateTimeOffset nowUtc,
        TimeSpan leaseDuration)
    {
        if (ownerUserId == Guid.Empty) throw new ArgumentException("OwnerUserId is required.", nameof(ownerUserId));
        if (LineStatus == StockCountLineStatus.ApprovedApplied)
        {
            throw new InvalidOperationException("Cannot recount a line whose adjustment was already applied.");
        }

        if (HasActiveLease && LeaseExpiresAtUtc.HasValue && LeaseExpiresAtUtc.Value > nowUtc && LeaseOwnerUserId != ownerUserId)
        {
            throw new InventoryCountLockActiveException(StoreId, ProductId, VariantId, LeaseExpiresAtUtc.Value);
        }

        var utc = nowUtc.ToUniversalTime();
        ObservedOnHand = liveOnHand;
        ObservedReserved = liveReserved;
        ObservedRowVersion = liveRowVersion.ToArray();
        CountObservedAtUtc = utc;
        HasActiveLease = true;
        LeaseOwnerUserId = ownerUserId;
        LeaseAcquiredAtUtc = utc;
        LeaseExpiresAtUtc = utc.Add(leaseDuration);
    }

    public void RenewLease(Guid actorUserId, DateTimeOffset nowUtc, TimeSpan leaseDuration)
    {
        if (!HasActiveLease || !LeaseExpiresAtUtc.HasValue || LeaseExpiresAtUtc.Value <= nowUtc)
        {
            throw new InvalidOperationException("Count lease has expired or is not active. Begin a new physical count.");
        }

        if (LeaseOwnerUserId != actorUserId)
        {
            throw new InvalidOperationException("Only the lease owner can renew this physical count lock.");
        }

        LeaseExpiresAtUtc = nowUtc.ToUniversalTime().Add(leaseDuration);
    }

    public void ReleaseLease()
    {
        HasActiveLease = false;
        LeaseOwnerUserId = null;
        LeaseAcquiredAtUtc = null;
        LeaseExpiresAtUtc = null;
    }

    public void SubmitObservedCount(
        Guid actorUserId,
        int countedOnHand,
        byte[] liveRowVersion,
        VarianceReasonCode? reasonCode,
        string? note,
        DateTimeOffset nowUtc)
    {
        if (countedOnHand < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(countedOnHand), "Counted physical quantity cannot be negative.");
        }

        if (!HasActiveLease || !LeaseExpiresAtUtc.HasValue || !ObservedOnHand.HasValue || ObservedRowVersion is null)
        {
            throw new InvalidOperationException("An active physical count observation is required before submitting.");
        }

        if (LeaseExpiresAtUtc.Value <= nowUtc)
        {
            ReleaseLease();
            throw new InvalidOperationException("Physical count lease expired before submission. Begin a new count.");
        }

        if (LeaseOwnerUserId != actorUserId)
        {
            throw new InvalidOperationException("Only the user who began this physical count can submit it.");
        }

        if (!ObservedRowVersion.SequenceEqual(liveRowVersion))
        {
            ReleaseLease();
            throw new InvalidOperationException("Inventory changed during physical observation. Begin a new count.");
        }

        var variance = countedOnHand - ObservedOnHand.Value;
        if (variance != 0 && (!reasonCode.HasValue || reasonCode.Value == Inventory.VarianceReasonCode.None))
        {
            throw new InvalidOperationException("A variance reason code is required when counted quantity differs from observed book quantity.");
        }

        CountedOnHand = countedOnHand;
        VarianceAtCount = variance;
        VarianceReasonCode = variance == 0 ? Inventory.VarianceReasonCode.None : reasonCode;
        if (!string.IsNullOrWhiteSpace(note))
        {
            DecisionNote = note.Trim();
        }
        LineStatus = StockCountLineStatus.Counted;
        ReleaseLease();
    }

    public void RecordCount(int countedOnHand)
    {
        if (countedOnHand < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(countedOnHand), "Counted physical quantity cannot be negative.");
        }

        CountedOnHand = countedOnHand;
        VarianceAtCount = countedOnHand - (ObservedOnHand ?? SnapshotOnHand);
        LineStatus = StockCountLineStatus.Counted;
    }

    public void MarkApprovedApplied(
        int liveOnHand,
        int appliedDelta,
        Guid? adjustmentId,
        string? note,
        Guid? reconciledByUserId = null,
        DateTimeOffset? reconciledAtUtc = null)
    {
        if (LineStatus == StockCountLineStatus.ApprovedApplied)
        {
            throw new InvalidOperationException("Adjustment has already been applied for this stock count line.");
        }

        LiveOnHandAtReconciliation = liveOnHand;
        AppliedAdjustmentDelta = appliedDelta;
        InventoryAdjustmentId = adjustmentId;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? DecisionNote : note.Trim();
        ReconciledByUserId = reconciledByUserId;
        ReconciledAtUtc = reconciledAtUtc?.ToUniversalTime();
        LineStatus = StockCountLineStatus.ApprovedApplied;
        ReleaseLease();
    }

    public void MarkRejected(string? note, Guid? reconciledByUserId = null, DateTimeOffset? reconciledAtUtc = null)
    {
        if (LineStatus == StockCountLineStatus.ApprovedApplied)
        {
            throw new InvalidOperationException("Cannot reject a line whose adjustment was already applied.");
        }

        if (string.IsNullOrWhiteSpace(note))
        {
            throw new InvalidOperationException("A rejection reason is required when rejecting a stock count line.");
        }

        DecisionNote = note.Trim();
        ReconciledByUserId = reconciledByUserId;
        ReconciledAtUtc = reconciledAtUtc?.ToUniversalTime();
        LineStatus = StockCountLineStatus.Rejected;
        ReleaseLease();
    }
}
