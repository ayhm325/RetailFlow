using System.Diagnostics;
using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace RetailFlow.Api.Auth;

/// <summary>
/// Narrowly scoped Application cookie handler that prevents late renewal failures
/// inside Response.OnStarting (FinishResponseAsync) from crashing completed responses
/// or emitting stale Set-Cookie headers, while preserving fail-closed propagation on
/// explicit HandleSignInAsync calls.
/// </summary>
public sealed class RetailFlowCookieAuthenticationHandler : CookieAuthenticationHandler
{
    public RetailFlowCookieAuthenticationHandler(
        IOptionsMonitor<CookieAuthenticationOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override async Task FinishResponseAsync()
    {
        try
        {
            await base.FinishResponseAsync();
        }
        catch (Exception ex) when (ex is SessionRenewalRejectedException or SessionRenewalConflictException)
        {
            Logger.LogWarning(
                "Audit: LateSessionRenewalAborted Scheme={Scheme} ExceptionType={ExceptionType} Path={Path} TraceId={TraceId}",
                Scheme.Name,
                ex.GetType().Name,
                Context.Request.Path.Value,
                Activity.Current?.Id ?? Context.TraceIdentifier);

            Options.CookieManager.DeleteCookie(
                Context,
                Options.Cookie.Name!,
                Options.Cookie.Build(Context));
        }
    }

    protected override async Task HandleSignInAsync(
        ClaimsPrincipal user,
        AuthenticationProperties? properties)
    {
        try
        {
            await base.HandleSignInAsync(user, properties);
        }
        catch (Exception ex) when (ex is SessionRenewalRejectedException or SessionRenewalConflictException)
        {
            Logger.LogWarning(
                "Audit: SignInSessionRenewalFailed Scheme={Scheme} ExceptionType={ExceptionType} Path={Path} TraceId={TraceId}",
                Scheme.Name,
                ex.GetType().Name,
                Context.Request.Path.Value,
                Activity.Current?.Id ?? Context.TraceIdentifier);

            Options.CookieManager.DeleteCookie(
                Context,
                Options.Cookie.Name!,
                Options.Cookie.Build(Context));

            throw;
        }
    }
}
