using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;

using RetailFlow.Application.Identity;

namespace RetailFlow.Api.Auth;

/// <summary>
/// Manages the DataProtection-encrypted, HttpOnly, SameSite=Strict pre-authentication
/// MFA challenge cookie (__Host-RetailFlow.MfaChallenge), strictly separate from __Host-RetailFlow.Session.
/// </summary>
internal static class MfaChallengeCookieHelper
{
    public const string CookieName = "__Host-RetailFlow.MfaChallenge";
    private const string ProtectorPurpose = "RetailFlow.Api.Auth.MfaChallenge.v1";

    internal sealed record ChallengeCookiePayload(
        Guid ChallengeId,
        string RawToken,
        Guid UserId,
        Guid StoreId,
        string Purpose,
        DateTimeOffset ExpiresAtUtc);

    public static void IssueCookie(
        HttpContext httpContext,
        IDataProtectionProvider dataProtectionProvider,
        MfaChallengeTicket challenge)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentNullException.ThrowIfNull(challenge);

        var payload = new ChallengeCookiePayload(
            challenge.ChallengeId,
            challenge.RawToken,
            challenge.UserId,
            challenge.StoreId,
            challenge.Purpose,
            challenge.ExpiresAtUtc);

        var json = JsonSerializer.Serialize(payload);
        var protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
        var protectedValue = protector.Protect(json);

        httpContext.Response.Cookies.Append(CookieName, protectedValue, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            Expires = challenge.ExpiresAtUtc
        });
    }

    public static bool TryReadCookie(
        HttpContext httpContext,
        IDataProtectionProvider dataProtectionProvider,
        out ChallengeCookiePayload? payload,
        out byte[] tokenHash)
    {
        payload = null;
        tokenHash = [];

        if (!httpContext.Request.Cookies.TryGetValue(CookieName, out var rawCookie) ||
            string.IsNullOrWhiteSpace(rawCookie))
        {
            return false;
        }

        try
        {
            var protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
            var json = protector.Unprotect(rawCookie);
            var parsed = JsonSerializer.Deserialize<ChallengeCookiePayload>(json);
            if (parsed is null ||
                parsed.ChallengeId == Guid.Empty ||
                string.IsNullOrWhiteSpace(parsed.RawToken) ||
                parsed.UserId == Guid.Empty ||
                parsed.StoreId == Guid.Empty)
            {
                return false;
            }

            tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(parsed.RawToken));
            payload = parsed;
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static void DeleteCookie(HttpContext httpContext)
    {
        httpContext.Response.Cookies.Delete(CookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/"
        });
    }
}
