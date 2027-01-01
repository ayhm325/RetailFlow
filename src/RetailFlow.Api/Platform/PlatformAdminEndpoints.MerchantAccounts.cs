using System.Security.Claims;

using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Platform;

public static partial class PlatformAdminEndpoints
{
    public sealed record CreateMerchantAccountHttpRequest(
        string? Name = null,
        Guid? FoundingOwnerUserId = null,
        string? Reason = null,
        string? FoundingOwnerEmail = null,
        string? Slug = null,
        string? LogoUrl = null,
        string? TwoFactorCode = null);

    public sealed record DesignateFoundingOwnerHttpRequest(
        Guid MembershipId,
        string? Reason = null,
        string? TwoFactorCode = null);

    public sealed record ReplaceFoundingOwnerHttpRequest(
        Guid ExpectedPreviousMembershipId,
        Guid NewMembershipId,
        string? Reason = null,
        string? TwoFactorCode = null);

    public sealed record MerchantAccountLifecycleHttpRequest(string? Reason = null);

    private static void MapMerchantAccountEndpoints(RouteGroupBuilder platformRoot)
    {
        var group = platformRoot.MapGroup("/merchant-accounts");

        group.MapGet("/", async Task<IResult> (
            IPlatformMerchantAccountService service,
            CancellationToken ct) =>
        {
            var accounts = await service.ListAsync(ct);
            return TypedResults.Ok(accounts);
        });

        group.MapGet("/{merchantAccountId:guid}", async Task<IResult> (
            Guid merchantAccountId,
            IPlatformMerchantAccountService service,
            CancellationToken ct) =>
        {
            var account = await service.GetByIdAsync(merchantAccountId, ct);
            return account is null ? TypedResults.NotFound() : TypedResults.Ok(account);
        });

        group.MapPost("/", async Task<IResult> (
            CreateMerchantAccountHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformMerchantAccountService service,
            CancellationToken ct) =>
        {
            var actor = ExtractAuditActor(httpContext, user);
            var result = await service.CreateAsync(
                new CreatePlatformMerchantAccountCommand(
                    Name: request.Name,
                    FoundingOwnerUserId: request.FoundingOwnerUserId,
                    Reason: request.Reason?.Trim(),
                    FoundingOwnerEmail: request.FoundingOwnerEmail,
                    Slug: request.Slug,
                    LogoUrl: request.LogoUrl,
                    TwoFactorCode: request.TwoFactorCode),
                actor,
                ct);

            return result.Succeeded
                ? TypedResults.Created($"/api/platform/merchant-accounts/{result.Value!.Id}", result.Value)
                : MapMerchantAccountError(result.ErrorCode, result.ErrorMessage);
        });

        group.MapPost("/{merchantAccountId:guid}/founding-owner", async Task<IResult> (
            Guid merchantAccountId,
            DesignateFoundingOwnerHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformMerchantAccountService service,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(request.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, user);
            var result = await service.DesignateInitialFoundingOwnerAsync(
                merchantAccountId,
                request.MembershipId,
                reason,
                actor,
                ct,
                request.TwoFactorCode);

            return result.Succeeded
                ? TypedResults.Ok(result.Value)
                : MapMerchantAccountError(result.ErrorCode, result.ErrorMessage);
        });

        group.MapPost("/{merchantAccountId:guid}/founding-owner/replace", async Task<IResult> (
            Guid merchantAccountId,
            ReplaceFoundingOwnerHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformMerchantAccountService service,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(request.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, user);
            var result = await service.ReplaceFoundingOwnerAsync(
                merchantAccountId,
                request.ExpectedPreviousMembershipId,
                request.NewMembershipId,
                reason,
                actor,
                ct,
                request.TwoFactorCode);

            return result.Succeeded
                ? TypedResults.Ok(result.Value)
                : MapMerchantAccountError(result.ErrorCode, result.ErrorMessage);
        });

        group.MapPost("/{merchantAccountId:guid}/suspend", async Task<IResult> (
            Guid merchantAccountId,
            MerchantAccountLifecycleHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformMerchantAccountService service,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(request.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, user);
            var result = await service.SuspendAsync(merchantAccountId, reason, actor, ct);
            return result.Succeeded
                ? TypedResults.Ok(result.Value)
                : MapMerchantAccountError(result.ErrorCode, result.ErrorMessage);
        });

        group.MapPost("/{merchantAccountId:guid}/reactivate", async Task<IResult> (
            Guid merchantAccountId,
            MerchantAccountLifecycleHttpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IPlatformMerchantAccountService service,
            CancellationToken ct) =>
        {
            if (!TryValidateReason(request.Reason, out var reason, out var errorResult))
            {
                return errorResult!;
            }

            var actor = ExtractAuditActor(httpContext, user);
            var result = await service.ReactivateAsync(merchantAccountId, reason, actor, ct);
            return result.Succeeded
                ? TypedResults.Ok(result.Value)
                : MapMerchantAccountError(result.ErrorCode, result.ErrorMessage);
        });
    }

    private static IResult MapMerchantAccountError(string? errorCode, string? errorMessage) => errorCode switch
    {
        "NotFound" or "FoundingOwnerUserNotFound" => TypedResults.Problem(
            title: "Resource not found",
            detail: errorMessage,
            statusCode: StatusCodes.Status404NotFound,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode }),
        "Forbidden" => TypedResults.Forbid(),
        "MfaNotEnrolled" => TypedResults.Problem(
            title: "MFA enrollment required",
            detail: errorMessage,
            statusCode: StatusCodes.Status403Forbidden,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode }),
        "InvalidTotpCode" => TypedResults.Problem(
            title: "Invalid verification code",
            detail: errorMessage,
            statusCode: StatusCodes.Status401Unauthorized,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode }),
        "TotpLockedOut" => TypedResults.Problem(
            title: "Verification temporarily locked",
            detail: errorMessage,
            statusCode: StatusCodes.Status429TooManyRequests,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode }),
        "InvalidArgument" => TypedResults.Problem(
            title: "Invalid request",
            detail: errorMessage,
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode }),
        _ => TypedResults.Problem(
            title: "Merchant account operation failed",
            detail: errorMessage,
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["code"] = errorCode ?? "Conflict" })
    };
}
