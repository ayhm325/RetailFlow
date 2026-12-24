namespace RetailFlow.Domain.Identity;

public enum AppRole
{
    Customer = 1,
    MerchantOwner = 2,
    PlatformAdmin = 3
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
        DateTimeOffset? absoluteExpiresAtUtc = null)
    {
        return new SessionTicket
        {
            Key = key,
            UserId = userId,
            StoreId = storeId,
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
