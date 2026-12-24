using RetailFlow.Application.Stores;

namespace RetailFlow.Application.Identity;

public sealed record PlatformAdminAccountDto(
    Guid Id,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool MfaEnabled,
    DateTimeOffset CreatedAtUtc);

public sealed record UpdatePlatformAdminRolesCommand(
    IReadOnlyList<string> Roles);

public enum PlatformRoleUpdateStatus
{
    Succeeded = 0,
    NotFound = 1,
    InvalidRole = 2,
    LastSuperAdminBlocked = 3,
    NotPlatformAccount = 4
}

public interface IPlatformAccessService
{
    Task<IReadOnlyList<PlatformAdminAccountDto>> ListAdminsAsync(
        CancellationToken cancellationToken);

    Task<PlatformRoleUpdateStatus> UpdateAdminRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);
}
