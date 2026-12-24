using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Api.Platform;

public static class PlatformAdminEndpoints
{
    public static WebApplication MapPlatformAdminEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var platformRoot = app.MapGroup("/api/platform")
            .WithTags("PlatformAdmin")
            .RequireAuthorization("PlatformAdmin")
            .WithSensitiveNoStoreCacheControl();

        platformRoot.MapGet("/overview", async Task<IResult> (
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var overview = await platformService.GetOverviewAsync(ct);
            return TypedResults.Ok(overview);
        });

        platformRoot.MapGet("/admins", async Task<IResult> (
            IPlatformAccessService accessService,
            CancellationToken ct) =>
        {
            var admins = await accessService.ListAdminsAsync(ct);
            return TypedResults.Ok(admins);
        }).RequireAuthorization(IdentityRoleNames.PlatformSuperAdmin);

        platformRoot.MapPost("/admins/{userId:guid}/roles", async Task<IResult> (
            Guid userId,
            UpdatePlatformAdminRolesCommand command,
            HttpContext httpContext,
            ClaimsPrincipal actorPrincipal,
            IPlatformAccessService accessService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actor = ExtractAuditActor(httpContext, actorPrincipal);
            var status = await accessService.UpdateAdminRolesAsync(userId, command.Roles, actor, ct);
            if (status == PlatformRoleUpdateStatus.Succeeded)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: PlatformAdminRolesUpdated TargetUserId={TargetUserId}", userId);
                return TypedResults.NoContent();
            }

            return status switch
            {
                PlatformRoleUpdateStatus.NotFound => TypedResults.NotFound(),
                PlatformRoleUpdateStatus.InvalidRole => TypedResults.Problem(
                    title: "Invalid platform role",
                    detail: "Roles must be one or more of PlatformSuperAdmin, PlatformOperations, PlatformSupport, PlatformSecurity.",
                    statusCode: StatusCodes.Status400BadRequest),
                PlatformRoleUpdateStatus.NotPlatformAccount => TypedResults.Problem(
                    title: "Unsupported account scope",
                    detail: "Only platform accounts can receive scoped platform roles.",
                    statusCode: StatusCodes.Status403Forbidden),
                PlatformRoleUpdateStatus.LastSuperAdminBlocked => TypedResults.Problem(
                    title: "Cannot remove last PlatformSuperAdmin",
                    detail: "At least one active PlatformSuperAdmin account must remain enabled.",
                    statusCode: StatusCodes.Status409Conflict),
                _ => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict)
            };
        }).RequireAuthorization(IdentityRoleNames.PlatformSuperAdmin);

        platformRoot.MapGet("/operations/health", async Task<IResult> (
            IPlatformOperationsService operationsService,
            CancellationToken ct) =>
        {
            var health = await operationsService.GetHealthAsync(ct);
            return TypedResults.Ok(health);
        });

        platformRoot.MapGet("/audit-logs", async Task<IResult> (
            string? action,
            Guid? targetStoreId,
            string? actorEmail,
            string? targetType,
            string? targetId,
            string? outcome,
            string? search,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            int? page,
            int? pageSize,
            IPlatformAuditLogService auditLogService,
            CancellationToken ct) =>
        {
            var result = await auditLogService.ListAsync(
                new PlatformAuditLogQuery(
                    Action: action,
                    TargetStoreId: targetStoreId,
                    FromUtc: fromUtc,
                    ToUtc: toUtc,
                    Page: page ?? 1,
                    PageSize: pageSize ?? 20,
                    ActorEmail: actorEmail,
                    TargetType: targetType,
                    TargetId: targetId,
                    Outcome: outcome,
                    Search: search),
                ct);
            return TypedResults.Ok(result);
        });

        platformRoot.MapGet("/audit-logs/export", async Task<IResult> (
            string? action,
            Guid? targetStoreId,
            string? actorEmail,
            string? targetType,
            string? targetId,
            string? outcome,
            string? search,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            IPlatformAuditLogService auditLogService,
            CancellationToken ct) =>
        {
            var bytes = await auditLogService.ExportCsvAsync(
                new PlatformAuditLogQuery(
                    Action: action,
                    TargetStoreId: targetStoreId,
                    FromUtc: fromUtc,
                    ToUtc: toUtc,
                    Page: 1,
                    PageSize: 5000,
                    ActorEmail: actorEmail,
                    TargetType: targetType,
                    TargetId: targetId,
                    Outcome: outcome,
                    Search: search),
                ct);
            var fileName = $"platform-audit-log-{DateTimeOffset.UtcNow:yyyy-MM-dd}.csv";
            return TypedResults.File(bytes, "text/csv; charset=utf-8", fileName);
        }).RequireAuthorization(IdentityRoleNames.PlatformSecurity);

        var group = app.MapGroup("/api/platform/stores")
            .WithTags("PlatformAdmin")
            .RequireAuthorization("PlatformAdmin")
            .WithSensitiveNoStoreCacheControl();

        group.MapGet("", async Task<IResult> (
            int? page,
            int? pageSize,
            string? search,
            StoreStatus? status,
            StoreType? storeType,
            string? sort,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var query = new PlatformStoreListQuery(
                Page: page ?? 1,
                PageSize: pageSize ?? 20,
                Search: search,
                Status: status,
                StoreType: storeType,
                Sort: sort);
            var result = await platformService.ListStoresAsync(query, ct);
            return TypedResults.Ok(result);
        });

        group.MapGet("/{storeId:guid}", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var details = await platformService.GetStoreDetailsAsync(storeId, ct);
            return details is null ? TypedResults.NotFound() : TypedResults.Ok(details);
        });

        group.MapGet("/{storeId:guid}/merchants", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var merchants = await platformService.ListStoreMerchantsAsync(storeId, ct);
            return merchants is null ? TypedResults.NotFound() : TypedResults.Ok(merchants);
        });

        group.MapGet("/{storeId:guid}/invitations", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var invitations = await platformService.ListStoreInvitationsAsync(storeId, ct);
            return invitations is null ? TypedResults.NotFound() : TypedResults.Ok(invitations);
        });

        group.MapPost("", async Task<IResult> (
            CreateStoreCommand command,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            IPlatformAuditLogService auditLogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var store = await platformService.CreateStoreAsync(command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation("Audit: StoreCreated StoreId={StoreId}", store.Id);
            await RecordAuditAsync(
                auditLogService,
                user,
                "StoreCreated",
                $"Created store '{store.Slug}'.",
                store.Id,
                store.Slug,
                ct);
            return TypedResults.Created($"/api/stores/{store.Slug}", store);
        });

        group.MapPut("/{storeId:guid}", async Task<IResult> (
            Guid storeId,
            UpdatePlatformStoreCommand command,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            IPlatformAuditLogService auditLogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var updated = await platformService.UpdateStoreAsync(storeId, command, ct);
            if (updated is null)
            {
                return TypedResults.NotFound();
            }

            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation(
                    "Audit: StoreUpdated StoreId={StoreId} StoreType={StoreType}",
                    storeId,
                    updated.StoreType);
            await RecordAuditAsync(
                auditLogService,
                user,
                "StoreUpdated",
                $"Updated store '{updated.Slug}' type to {updated.StoreType}.",
                storeId,
                updated.Slug,
                ct);
            return TypedResults.Ok(updated);
        });

        group.MapPost("/{storeId:guid}/approve", async Task<IResult> (
            Guid storeId,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actor = ExtractAuditActor(httpContext, user);
            var ok = await platformService.ApproveStoreAsync(storeId, actor, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: StoreApproved StoreId={StoreId}", storeId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{storeId:guid}/reactivate", async Task<IResult> (
            Guid storeId,
            GovernanceReasonRequest? body,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actor = ExtractAuditActor(httpContext, user);
            var ok = await platformService.ReactivateStoreAsync(storeId, actor, body?.Reason, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: StoreReactivated StoreId={StoreId}", storeId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{storeId:guid}/reject", async Task<IResult> (
            Guid storeId,
            GovernanceReasonRequest? body,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(body?.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, user);
            var ok = await platformService.RejectStoreAsync(storeId, actor, reason, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: StoreRejected StoreId={StoreId}", storeId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{storeId:guid}/suspend", async Task<IResult> (
            Guid storeId,
            GovernanceReasonRequest? body,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(body?.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, user);
            var ok = await platformService.SuspendStoreAsync(storeId, actor, reason, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: StoreSuspended StoreId={StoreId}", storeId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{storeId:guid}/merchants/{userId:guid}/deactivate", async Task<IResult> (
            Guid storeId,
            Guid userId,
            GovernanceReasonRequest? body,
            HttpContext httpContext,
            ClaimsPrincipal actorPrincipal,
            IAuthService authService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(body?.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, actorPrincipal);
            var status = await authService.DeactivateMerchantOwnerAsync(
                storeId,
                userId,
                actor.UserId,
                actor.Email,
                ct,
                reason: reason,
                correlationId: actor.CorrelationId,
                ipAddress: actor.IpAddress);

            if (status == AccountGovernanceStatus.Succeeded)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation(
                        "Audit: MerchantOwnerDeactivated StoreId={StoreId} TargetUserId={TargetUserId}",
                        storeId,
                        userId);
                return TypedResults.NoContent();
            }

            return MapGovernanceResult(status);
        });

        group.MapPost("/{storeId:guid}/merchants/{userId:guid}/reactivate", async Task<IResult> (
            Guid storeId,
            Guid userId,
            GovernanceReasonRequest? body,
            HttpContext httpContext,
            ClaimsPrincipal actorPrincipal,
            IAuthService authService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actor = ExtractAuditActor(httpContext, actorPrincipal);
            var status = await authService.ReactivateMerchantOwnerAsync(
                storeId,
                userId,
                actor.UserId,
                actor.Email,
                ct,
                reason: body?.Reason,
                correlationId: actor.CorrelationId,
                ipAddress: actor.IpAddress);

            if (status == AccountGovernanceStatus.Succeeded)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation(
                        "Audit: MerchantOwnerReactivated StoreId={StoreId} TargetUserId={TargetUserId}",
                        storeId,
                        userId);
                return TypedResults.NoContent();
            }

            return MapGovernanceResult(status);
        });

        group.MapPost("/{storeId:guid}/invitations", async Task<IResult> (
            Guid storeId,
            CreateMerchantInvitationCommand command,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            IPlatformAuditLogService auditLogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(actorIdClaim, out var actorUserId) || actorUserId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var invitation = await platformService.CreateMerchantInvitationAsync(
                storeId,
                actorUserId,
                command,
                ct);
            if (invitation is null)
            {
                return TypedResults.NotFound();
            }

            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation(
                    "Audit: MerchantInvitationCreated StoreId={StoreId} InvitationId={InvitationId} InvitedBy={InvitedBy}",
                    storeId,
                    invitation.Id,
                    actorUserId);
            await RecordAuditAsync(
                auditLogService,
                user,
                "MerchantInvitationCreated",
                $"Created merchant invitation {invitation.Id} for store {storeId}.",
                storeId,
                null,
                ct);

            return TypedResults.Created($"/api/platform/stores/{storeId}/invitations/{invitation.Id}", invitation);
        });

        group.MapPost("/{storeId:guid}/invitations/{invitationId:guid}/resend", async Task<IResult> (
            Guid storeId,
            Guid invitationId,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            IPlatformAuditLogService auditLogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var invitation = await platformService.ResendMerchantInvitationAsync(storeId, invitationId, ct);
            if (invitation is null)
            {
                return TypedResults.NotFound();
            }

            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation(
                    "Audit: MerchantInvitationResent StoreId={StoreId} InvitationId={InvitationId}",
                    storeId,
                    invitationId);
            await RecordAuditAsync(
                auditLogService,
                user,
                "MerchantInvitationResent",
                $"Resent merchant invitation {invitationId} for store {storeId}.",
                storeId,
                null,
                ct);

            return TypedResults.Ok(invitation);
        });

        group.MapPost("/{storeId:guid}/invitations/{invitationId:guid}/revoke", async Task<IResult> (
            Guid storeId,
            Guid invitationId,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            IPlatformAuditLogService auditLogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ok = await platformService.RevokeMerchantInvitationAsync(storeId, invitationId, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation(
                        "Audit: MerchantInvitationRevoked StoreId={StoreId} InvitationId={InvitationId}",
                        storeId,
                        invitationId);
                await RecordAuditAsync(
                    auditLogService,
                    user,
                    "MerchantInvitationRevoked",
                    $"Revoked merchant invitation {invitationId} for store {storeId}.",
                    storeId,
                    null,
                    ct);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        // Deprecated legacy direct creation path: blocked in Production unless explicitly enabled for non-Production fixtures.
        group.MapPost("/{storeId:guid}/merchant-owner", async Task<IResult> (
            Guid storeId,
            CreateMerchantUserCommand command,
            ClaimsPrincipal actor,
            IAuthService authService,
            IPlatformAuditLogService auditLogService,
            IHostEnvironment environment,
            IConfiguration configuration,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var allowLegacy = !environment.IsProduction()
                && configuration.GetValue("PlatformSecurity:AllowLegacyDirectMerchantCreation", true);
            if (!allowLegacy)
            {
                return TypedResults.Problem(
                    title: "Legacy endpoint deprecated",
                    detail: "Direct merchant-owner password assignment is disabled. Use the merchant invitation workflow.",
                    statusCode: StatusCodes.Status410Gone);
            }

            var createdUser = await authService.CreateMerchantOwnerAsync(storeId, command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogWarning(
                    "Audit: LegacyMerchantOwnerCreated StoreId={StoreId} UserId={UserId}",
                    storeId,
                    createdUser.UserId);
            await RecordAuditAsync(
                auditLogService,
                actor,
                "LegacyMerchantOwnerCreated",
                $"Created legacy merchant owner {createdUser.UserId} for store {storeId}.",
                storeId,
                null,
                ct);
            return TypedResults.Created($"/api/platform/stores/{storeId}/merchant-owner", createdUser);
        });

        var usersGroup = app.MapGroup("/api/platform/users")
            .WithTags("PlatformAdmin")
            .RequireAuthorization("PlatformAdmin")
            .WithSensitiveNoStoreCacheControl();

        usersGroup.MapPost("/{userId:guid}/deactivate", async Task<IResult> (
            Guid userId,
            GovernanceReasonRequest? body,
            HttpContext httpContext,
            ClaimsPrincipal actorPrincipal,
            IAuthService authService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(body?.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, actorPrincipal);
            var status = await authService.DeactivatePlatformAdminAsync(
                userId,
                actor.UserId,
                actor.Email,
                ct,
                reason: reason,
                correlationId: actor.CorrelationId,
                ipAddress: actor.IpAddress);

            if (status == AccountGovernanceStatus.Succeeded)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: PlatformAdminDeactivated TargetUserId={TargetUserId}", userId);
                return TypedResults.NoContent();
            }

            return MapGovernanceResult(status);
        });

        return app;
    }

    private static PlatformAuditActor ExtractAuditActor(HttpContext httpContext, ClaimsPrincipal actor)
    {
        var actorIdClaim = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid? actorUserId = Guid.TryParse(actorIdClaim, out var parsed) && parsed != Guid.Empty
            ? parsed
            : null;
        var correlationId = string.IsNullOrWhiteSpace(httpContext.TraceIdentifier)
            ? null
            : httpContext.TraceIdentifier.Trim();
        // Trust only the direct connection RemoteIpAddress; never parse raw X-Forwarded-For headers here.
        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();
        return new PlatformAuditActor(actorUserId, actor.FindFirstValue(ClaimTypes.Email), correlationId, ipAddress);
    }

    private static bool TryValidateReason(string? rawReason, out string normalized, out IResult? errorResult)
    {
        var trimmed = rawReason?.Trim() ?? string.Empty;
        if (trimmed.Length < Store.MinStatusReasonLength || trimmed.Length > Store.MaxStatusReasonLength)
        {
            normalized = string.Empty;
            errorResult = TypedResults.Problem(
                title: "Invalid governance reason",
                detail: $"A reason between {Store.MinStatusReasonLength} and {Store.MaxStatusReasonLength} characters is required.",
                statusCode: StatusCodes.Status400BadRequest);
            return false;
        }

        normalized = trimmed;
        errorResult = null;
        return true;
    }

    private static IResult MapGovernanceResult(AccountGovernanceStatus status) => status switch
    {
        AccountGovernanceStatus.NotFound => TypedResults.NotFound(),
        AccountGovernanceStatus.Forbidden => TypedResults.Forbid(),
        AccountGovernanceStatus.WrongScopeOrRole => TypedResults.Problem(
            title: "Unsupported account scope",
            detail: "This endpoint only governs PlatformAdmin accounts. Use /api/platform/stores/{storeId}/merchants/{userId}/deactivate for MerchantOwner accounts.",
            statusCode: StatusCodes.Status403Forbidden),
        AccountGovernanceStatus.SelfDeactivationBlocked => TypedResults.Problem(
            title: "Self-deactivation is not allowed",
            detail: "You cannot deactivate your own active account.",
            statusCode: StatusCodes.Status409Conflict),
        AccountGovernanceStatus.LastPlatformAdminBlocked => TypedResults.Problem(
            title: "Cannot deactivate last PlatformAdmin",
            detail: "At least one active PlatformAdmin account must remain enabled.",
            statusCode: StatusCodes.Status409Conflict),
        _ => TypedResults.Problem(
            title: "Account governance operation failed",
            statusCode: StatusCodes.Status409Conflict)
    };

    private static Task RecordAuditAsync(
        IPlatformAuditLogService auditLogService,
        ClaimsPrincipal actor,
        string action,
        string summary,
        Guid? targetStoreId,
        string? targetStoreSlug,
        CancellationToken cancellationToken)
    {
        var actorIdClaim = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid? actorUserId = Guid.TryParse(actorIdClaim, out var parsed) && parsed != Guid.Empty
            ? parsed
            : null;
        var actorEmail = actor.FindFirstValue(ClaimTypes.Email);

        var targetType = action.StartsWith("MerchantInvitation", StringComparison.Ordinal)
            ? PlatformAuditLog.TargetTypeInvitation
            : action.Contains("MerchantOwner", StringComparison.Ordinal)
                ? PlatformAuditLog.TargetTypeMerchantUser
                : PlatformAuditLog.TargetTypeStore;

        return auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: action,
                Summary: summary,
                ActorUserId: actorUserId,
                ActorEmail: actorEmail,
                TargetStoreId: targetStoreId,
                TargetStoreSlug: targetStoreSlug,
                TargetType: targetType,
                TargetId: targetStoreId?.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);
    }
}
