namespace RetailFlow.Domain.Orders;

/// <summary>
/// Transient Checkout Idempotency record per ADR-005 and ADR-014,
/// separating short Processing Lease (LeaseExpiresAtUtc + ClaimToken) from 24h non-completed
/// Idempotency Retention (ExpiresAtUtc). Completed orders carry permanent identity on Order.
/// </summary>
public sealed class CheckoutRequest
{
    public static readonly TimeSpan DefaultLeaseDuration = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan DefaultRetentionDuration = TimeSpan.FromHours(24);
    public static readonly TimeSpan LeaseRecoveryRetentionGrace = TimeSpan.FromMinutes(5);

    private CheckoutRequest()
    {
        IdempotencyKey = string.Empty;
        RequestHash = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string IdempotencyKey { get; private set; }
    public string RequestHash { get; private set; }
    public CheckoutRequestStatus Status { get; private set; }
    public Guid ClaimToken { get; private set; }
    public Guid? OrderId { get; private set; }
    public int? ResponseStatusCode { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset LastAttemptAtUtc { get; private set; }
    public DateTimeOffset LeaseExpiresAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public static CheckoutRequest Claim(
        Guid id,
        Guid storeId,
        Guid customerId,
        string idempotencyKey,
        string requestHash,
        DateTimeOffset createdAtUtc,
        Guid? claimToken = null)
    {
        if (id == Guid.Empty) throw new ArgumentException("CheckoutRequest id cannot be empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        if (customerId == Guid.Empty) throw new ArgumentException("CustomerId cannot be empty.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
        {
            throw new ArgumentException("IdempotencyKey must be 1..128 characters.", nameof(idempotencyKey));
        }

        if (string.IsNullOrWhiteSpace(requestHash) || requestHash.Length != 64)
        {
            throw new ArgumentException("RequestHash must be a 64-character SHA-256 hex string.", nameof(requestHash));
        }

        return new CheckoutRequest
        {
            Id = id,
            StoreId = storeId,
            CustomerId = customerId,
            IdempotencyKey = idempotencyKey.Trim(),
            RequestHash = requestHash,
            Status = CheckoutRequestStatus.InProgress,
            ClaimToken = claimToken ?? Guid.NewGuid(),
            CreatedAtUtc = createdAtUtc,
            LastAttemptAtUtc = createdAtUtc,
            LeaseExpiresAtUtc = createdAtUtc.Add(DefaultLeaseDuration),
            ExpiresAtUtc = createdAtUtc.Add(DefaultRetentionDuration)
        };
    }

    public void MarkCompleted(Guid orderId, int responseStatusCode, DateTimeOffset? completedAtUtc = null)
    {
        OrderId = orderId;
        ResponseStatusCode = responseStatusCode;
        Status = CheckoutRequestStatus.Completed;
        CompletedAtUtc = completedAtUtc ?? DateTimeOffset.UtcNow;
    }

    public void MarkFailed(int responseStatusCode)
    {
        ResponseStatusCode = responseStatusCode;
        Status = CheckoutRequestStatus.Failed;
    }
}
