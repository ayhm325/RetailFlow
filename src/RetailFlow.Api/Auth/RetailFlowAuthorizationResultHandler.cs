using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

using RetailFlow.Domain.Identity;

namespace RetailFlow.Api.Auth;

/// <summary>
/// Emits structured RFC 9457 ProblemDetails with explicit machine-readable error codes
/// on 401/403 authorization failures so clients can distinguish authentication, MFA,
/// tenant mismatch, and permission errors.
/// </summary>
public sealed class RetailFlowAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        if (authorizeResult.Challenged)
        {
            var hadSessionCookie = context.Request.Cookies.ContainsKey("__Host-RetailFlow.Session");
            var code = hadSessionCookie ? "SESSION_INVALID" : "AUTHENTICATION_REQUIRED";
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Authentication required",
                Detail = hadSessionCookie
                    ? "Your session is invalid or has expired. Please sign in again."
                    : "Sign in to access this resource.",
                Extensions = { ["code"] = code }
            };
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", context.RequestAborted);
            return;
        }

        if (authorizeResult.Forbidden)
        {
            var isPrivileged =
                context.User.IsInRole(nameof(AppRole.MerchantOwner)) ||
                context.User.IsInRole(nameof(AppRole.PlatformAdmin));

            var hasMfaEnrolled = string.Equals(
                context.User.FindFirstValue("mfa_enrolled"),
                "true",
                StringComparison.Ordinal);

            var hasAmrMfa = context.User.HasClaim("amr", "mfa");

            string code;
            string detail;
            if (isPrivileged && !hasMfaEnrolled)
            {
                code = "MFA_SETUP_REQUIRED";
                detail = "Multi-factor authentication enrollment is required before accessing this resource.";
            }
            else if (isPrivileged && !hasAmrMfa)
            {
                code = "MFA_VERIFICATION_REQUIRED";
                detail = "Multi-factor authentication verification is required before accessing this resource.";
            }
            else
            {
                code = "FORBIDDEN";
                detail = "You do not have permission to access this resource.";
            }

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Forbidden",
                Detail = detail,
                Extensions = { ["code"] = code }
            };
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", context.RequestAborted);
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }
}
