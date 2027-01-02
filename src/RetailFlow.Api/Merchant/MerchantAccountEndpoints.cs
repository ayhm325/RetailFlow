using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Api.Hosting;
using RetailFlow.Api.Auth;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Merchant;

public sealed record MerchantAccountEndpointMetadata();

/// <summary>
/// Canonical Account-scoped endpoints (A-001 through A-008) for managing
/// MerchantAccount memberships, dual-role invitations, and store membership grants.
/// </summary>
public static partial class MerchantAccountEndpoints
{
    public sealed record CreateAccountInvitationHttpRequest(
        string Email,
        MerchantInvitationScope Scope,
        MerchantAccountMembershipRole MerchantAccountRole,
        string TwoFactorCode,
        Guid? StoreId = null,
        StoreMembershipRole? StoreMembershipRole = null);

    public sealed record AccountStepUpHttpRequest(string TwoFactorCode, string? Reason = null);

    public sealed record AssignStoreMembershipHttpRequest(
        Guid MerchantAccountMembershipId,
        StoreMembershipRole Role,
        string TwoFactorCode,
        string? Reason = null);

    public static WebApplication MapMerchantAccountEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/merchant-accounts/{merchantAccountId:guid}")
            .WithTags("MerchantAccounts")
            .WithMetadata(new MerchantAccountEndpointMetadata())
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Company))
            .WithMetadata(new PortalKindMetadata(PortalKind.Company))
            .RequireAuthorization("MerchantPortal")
            .WithSensitiveNoStoreCacheControl();

        // A-001: GET /memberships
        group.MapGet("/memberships", async Task<IResult> (
            Guid merchantAccountId,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            RetailFlowDbContext db,
            CancellationToken ct) =>
        {
            if (!await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Admin))
            {
                return TypedResults.Forbid();
            }

            var items = await db.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == merchantAccountId)
                .OrderBy(m => m.CreatedAtUtc)
                .Select(m => new MerchantAccountMembershipSummary(
                    m.Id,
                    m.MerchantAccountId,
                    m.UserId,
                    m.Role,
                    m.Status,
                    m.StatusReason,
                    m.StatusChangedAtUtc,
                    m.CreatedAtUtc))
                .ToListAsync(ct);

            return TypedResults.Ok(items);
        });

        // A-002: GET /invitations
        group.MapGet("/invitations", async Task<IResult> (
            Guid merchantAccountId,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            RetailFlowDbContext db,
            CancellationToken ct) =>
        {
            if (!await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Admin))
            {
                return TypedResults.Forbid();
            }

            var items = await db.MerchantInvitations
                .AsNoTracking()
                .Where(i => i.TargetMerchantAccountId == merchantAccountId)
                .OrderByDescending(i => i.CreatedAtUtc)
                .Select(i => new MerchantAccountInvitationSummary(
                    i.Id,
                    i.InvitationScope,
                    i.TargetMerchantAccountId,
                    i.StoreId,
                    i.MerchantAccountRole,
                    i.StoreMembershipRole,
                    i.IntendedEmail,
                    i.InvitedByUserId,
                    i.Status,
                    i.CreatedAtUtc,
                    i.ExpiresAtUtc,
                    i.AcceptedAtUtc,
                    i.AcceptedUserId,
                    i.RevokedAtUtc))
                .ToListAsync(ct);

            return TypedResults.Ok(items);
        });

        // A-003: POST /invitations (fresh MFA)
        group.MapPost("/invitations", async Task<IResult> (
            Guid merchantAccountId,
            CreateAccountInvitationHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            IAuthService authService,
            MerchantAuthorizationCache authCache,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            var requiredRole = request.MerchantAccountRole == MerchantAccountMembershipRole.Owner
                ? MerchantAccountMembershipRole.Owner
                : MerchantAccountMembershipRole.Admin;

            if (!TryGetActorId(user, out var actorId) ||
                !await AuthorizeAccountAsync(user, authz, merchantAccountId, requiredRole))
            {
                return TypedResults.Forbid();
            }

            if (request.MerchantAccountRole == MerchantAccountMembershipRole.Owner)
            {
                var foError = await CheckFoundingOwnerEndpointAsync(httpContext, authCache, merchantAccountId, actorId, ct);
                if (foError is not null)
                {
                    return foError;
                }
            }

            var stepUp = await VerifyFreshMfaAsync(user, authService, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapTotpError(httpContext, stepUp);
            }

            var result = await invitationService.CreateAsync(
                merchantAccountId,
                actorId,
                new CreateMerchantAccountInvitationRequest(
                    request.Email,
                    request.Scope,
                    request.MerchantAccountRole,
                    request.StoreId,
                    request.StoreMembershipRole),
                ct);

            return result.Succeeded
                ? TypedResults.Created(
                    $"/api/merchant-accounts/{merchantAccountId}/invitations/{result.Value!.Invitation.Id}",
                    result.Value!.Invitation)
                : MapMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        // A-004: POST /invitations/{invitationId}/resend (fresh MFA)
        group.MapPost("/invitations/{invitationId:guid}/resend", async Task<IResult> (
            Guid merchantAccountId,
            Guid invitationId,
            AccountStepUpHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            IAuthService authService,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId) ||
                !await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Admin))
            {
                return TypedResults.Forbid();
            }

            var stepUp = await VerifyFreshMfaAsync(user, authService, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapTotpError(httpContext, stepUp);
            }

            var result = await invitationService.ResendAsync(merchantAccountId, invitationId, actorId, ct);
            return result.Succeeded
                ? TypedResults.Ok(result.Value!.Invitation)
                : MapMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        // A-005: POST /invitations/{invitationId}/revoke
        group.MapPost("/invitations/{invitationId:guid}/revoke", async Task<IResult> (
            Guid merchantAccountId,
            Guid invitationId,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId) ||
                !await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Admin))
            {
                return TypedResults.Forbid();
            }

            var result = await invitationService.RevokeAsync(merchantAccountId, invitationId, actorId, ct);
            return result.Succeeded
                ? TypedResults.NoContent()
                : MapMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        // A-006: POST /memberships/{membershipId}/revoke (fresh MFA + OwnerSet)
        group.MapPost("/memberships/{membershipId:guid}/revoke", async Task<IResult> (
            Guid merchantAccountId,
            Guid membershipId,
            AccountStepUpHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            IAuthService authService,
            MerchantAuthorizationCache authCache,
            RetailFlowDbContext db,
            IMerchantMembershipService membershipService,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId) ||
                !await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Owner))
            {
                return TypedResults.Forbid();
            }

            var target = await db.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.Id == membershipId && m.MerchantAccountId == merchantAccountId)
                .Select(m => new { m.Id, m.Role })
                .SingleOrDefaultAsync(ct);
            if (target is null)
            {
                return TypedResults.NotFound(new { code = "NotFound", message = "Membership was not found in this merchant account." });
            }

            if (target.Role == MerchantAccountMembershipRole.Owner)
            {
                var (foError, access) = await CheckFoundingOwnerEndpointWithAccessAsync(httpContext, authCache, merchantAccountId, actorId, ct);
                if (foError is not null)
                {
                    return foError;
                }

                if (access.FoundingOwnerMembershipId == target.Id)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Founding Owner Protected",
                        detail: "The designated Founding Owner membership cannot be revoked.",
                        extensions: new Dictionary<string, object?> { ["code"] = MerchantGovernanceErrors.FoundingOwnerProtected });
                }
            }

            var stepUp = await VerifyFreshMfaAsync(user, authService, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapTotpError(httpContext, stepUp);
            }

            var result = await membershipService.RevokeAsync(
                membershipId,
                actorId,
                request.Reason ?? "RevokedByOwner",
                ct);

            return result.Succeeded
                ? TypedResults.NoContent()
                : MapMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        // A-007: POST /memberships/{membershipId}/reactivate (fresh MFA + OwnerSet)
        group.MapPost("/memberships/{membershipId:guid}/reactivate", async Task<IResult> (
            Guid merchantAccountId,
            Guid membershipId,
            AccountStepUpHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            IAuthService authService,
            MerchantAuthorizationCache authCache,
            RetailFlowDbContext db,
            IMerchantMembershipService membershipService,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId) ||
                !await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Owner))
            {
                return TypedResults.Forbid();
            }

            var target = await db.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.Id == membershipId && m.MerchantAccountId == merchantAccountId)
                .Select(m => new { m.Id, m.Role })
                .SingleOrDefaultAsync(ct);
            if (target is null)
            {
                return TypedResults.NotFound(new { code = "NotFound", message = "Membership was not found in this merchant account." });
            }

            if (target.Role == MerchantAccountMembershipRole.Owner)
            {
                var foError = await CheckFoundingOwnerEndpointAsync(httpContext, authCache, merchantAccountId, actorId, ct);
                if (foError is not null)
                {
                    return foError;
                }
            }

            var stepUp = await VerifyFreshMfaAsync(user, authService, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapTotpError(httpContext, stepUp);
            }

            var result = await membershipService.ReactivateAsync(
                membershipId,
                actorId,
                request.Reason,
                ct);

            return result.Succeeded
                ? TypedResults.NoContent()
                : MapMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        // A-008: POST /stores/{storeId}/memberships (delegated StoreStaff assignment only; no self-grant; requires active StoreManager on target store)
        group.MapPost("/stores/{storeId:guid}/memberships", async Task<IResult> (
            Guid merchantAccountId,
            Guid storeId,
            AssignStoreMembershipHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IAuthorizationService authz,
            IAuthService authService,
            RetailFlowDbContext db,
            IStoreMembershipService storeMembershipService,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId) ||
                !await AuthorizeAccountAsync(user, authz, merchantAccountId, MerchantAccountMembershipRole.Admin))
            {
                return TypedResults.Forbid();
            }

            // Phase 2.3 / ADR-024 Governance:
            // - StoreStaff grants only (never StoreManager).
            // - Founding Owner may grant StoreStaff on any Store in their own MerchantAccount.
            // - Active StoreManager may grant StoreStaff ONLY on their assigned Store (Additional Owner is retired).
            if (request.Role != StoreMembershipRole.StoreStaff)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Forbidden",
                    detail: "Delegated callers cannot grant StoreManager membership.",
                    extensions: new Dictionary<string, object?> { ["code"] = MerchantGovernanceErrors.StoreManagerGrantForbidden });
            }

            var storeBelongsToAccount = await db.Stores
                .AsNoTracking()
                .AnyAsync(s => s.Id == storeId && s.MerchantAccountId == merchantAccountId, ct);
            if (!storeBelongsToAccount)
            {
                return TypedResults.NotFound(new { code = "StoreNotFound", message = "Store was not found in this merchant account." });
            }

            var isFoundingOwner = await authz.AuthorizeAsync(
                user,
                new MerchantAccountResource(merchantAccountId),
                new MerchantAccountOperationRequirement(MerchantAccountMembershipRole.Owner, RequireFoundingOwner: true));

            if (!isFoundingOwner.Succeeded)
            {
                var hasStoreManagerAccess = await authz.AuthorizeAsync(
                    user,
                    new StoreOperationResource(storeId, merchantAccountId, IsReadOnly: false),
                    new StoreOperationRequirement(StoreMembershipRole.StoreManager));
                if (!hasStoreManagerAccess.Succeeded)
                {
                    return TypedResults.Forbid();
                }
            }

            var targetMembership = await db.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.Id == request.MerchantAccountMembershipId && m.MerchantAccountId == merchantAccountId)
                .Select(m => new { m.UserId })
                .SingleOrDefaultAsync(ct);
            if (targetMembership is null)
            {
                return TypedResults.NotFound(new { code = "NotFound", message = "Target merchant account membership was not found in this account." });
            }

            if (targetMembership.UserId == actorId)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Forbidden",
                    detail: "Self-grant of store membership is not permitted.",
                    extensions: new Dictionary<string, object?> { ["code"] = "self_grant_forbidden" });
            }

            var stepUp = await VerifyFreshMfaAsync(user, authService, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapTotpError(httpContext, stepUp);
            }

            var result = await storeMembershipService.AssignAsync(
                merchantAccountId,
                storeId,
                request.MerchantAccountMembershipId,
                request.Role,
                actorId,
                request.Reason,
                ct);

            return result.Succeeded
                ? TypedResults.Ok(new
                {
                    result.Value!.Id,
                    result.Value.MerchantAccountId,
                    result.Value.StoreId,
                    result.Value.MerchantAccountMembershipId,
                    result.Value.Role,
                    result.Value.Status,
                    result.Value.CreatedAtUtc
                })
                : MapMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        MapCompanyManagementEndpoints(group);

        return app;
    }

    private static async Task<bool> AuthorizeAccountAsync(
        ClaimsPrincipal user,
        IAuthorizationService authz,
        Guid merchantAccountId,
        MerchantAccountMembershipRole minimumRole)
    {
        var result = await authz.AuthorizeAsync(
            user,
            new MerchantAccountResource(merchantAccountId),
            new MerchantAccountOperationRequirement(minimumRole));
        return result.Succeeded;
    }

    private static bool TryGetActorId(ClaimsPrincipal user, out Guid actorId) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out actorId) && actorId != Guid.Empty;

    private static Task<FreshTotpVerificationStatus> VerifyFreshMfaAsync(
        ClaimsPrincipal user,
        IAuthService authService,
        Guid actorId,
        string? twoFactorCode,
        CancellationToken ct)
    {
        var homeStoreClaim = user.FindFirstValue("store_id");
        if (!Guid.TryParse(homeStoreClaim, out var homeStoreId) || homeStoreId == Guid.Empty)
        {
            return Task.FromResult(FreshTotpVerificationStatus.Forbidden);
        }

        return authService.VerifyFreshTotpForMerchantOperationAsync(
            homeStoreId,
            actorId,
            twoFactorCode ?? string.Empty,
            ct);
    }

    private static IResult MapTotpError(HttpContext httpContext, FreshTotpVerificationStatus status) => status switch
    {
        FreshTotpVerificationStatus.MfaNotEnrolled => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "MFA Enrollment Required",
            detail: "Fresh TOTP authentication requires an enrolled authenticator app.",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "mfa_enrollment_required" }),
        FreshTotpVerificationStatus.LockedOut => TypedResults.Problem(
            statusCode: StatusCodes.Status429TooManyRequests,
            title: "MFA Temporarily Locked",
            detail: "Too many failed verification attempts. Try again later.",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "mfa_locked_out" }),
        FreshTotpVerificationStatus.Replayed => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Verification Code Already Used",
            detail: "Wait for a fresh authenticator code and try again.",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "totp_replayed" }),
        FreshTotpVerificationStatus.Forbidden => TypedResults.Forbid(),
        _ => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Fresh TOTP Required",
            detail: "A valid fresh authenticator code is required for this operation.",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "invalid_totp" })
    };

    private static async Task<IResult?> CheckFoundingOwnerEndpointAsync(
        HttpContext httpContext,
        MerchantAuthorizationCache authCache,
        Guid merchantAccountId,
        Guid actorId,
        CancellationToken ct)
    {
        var (error, _) = await CheckFoundingOwnerEndpointWithAccessAsync(httpContext, authCache, merchantAccountId, actorId, ct);
        return error;
    }

    private static async Task<(IResult? Error, CachedAccountAccess Access)> CheckFoundingOwnerEndpointWithAccessAsync(
        HttpContext httpContext,
        MerchantAuthorizationCache authCache,
        Guid merchantAccountId,
        Guid actorId,
        CancellationToken ct)
    {
        var access = await authCache.GetAccountAccessAsync(actorId, merchantAccountId, ct);

        if (access.AccountStatus != Domain.Stores.MerchantAccountStatus.Active ||
            access.MembershipStatus != MembershipStatus.Active)
        {
            return (TypedResults.Forbid(), access);
        }

        if (!access.FoundingOwnerMembershipId.HasValue)
        {
            return (TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Founding Owner designation missing",
                detail: "A Founding Owner must be designated for this merchant account before performing this governance operation.",
                instance: httpContext.Request.Path,
                extensions: new Dictionary<string, object?> { ["code"] = MerchantGovernanceErrors.FoundingOwnerDesignationMissing }), access);
        }

        if (!access.IsFoundingOwner)
        {
            return (TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Founding Owner required",
                detail: "Only the designated Founding Owner may perform this governance operation.",
                instance: httpContext.Request.Path,
                extensions: new Dictionary<string, object?> { ["code"] = MerchantGovernanceErrors.FoundingOwnerRequired }), access);
        }

        return (null, access);
    }

    private static IResult MapMembershipError(string? code, string? message) => code switch
    {
        "NotFound" or "StoreNotFound" => TypedResults.NotFound(new { code, message }),
        "Forbidden" or "ForbiddenLegacyCombination" or
        MerchantGovernanceErrors.FoundingOwnerRequired or
        MerchantGovernanceErrors.StoreManagerGrantForbidden or
        MerchantGovernanceErrors.SelfGrantForbidden or
        "StoreManagerGrantForbidden" or
        "SelfInvitationForbidden" or
        "SelfGrantForbidden" => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Forbidden",
            detail: message,
            extensions: new Dictionary<string, object?> { ["code"] = code }),
        "ConcurrencyConflict" or "DuplicatePendingInvitation" or "LastActiveOwner" or "AlreadyExists" or
        MerchantGovernanceErrors.FoundingOwnerDesignationMissing or
        MerchantGovernanceErrors.FoundingOwnerProtected or
        MerchantGovernanceErrors.InvalidFoundingOwnerDesignation or
        MerchantGovernanceErrors.MembershipRevoked or
        "MerchantMembershipRevoked" or
        "StoreMembershipRevoked" =>
            TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Conflict",
                detail: message,
                extensions: new Dictionary<string, object?> { ["code"] = code }),
        _ => TypedResults.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Invalid Request",
            detail: message,
            extensions: new Dictionary<string, object?> { ["code"] = code ?? "invalid_request" })
    };
}
