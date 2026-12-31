namespace RetailFlow.Domain.Identity;

public enum AppRole
{
    Customer = 1,
    MerchantOwner = 2,
    PlatformAdmin = 3
}

/// <summary>
/// Five mutually exclusive identity categories (ADR-024):
/// each authenticated user belongs to exactly one category and one designated portal.
/// </summary>
public enum IdentityCategory : short
{
    Customer = 1,
    FoundingOwner = 2,
    StoreManager = 3,
    StoreStaff = 4,
    PlatformAdmin = 5
}

public static class IdentityRoleNames
{
    public const string Customer = nameof(AppRole.Customer);
    public const string MerchantOwner = nameof(AppRole.MerchantOwner);
    public const string PlatformAdmin = nameof(AppRole.PlatformAdmin);

    // Scoped Platform RBAC roles (legacy PlatformAdmin remains authorized as PlatformSuperAdmin).
    public const string PlatformSuperAdmin = nameof(PlatformSuperAdmin);
    public const string PlatformOperations = nameof(PlatformOperations);
    public const string PlatformSupport = nameof(PlatformSupport);
    public const string PlatformSecurity = nameof(PlatformSecurity);

    public static readonly IReadOnlyList<string> PlatformScopedRoles =
    [
        PlatformSuperAdmin,
        PlatformOperations,
        PlatformSupport,
        PlatformSecurity,
    ];

    public static bool IsPlatformScopedRole(string? roleName) =>
        !string.IsNullOrWhiteSpace(roleName) &&
        PlatformScopedRoles.Contains(roleName.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string FromAppRole(AppRole role) => role switch
    {
        AppRole.Customer => Customer,
        AppRole.MerchantOwner => MerchantOwner,
        AppRole.PlatformAdmin => PlatformAdmin,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unsupported role.")
    };
}

public sealed class SessionTicket
{
    private SessionTicket()
    {
        Key = string.Empty;
        Value = [];
    }

    public string Key { get; private set; }
    public Guid UserId { get; private set; }
    public Guid? StoreId { get; private set; }
    public Guid? MerchantAccountId { get; private set; }
    public byte[] Value { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset LastSeenAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset AbsoluteExpiresAtUtc { get; private set; }

    public static SessionTicket Create(
        string key,
        Guid userId,
        Guid? storeId,
        byte[] value,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset lastSeenAtUtc,
        DateTimeOffset? createdAtUtc = null,
        DateTimeOffset? absoluteExpiresAtUtc = null,
        Guid? merchantAccountId = null)
    {
        return new SessionTicket
        {
            Key = key,
            UserId = userId,
            StoreId = storeId,
            MerchantAccountId = merchantAccountId,
            Value = value,
            ExpiresAtUtc = expiresAtUtc,
            LastSeenAtUtc = lastSeenAtUtc,
            CreatedAtUtc = createdAtUtc ?? lastSeenAtUtc,
            AbsoluteExpiresAtUtc = absoluteExpiresAtUtc ?? expiresAtUtc
        };
    }

    public void Renew(byte[] value, DateTimeOffset expiresAtUtc, DateTimeOffset lastSeenAtUtc)
    {
        Value = value;
        ExpiresAtUtc = expiresAtUtc;
        LastSeenAtUtc = lastSeenAtUtc;
    }

    public void RenewWithCanonicalAbsoluteExpiration(
        byte[] value,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset lastSeenAtUtc,
        DateTimeOffset absoluteExpiresAtUtc)
    {
        Value = value;
        ExpiresAtUtc = expiresAtUtc;
        LastSeenAtUtc = lastSeenAtUtc;
        AbsoluteExpiresAtUtc = absoluteExpiresAtUtc;
    }
}
