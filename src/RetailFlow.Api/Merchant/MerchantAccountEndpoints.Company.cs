using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantAccountEndpoints
{
    public sealed record RenameCompanyHttpRequest(string Name);

    public sealed record CreateCompanyStoreHttpRequest(
        string Name,
        string Slug,
        StoreType StoreType,
        string? CurrencyCode = null,
        string? TimeZoneId = null,
        bool DeliveryEnabled = true,
        bool PickupEnabled = false);

    public sealed record AppointStoreManagerHttpRequest(
        Guid TargetMerchantAccountMembershipId,
        Guid? ExpectedPreviousStoreMembershipId = null,
        string? Reason = null);

    public sealed record CompanyActiveManagerDto(
        Guid StoreMembershipId,
        Guid MerchantAccountMembershipId,
        Guid UserId,
        string DisplayName,
        string Email);

    public sealed record CompanyOverviewStoreDto(
        Guid Id,
        Guid MerchantAccountId,
        string Name,
        string Slug,
        StoreType StoreType,
        StoreStatus Status,
        DateTimeOffset CreatedAtUtc,
        CompanyActiveManagerDto? ActiveManager);

    public sealed record CompanyOverviewMemberDto(
        Guid MerchantAccountMembershipId,
        Guid UserId,
        string DisplayName,
        string Email,
        MerchantAccountMembershipRole Role,
        MembershipStatus Status);

    public sealed record CompanyOverviewDto(
        CompanyAccountDto Account,
        IReadOnlyList<CompanyOverviewStoreDto> Stores,
        IReadOnlyList<CompanyOverviewMemberDto> Members);

    private static void MapCompanyManagementEndpoints(RouteGroupBuilder group)
    {
        // Load persisted company overview (account details, child stores with active StoreManager, and active members).
        group.MapGet("/overview", async Task<IResult> (
            Guid merchantAccountId,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            RetailFlowDbContext db,
            CancellationToken ct) =>
        {
            if (!await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Owner))
            {
                return TypedResults.Forbid();
            }

            var account = await db.MerchantAccounts
                .AsNoTracking()
                .Where(a => a.Id == merchantAccountId)
                .Select(a => new CompanyAccountDto(a.Id, a.Name, a.Status, a.FoundingOwnerMembershipId))
                .SingleOrDefaultAsync(ct);

            if (account is null)
            {
                return MapCompanyError("NotFound", "Merchant account was not found.");
            }

            var activeManagers = await (
                from sm in db.StoreMemberships.AsNoTracking()
                join mam in db.MerchantAccountMemberships.AsNoTracking() on sm.MerchantAccountMembershipId equals mam.Id
                join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                where sm.MerchantAccountId == merchantAccountId
                      && sm.Role == StoreMembershipRole.StoreManager
                      && sm.Status == MembershipStatus.Active
                      && mam.Status == MembershipStatus.Active
                      && u.IsActive
                select new
                {
                    sm.StoreId,
                    Manager = new CompanyActiveManagerDto(
                        sm.Id,
                        sm.MerchantAccountMembershipId,
                        u.Id,
                        u.DisplayName,
                        u.Email ?? string.Empty)
                })
                .ToListAsync(ct);

            var managerByStore = activeManagers
                .GroupBy(x => x.StoreId)
                .ToDictionary(g => g.Key, g => g.First().Manager);

            var rawStores = await db.Stores
                .AsNoTracking()
                .Where(s => s.MerchantAccountId == merchantAccountId)
                .OrderByDescending(s => s.CreatedAtUtc)
                .ThenBy(s => s.Id)
                .Select(s => new
                {
                    s.Id,
                    s.MerchantAccountId,
                    s.Name,
                    s.Slug,
                    s.StoreType,
                    s.Status,
                    s.CreatedAtUtc
                })
                .ToListAsync(ct);

            var stores = rawStores
                .Select(s => new CompanyOverviewStoreDto(
                    s.Id,
                    s.MerchantAccountId,
                    s.Name,
                    s.Slug,
                    s.StoreType,
                    s.Status,
                    s.CreatedAtUtc,
                    managerByStore.TryGetValue(s.Id, out var mgr) ? mgr : null))
                .ToList();

            var members = await (
                from mam in db.MerchantAccountMemberships.AsNoTracking()
                join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                where mam.MerchantAccountId == merchantAccountId
                      && mam.Status == MembershipStatus.Active
                      && u.IsActive
                orderby u.DisplayName, u.Email
                select new CompanyOverviewMemberDto(
                    mam.Id,
                    u.Id,
                    u.DisplayName,
                    u.Email ?? string.Empty,
                    mam.Role,
                    mam.Status))
                .ToListAsync(ct);

            return TypedResults.Ok(new CompanyOverviewDto(account, stores, members));
        });

        // Rename company (Founding Owner only; enforced both at service boundary and canonical locks).
        group.MapPatch("/", async Task<IResult> (
            Guid merchantAccountId,
            RenameCompanyHttpRequest request,
            ICompanyManagementService companyService,
            CancellationToken ct) =>
        {
            var result = await companyService.RenameAccountAsync(merchantAccountId, request.Name, ct);
            return result.Succeeded
                ? TypedResults.Ok(result.Value)
                : MapCompanyError(result.ErrorCode, result.ErrorMessage);
        });

        // Create a new Store under the company (starts in PendingApproval awaiting PlatformAdmin approval).
        group.MapPost("/stores", async Task<IResult> (
            Guid merchantAccountId,
            CreateCompanyStoreHttpRequest request,
            ICompanyManagementService companyService,
            CancellationToken ct) =>
        {
            var result = await companyService.CreatePendingStoreAsync(
                merchantAccountId,
                new CreateCompanyStoreCommand(
                    request.Name,
                    request.Slug,
                    request.StoreType,
                    request.CurrencyCode ?? "JOD",
                    request.TimeZoneId ?? "Asia/Amman",
                    request.DeliveryEnabled,
                    request.PickupEnabled),
                ct);

            return result.Succeeded
                ? TypedResults.Created($"/api/merchant-accounts/{merchantAccountId}/stores/{result.Value!.Id}", result.Value)
                : MapCompanyError(result.ErrorCode, result.ErrorMessage);
        });

        // Appoint or replace the single active StoreManager for a Store belonging to the company.
        group.MapPost("/stores/{storeId:guid}/store-manager", async Task<IResult> (
            Guid merchantAccountId,
            Guid storeId,
            AppointStoreManagerHttpRequest request,
            ICompanyManagementService companyService,
            CancellationToken ct) =>
        {
            var result = await companyService.AppointOrReplaceStoreManagerAsync(
                merchantAccountId,
                storeId,
                request.TargetMerchantAccountMembershipId,
                request.ExpectedPreviousStoreMembershipId,
                request.Reason?.Trim() ?? "AppointedByFoundingOwner",
                ct);

            return result.Succeeded
                ? TypedResults.Ok(result.Value)
                : MapCompanyError(result.ErrorCode, result.ErrorMessage);
        });

        // F01B-09 (2026-12-30 Owner Decision): Founding Owner -> StoreManager store-scoped invitations.
        group.MapPost("/stores/{storeId:guid}/manager-invitations", async Task<IResult> (
            Guid merchantAccountId,
            Guid storeId,
            InviteStoreManagerHttpRequest request,
            ClaimsPrincipal user,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var result = await invitationService.CreateAsync(
                merchantAccountId,
                actorId,
                new CreateMerchantAccountInvitationRequest(
                    Email: request.Email,
                    Scope: MerchantInvitationScope.Store,
                    MerchantAccountRole: MerchantAccountMembershipRole.Member,
                    StoreId: storeId,
                    StoreMembershipRole: StoreMembershipRole.StoreManager),
                ct);

            return result.Succeeded
                ? TypedResults.Created(
                    $"/api/merchant-accounts/{merchantAccountId}/stores/{storeId}/manager-invitations/{result.Value!.Invitation.Id}",
                    result.Value.Invitation)
                : MapCompanyError(result.ErrorCode, result.ErrorMessage);
        });

        group.MapPost("/stores/{storeId:guid}/manager-invitations/{invitationId:guid}/resend", async Task<IResult> (
            Guid merchantAccountId,
            Guid storeId,
            Guid invitationId,
            ClaimsPrincipal user,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var result = await invitationService.ResendAsync(merchantAccountId, invitationId, actorId, ct);
            return result.Succeeded
                ? TypedResults.Ok(result.Value!.Invitation)
                : MapCompanyError(result.ErrorCode, result.ErrorMessage);
        });

        group.MapPost("/stores/{storeId:guid}/manager-invitations/{invitationId:guid}/revoke", async Task<IResult> (
            Guid merchantAccountId,
            Guid storeId,
            Guid invitationId,
            ClaimsPrincipal user,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var result = await invitationService.RevokeAsync(merchantAccountId, invitationId, actorId, ct);
            return result.Succeeded
                ? TypedResults.NoContent()
                : MapCompanyError(result.ErrorCode, result.ErrorMessage);
        });
    }

    public sealed record InviteStoreManagerHttpRequest(string Email);

    private static IResult MapCompanyError(string? errorCode, string? errorMessage) => errorCode switch
    {
        "NotFound" or "StoreNotFound" or "ParentMembershipNotFound" => TypedResults.Problem(
            title: "Resource not found",
            detail: errorMessage,
            statusCode: StatusCodes.Status404NotFound,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode }),
        "Forbidden" => TypedResults.Forbid(),
        "InvalidArgument" or "InvalidCurrency" => TypedResults.Problem(
            title: "Invalid request",
            detail: errorMessage,
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode }),
        _ => TypedResults.Problem(
            title: "Company management operation failed",
            detail: errorMessage,
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode ?? "Conflict" })
    };
}
