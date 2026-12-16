namespace RetailFlow.Domain.Finance;

public enum CodLedgerEntryType : byte
{
    Collection = 1,
    Adjustment = 2,
    Reversal = 3
}

public enum CashSessionStatus : byte
{
    Open = 1,
    Closed = 2,
    ClosedWithVariance = 3
}

/// <summary>
/// Immutable append-only COD collection & adjustment ledger entry (FIN-004).
/// </summary>
public sealed class CodCollectionLedgerEntry
{
    public const int MaxCurrencyLength = 8;
    public const int MaxReferenceLength = 80;
    public const int MaxReasonLength = 500;
    public const int MaxIdempotencyKeyLength = 100;

    private CodCollectionLedgerEntry()
    {
        CurrencyCode = string.Empty;
        CollectionReference = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid OrderId { get; private set; }
    public CodLedgerEntryType EntryType { get; private set; }
    public decimal ExpectedAmount { get; private set; }
    public decimal CollectedAmount { get; private set; }
    public string CurrencyCode { get; private set; }
    public string CollectionReference { get; private set; }
    public Guid? ParentEntryId { get; private set; }
    public Guid? CashSessionId { get; private set; }
    public Guid ActorUserId { get; private set; }
    public string? Reason { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    public static CodCollectionLedgerEntry CreateCollection(
        Guid id,
        Guid storeId,
        Guid orderId,
        decimal expectedAmount,
        decimal collectedAmount,
        string currencyCode,
        string collectionReference,
        Guid actorUserId,
        DateTimeOffset occurredAtUtc,
        string? idempotencyKey = null)
    {
        ValidateCommon(id, storeId, orderId, currencyCode, collectionReference, actorUserId);
        if (expectedAmount < 0m) throw new ArgumentOutOfRangeException(nameof(expectedAmount));
        if (collectedAmount <= 0m) throw new ArgumentOutOfRangeException(nameof(collectedAmount));

        return new CodCollectionLedgerEntry
        {
            Id = id,
            StoreId = storeId,
            OrderId = orderId,
            EntryType = CodLedgerEntryType.Collection,
            ExpectedAmount = expectedAmount,
            CollectedAmount = collectedAmount,
            CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            CollectionReference = collectionReference.Trim(),
            ActorUserId = actorUserId,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            OccurredAtUtc = occurredAtUtc.ToUniversalTime()
        };
    }

    public static CodCollectionLedgerEntry CreateCorrection(
        Guid id,
        Guid storeId,
        Guid orderId,
        Guid? parentEntryId,
        CodLedgerEntryType entryType,
        decimal amountDelta,
        string currencyCode,
        string collectionReference,
        Guid actorUserId,
        string reason,
        DateTimeOffset occurredAtUtc,
        string? idempotencyKey = null)
    {
        if (entryType is not (CodLedgerEntryType.Adjustment or CodLedgerEntryType.Reversal))
        {
            throw new ArgumentOutOfRangeException(nameof(entryType), "Correction entry must be Adjustment or Reversal.");
        }

        ValidateCommon(id, storeId, orderId, currencyCode, collectionReference, actorUserId);
        if (amountDelta == 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amountDelta), "Correction amount must be non-zero.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmedReason = reason.Trim();
        if (trimmedReason.Length > MaxReasonLength)
        {
            throw new ArgumentException($"Reason must not exceed {MaxReasonLength} characters.", nameof(reason));
        }

        return new CodCollectionLedgerEntry
        {
            Id = id,
            StoreId = storeId,
            OrderId = orderId,
            ParentEntryId = parentEntryId,
            EntryType = entryType,
            ExpectedAmount = 0m,
            CollectedAmount = amountDelta,
            CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            CollectionReference = collectionReference.Trim(),
            ActorUserId = actorUserId,
            Reason = trimmedReason,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            OccurredAtUtc = occurredAtUtc.ToUniversalTime()
        };
    }

    public void AttachToSession(Guid cashSessionId)
    {
        if (cashSessionId == Guid.Empty) throw new ArgumentException("CashSessionId is required.", nameof(cashSessionId));
        if (CashSessionId.HasValue && CashSessionId.Value != cashSessionId)
        {
            throw new InvalidOperationException("Ledger entry is already attached to a different cash session.");
        }

        CashSessionId = cashSessionId;
    }

    private static void ValidateCommon(
        Guid id,
        Guid storeId,
        Guid orderId,
        string currencyCode,
        string collectionReference,
        Guid actorUserId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id must be non-empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId must be non-empty.", nameof(storeId));
        if (orderId == Guid.Empty) throw new ArgumentException("OrderId must be non-empty.", nameof(orderId));
        if (actorUserId == Guid.Empty) throw new ArgumentException("ActorUserId must be non-empty.", nameof(actorUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionReference);
    }
}

/// <summary>
/// Cash session / carrier remittance day-close reconciliation (FIN-005).
/// </summary>
public sealed class CashReconciliationSession
{
    public const int MaxReferenceLength = 60;
    public const int MaxVarianceReasonLength = 500;

    private CashReconciliationSession()
    {
        SessionReference = string.Empty;
        CurrencyCode = string.Empty;
        RowVersion = [];
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public string SessionReference { get; private set; }
    public CashSessionStatus Status { get; private set; }
    public string CurrencyCode { get; private set; }
    public decimal ExpectedAmount { get; private set; }
    public decimal CountedRemittedAmount { get; private set; }
    public decimal VarianceAmount { get; private set; }
    public string? VarianceReason { get; private set; }
    public Guid OpenedByUserId { get; private set; }
    public DateTimeOffset OpenedAtUtc { get; private set; }
    public Guid? ClosedByUserId { get; private set; }
    public DateTimeOffset? ClosedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; }

    public static CashReconciliationSession Open(
        Guid id,
        Guid storeId,
        string sessionReference,
        string currencyCode,
        decimal expectedAmount,
        Guid openedByUserId,
        DateTimeOffset openedAtUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id must be non-empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId must be non-empty.", nameof(storeId));
        if (openedByUserId == Guid.Empty) throw new ArgumentException("OpenedByUserId must be non-empty.", nameof(openedByUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);

        return new CashReconciliationSession
        {
            Id = id,
            StoreId = storeId,
            SessionReference = sessionReference.Trim(),
            Status = CashSessionStatus.Open,
            CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            ExpectedAmount = expectedAmount,
            CountedRemittedAmount = 0m,
            VarianceAmount = 0m,
            OpenedByUserId = openedByUserId,
            OpenedAtUtc = openedAtUtc.ToUniversalTime()
        };
    }

    public void Close(
        decimal countedRemittedAmount,
        string? varianceReason,
        Guid closedByUserId,
        DateTimeOffset closedAtUtc)
    {
        if (Status != CashSessionStatus.Open)
        {
            throw new InvalidOperationException($"Cannot close session in status '{Status}'.");
        }

        if (countedRemittedAmount < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(countedRemittedAmount), "Counted/remitted amount cannot be negative.");
        }

        if (closedByUserId == Guid.Empty)
        {
            throw new ArgumentException("ClosedByUserId is required.", nameof(closedByUserId));
        }

        var variance = countedRemittedAmount - ExpectedAmount;
        string? normalizedReason = null;
        if (variance != 0m)
        {
            if (string.IsNullOrWhiteSpace(varianceReason))
            {
                throw new InvalidOperationException("VarianceReason is required when closing a session with non-zero variance.");
            }

            normalizedReason = varianceReason.Trim();
            if (normalizedReason.Length > MaxVarianceReasonLength)
            {
                throw new ArgumentException($"VarianceReason must not exceed {MaxVarianceReasonLength} characters.", nameof(varianceReason));
            }
        }
        else if (!string.IsNullOrWhiteSpace(varianceReason))
        {
            normalizedReason = varianceReason.Trim();
        }

        CountedRemittedAmount = countedRemittedAmount;
        VarianceAmount = variance;
        VarianceReason = normalizedReason;
        Status = variance == 0m ? CashSessionStatus.Closed : CashSessionStatus.ClosedWithVariance;
        ClosedByUserId = closedByUserId;
        ClosedAtUtc = closedAtUtc.ToUniversalTime();
    }
}
