namespace RetailFlow.Domain.Identity;

public enum MerchantInvitationStatus : byte
{
    Pending = 1,
    Accepted = 2,
    Expired = 3,
    Revoked = 4
}

public sealed class MerchantInvitation
{
    private MerchantInvitation()
    {
        IntendedEmail = string.Empty;
        NormalizedEmail = string.Empty;
        TokenHash = [];
    }

    public Guid Id { get; private set; }

    public Guid? StoreId { get; private set; }

    public MerchantInvitationScope? InvitationScope { get; private set; }

    public Guid? TargetMerchantAccountId { get; private set; }

    public MerchantAccountMembershipRole? MerchantAccountRole { get; private set; }

    public StoreMembershipRole? StoreMembershipRole { get; private set; }

    public string IntendedEmail { get; private set; }

    public string NormalizedEmail { get; private set; }

    public AppRole Role { get; private set; }

    public Guid InvitedByUserId { get; private set; }

    public MerchantInvitationStatus Status { get; private set; }

    public byte[] TokenHash { get; private set; }

    public string? ProtectedDeliveryToken { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? AcceptedAtUtc { get; private set; }

    public Guid? AcceptedUserId { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static MerchantInvitation Create(
        Guid id,
        Guid storeId,
        string intendedEmail,
        Guid invitedByUserId,
        byte[] tokenHash,
        string? protectedDeliveryToken,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Invitation id cannot be empty.", nameof(id));
        }

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        }

        if (invitedByUserId == Guid.Empty)
        {
            throw new ArgumentException("InvitedByUserId cannot be empty.", nameof(invitedByUserId));
        }

        if (string.IsNullOrWhiteSpace(intendedEmail))
        {
            throw new ArgumentException("IntendedEmail is required.", nameof(intendedEmail));
        }

        var trimmedEmail = intendedEmail.Trim();
        if (trimmedEmail.Length > 256)
        {
            throw new ArgumentException("IntendedEmail cannot exceed 256 characters.", nameof(intendedEmail));
        }

        ArgumentNullException.ThrowIfNull(tokenHash);
        if (tokenHash.Length != 32)
        {
            throw new ArgumentException("TokenHash must be exactly 32 bytes.", nameof(tokenHash));
        }

        var createdUtc = createdAtUtc.ToUniversalTime();
        var expiresUtc = expiresAtUtc.ToUniversalTime();
        if (expiresUtc <= createdUtc)
        {
            throw new ArgumentException("ExpiresAtUtc must be after CreatedAtUtc.", nameof(expiresAtUtc));
        }

        return new MerchantInvitation
        {
            Id = id,
            StoreId = storeId,
            IntendedEmail = trimmedEmail,
            NormalizedEmail = trimmedEmail.ToUpperInvariant(),
            Role = AppRole.MerchantOwner,
            InvitedByUserId = invitedByUserId,
            Status = MerchantInvitationStatus.Pending,
            TokenHash = [.. tokenHash],
            ProtectedDeliveryToken = protectedDeliveryToken,
            CreatedAtUtc = createdUtc,
            ExpiresAtUtc = expiresUtc
        };
    }

    public void RefreshForResend(
        byte[] newTokenHash,
        string? protectedDeliveryToken,
        DateTimeOffset nowUtc,
        DateTimeOffset newExpiresAtUtc)
    {
        if (Status != MerchantInvitationStatus.Pending)
        {
            throw new InvalidOperationException(
                $"Cannot resend invitation in status '{Status}'.");
        }

        ArgumentNullException.ThrowIfNull(newTokenHash);
        if (newTokenHash.Length != 32)
        {
            throw new ArgumentException("TokenHash must be exactly 32 bytes.", nameof(newTokenHash));
        }

        var utc = nowUtc.ToUniversalTime();
        var expiresUtc = newExpiresAtUtc.ToUniversalTime();
        if (expiresUtc <= utc)
        {
            throw new ArgumentException("ExpiresAtUtc must be in the future.", nameof(newExpiresAtUtc));
        }

        TokenHash = [.. newTokenHash];
        ProtectedDeliveryToken = protectedDeliveryToken;
        ExpiresAtUtc = expiresUtc;
    }

    public void Accept(Guid acceptedUserId, DateTimeOffset nowUtc)
    {
        if (acceptedUserId == Guid.Empty)
        {
            throw new ArgumentException("AcceptedUserId cannot be empty.", nameof(acceptedUserId));
        }

        if (Status != MerchantInvitationStatus.Pending)
        {
            throw new InvalidOperationException(
                $"Cannot accept invitation in status '{Status}'.");
        }

        var utc = nowUtc.ToUniversalTime();
        if (utc >= ExpiresAtUtc)
        {
            throw new InvalidOperationException("Cannot accept an expired invitation.");
        }

        Status = MerchantInvitationStatus.Accepted;
        AcceptedAtUtc = utc;
        AcceptedUserId = acceptedUserId;
        ProtectedDeliveryToken = null;
    }

    public void MarkExpired()
    {
        if (Status != MerchantInvitationStatus.Pending)
        {
            return;
        }

        Status = MerchantInvitationStatus.Expired;
        ProtectedDeliveryToken = null;
    }

    public void Revoke(DateTimeOffset nowUtc)
    {
        if (Status != MerchantInvitationStatus.Pending)
        {
            throw new InvalidOperationException(
                $"Cannot revoke invitation in status '{Status}'.");
        }

        Status = MerchantInvitationStatus.Revoked;
        RevokedAtUtc = nowUtc.ToUniversalTime();
        ProtectedDeliveryToken = null;
    }

    public void ClearDeliveryToken()
    {
        ProtectedDeliveryToken = null;
    }
}
