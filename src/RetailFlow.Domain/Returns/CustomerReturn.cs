namespace RetailFlow.Domain.Returns;

public enum ReturnRequestStatus : byte
{
    Requested = 1,
    Approved = 2,
    Rejected = 3,
    Received = 4,
    Inspected = 5,
    Completed = 6
}

public enum ReturnItemDisposition : byte
{
    PendingInspection = 0,
    Restockable = 1,
    Damaged = 2,
    Unsellable = 3,
    Quarantined = 4
}

public enum ReturnRefundStatus : byte
{
    Requested = 1,
    Approved = 2,
    PendingManualCod = 3,
    Completed = 4,
    BlockedNoProvider = 5,
    Failed = 6
}

public sealed class CustomerReturn
{
    public const int MaxReturnNumberLength = 40;
    public const int MaxReasonLength = 500;
    public const int MaxIdempotencyKeyLength = 128;

    private readonly List<CustomerReturnItem> _items = [];

    private CustomerReturn()
    {
        ReturnNumber = string.Empty;
        CurrencyCode = string.Empty;
        Reason = string.Empty;
        RowVersion = [];
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string ReturnNumber { get; private set; }
    public ReturnRequestStatus Status { get; private set; }
    public string Reason { get; private set; }
    public string? RejectionReason { get; private set; }
    public string CurrencyCode { get; private set; }
    public decimal EligibleRefundAmount { get; private set; }
    public ReturnRefundStatus RefundStatus { get; private set; }
    public string? RefundReference { get; private set; }
    public string? RefundIdempotencyKey { get; private set; }
    public string? CreateIdempotencyKey { get; private set; }
    public string? CreateRequestHash { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; }

    public IReadOnlyCollection<CustomerReturnItem> Items => _items.AsReadOnly();

    public static CustomerReturn CreateRequest(
        Guid id,
        Guid storeId,
        Guid orderId,
        Guid customerId,
        string returnNumber,
        string reason,
        string currencyCode,
        IEnumerable<CustomerReturnItem> items,
        DateTimeOffset nowUtc,
        string? createIdempotencyKey = null,
        string? createRequestHash = null)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id is required.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId is required.", nameof(storeId));
        if (orderId == Guid.Empty) throw new ArgumentException("OrderId is required.", nameof(orderId));
        if (customerId == Guid.Empty) throw new ArgumentException("CustomerId is required.", nameof(customerId));
        ArgumentException.ThrowIfNullOrWhiteSpace(returnNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);

        var itemList = items?.ToList() ?? [];
        if (itemList.Count == 0)
        {
            throw new InvalidOperationException("At least one return item is required.");
        }

        string? normalizedCreateKey = null;
        if (createIdempotencyKey is not null)
        {
            normalizedCreateKey = createIdempotencyKey.Trim();
            if (normalizedCreateKey.Length == 0 || normalizedCreateKey.Length > MaxIdempotencyKeyLength)
            {
                throw new ArgumentException($"Create idempotency key must be between 1 and {MaxIdempotencyKeyLength} characters.", nameof(createIdempotencyKey));
            }
        }

        var utc = nowUtc.ToUniversalTime();
        var entity = new CustomerReturn
        {
            Id = id,
            StoreId = storeId,
            OrderId = orderId,
            CustomerId = customerId,
            ReturnNumber = returnNumber.Trim(),
            Status = ReturnRequestStatus.Requested,
            Reason = reason.Trim(),
            CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            EligibleRefundAmount = itemList.Sum(i => i.UnitPrice * i.Quantity),
            RefundStatus = ReturnRefundStatus.Requested,
            CreateIdempotencyKey = normalizedCreateKey,
            CreateRequestHash = createRequestHash,
            CreatedAtUtc = utc,
            UpdatedAtUtc = utc
        };

        entity._items.AddRange(itemList);
        return entity;
    }

    public void Approve(DateTimeOffset nowUtc)
    {
        if (Status != ReturnRequestStatus.Requested)
        {
            throw new InvalidOperationException($"Cannot approve return in status '{Status}'.");
        }
        Status = ReturnRequestStatus.Approved;
        RefundStatus = ReturnRefundStatus.Approved;
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public void Reject(string rejectionReason, DateTimeOffset nowUtc)
    {
        if (Status != ReturnRequestStatus.Requested)
        {
            throw new InvalidOperationException($"Cannot reject return in status '{Status}'.");
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(rejectionReason);
        Status = ReturnRequestStatus.Rejected;
        RejectionReason = rejectionReason.Trim();
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public void MarkReceived(DateTimeOffset nowUtc)
    {
        if (Status != ReturnRequestStatus.Approved)
        {
            throw new InvalidOperationException($"Cannot mark received when status is '{Status}'.");
        }
        Status = ReturnRequestStatus.Received;
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public void RecordInspection(IReadOnlyDictionary<Guid, ReturnItemDisposition> dispositions, DateTimeOffset nowUtc)
    {
        if (Status != ReturnRequestStatus.Received)
        {
            throw new InvalidOperationException($"Cannot inspect return in status '{Status}'.");
        }

        foreach (var item in _items)
        {
            if (!dispositions.TryGetValue(item.Id, out var disp) || disp == ReturnItemDisposition.PendingInspection)
            {
                throw new InvalidOperationException($"Disposition must be specified for return item '{item.Id}'.");
            }
            item.SetDisposition(disp);
        }

        Status = ReturnRequestStatus.Inspected;
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public void RecordManualCodRefund(string refundReference, string idempotencyKey, DateTimeOffset nowUtc)
    {
        if (Status is not (ReturnRequestStatus.Inspected or ReturnRequestStatus.Completed))
        {
            throw new InvalidOperationException($"Refund execution requires inspected return (current: '{Status}').");
        }

        if (RefundStatus == ReturnRefundStatus.Completed)
        {
            if (string.Equals(RefundIdempotencyKey, idempotencyKey, StringComparison.Ordinal))
            {
                return;
            }
            throw new InvalidOperationException("Refund has already been completed for this return.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(refundReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);

        RefundStatus = ReturnRefundStatus.Completed;
        RefundReference = refundReference.Trim();
        RefundIdempotencyKey = idempotencyKey.Trim();
        Status = ReturnRequestStatus.Completed;
        CompletedAtUtc = nowUtc.ToUniversalTime();
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public void CompleteWithoutRefund(DateTimeOffset nowUtc)
    {
        if (Status != ReturnRequestStatus.Inspected)
        {
            throw new InvalidOperationException($"Cannot complete return in status '{Status}'.");
        }

        Status = ReturnRequestStatus.Completed;
        CompletedAtUtc = nowUtc.ToUniversalTime();
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }
}

public sealed class CustomerReturnItem
{
    private CustomerReturnItem()
    {
        ProductName = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid CustomerReturnId { get; private set; }
    public Guid OrderItemId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }
    public Guid? RestockedVariantId { get; private set; }
    public string ProductName { get; private set; }
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public ReturnItemDisposition Disposition { get; private set; }

    public static CustomerReturnItem Create(
        Guid id,
        Guid storeId,
        Guid returnId,
        Guid orderItemId,
        Guid productId,
        Guid? variantId,
        string productName,
        decimal unitPrice,
        int quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (unitPrice < 0m) throw new ArgumentOutOfRangeException(nameof(unitPrice));

        return new CustomerReturnItem
        {
            Id = id,
            StoreId = storeId,
            CustomerReturnId = returnId,
            OrderItemId = orderItemId,
            ProductId = productId,
            VariantId = variantId,
            ProductName = productName.Trim(),
            UnitPrice = unitPrice,
            Quantity = quantity,
            Disposition = ReturnItemDisposition.PendingInspection
        };
    }

    internal void SetDisposition(ReturnItemDisposition disposition)
    {
        Disposition = disposition;
    }

    public void SetRestockedVariantId(Guid? restockedVariantId)
    {
        if (restockedVariantId == Guid.Empty)
        {
            throw new ArgumentException("RestockedVariantId cannot be empty Guid.", nameof(restockedVariantId));
        }

        RestockedVariantId = restockedVariantId;
    }
}
