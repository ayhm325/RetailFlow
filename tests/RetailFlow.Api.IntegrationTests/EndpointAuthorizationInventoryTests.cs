using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.Auth;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Exhaustively inventories every mapped Product Host route via <see cref="EndpointDataSource"/>
/// and enforces explicit HTTP methods, expected authorization policies, no AllowAnonymous bypasses,
/// identity scope metadata, and an exact allowlist of intentionally anonymous endpoints.
/// </summary>
public sealed class EndpointAuthorizationInventoryTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly HashSet<string> ExpectedAnonymousApiRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Public storefront catalog (read-only)
        "GET /api/stores/{slug}",
        "GET /api/stores/{slug}/delivery-zones",
        "GET /api/stores/{slug}/catalog/categories",
        "GET /api/stores/{slug}/catalog/brands",
        "GET /api/stores/{slug}/catalog/filters",
        "GET /api/stores/{slug}/catalog/products",
        "GET /api/stores/{slug}/catalog/products/{productId:guid}",

        // Public rate-limited order tracking
        "POST /api/stores/{slug}/orders/track",

        // Store authentication and pre-auth MFA challenge endpoints
        "POST /api/stores/{slug}/auth/register",
        "POST /api/stores/{slug}/merchant/auth/accept-invitation",
        "POST /api/stores/{slug}/auth/login",
        "POST /api/stores/{slug}/merchant/auth/login",
        "GET /api/stores/{slug}/merchant/auth/mfa/challenge",
        "POST /api/stores/{slug}/merchant/auth/mfa/enroll/setup",
        "POST /api/stores/{slug}/merchant/auth/mfa/enroll/verify",
        "POST /api/stores/{slug}/merchant/auth/mfa/verify",
        "POST /api/stores/{slug}/merchant/auth/mfa/cancel",
        "POST /api/companies/{companySlug}/auth/login",
        "POST /api/stores/{slug}/auth/forgot-password",
        "POST /api/stores/{slug}/auth/reset-password",
        "POST /api/stores/{slug}/auth/confirm-email",
        "POST /api/stores/{slug}/auth/resend-confirmation",
        "GET /api/stores/{slug}/auth/mfa/challenge",
        "POST /api/stores/{slug}/auth/mfa/enroll/setup",
        "POST /api/stores/{slug}/auth/mfa/enroll/verify",
        "POST /api/stores/{slug}/auth/mfa/verify",
        "POST /api/stores/{slug}/auth/mfa/cancel",

        // Platform authentication endpoints
        "POST /api/platform/auth/login",
        "POST /api/platform/auth/forgot-password",
        "POST /api/platform/auth/reset-password",
        "POST /api/platform/auth/confirm-email",
        "POST /api/platform/auth/resend-confirmation",

        // External webhook verified by shared secret inside the handler
        "POST /api/webhooks/email/brevo"
    };

    private static readonly Dictionary<string, string> ExpectedPlatformAuthPolicies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["POST /api/platform/auth/logout"] = "PlatformAdminEnrollment",
        ["GET /api/platform/auth/me"] = "PlatformAdminEnrollment",
        ["POST /api/platform/auth/change-password"] = "PlatformAdminEnrollment",
        ["GET /api/platform/auth/sessions"] = "PlatformAdminEnrollment",
        ["POST /api/platform/auth/sessions/revoke-all"] = "PlatformAdminEnrollment",
        ["POST /api/platform/auth/2fa/setup"] = "PlatformAdminEnrollment",
        ["POST /api/platform/auth/2fa/enable"] = "PlatformAdminEnrollment",
        ["POST /api/platform/auth/2fa/replace/setup"] = "PlatformAdmin",
        ["POST /api/platform/auth/2fa/replace/confirm"] = "PlatformAdmin",
        ["POST /api/platform/auth/2fa/disable"] = "PlatformAdmin",
        ["POST /api/platform/auth/2fa/recovery-codes"] = "PlatformAdmin"
    };

    private static readonly HashSet<string> ExpectedAuthenticatedMerchantAuthRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        "POST /api/stores/{slug}/merchant/auth/logout",
        "GET /api/stores/{slug}/merchant/auth/me",
        "POST /api/stores/{slug}/merchant/auth/change-password",
        "GET /api/stores/{slug}/merchant/auth/sessions",
        "POST /api/stores/{slug}/merchant/auth/sessions/revoke-all",
        "POST /api/stores/{slug}/merchant/auth/2fa/setup",
        "POST /api/stores/{slug}/merchant/auth/2fa/enable",
        "POST /api/stores/{slug}/merchant/auth/2fa/replace/setup",
        "POST /api/stores/{slug}/merchant/auth/2fa/replace/confirm",
        "POST /api/stores/{slug}/merchant/auth/2fa/disable",
        "POST /api/stores/{slug}/merchant/auth/2fa/recovery-codes"
    };

    private static readonly Dictionary<string, string> ExpectedAuthenticatedCompanyAuthRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["POST /api/companies/{companySlug}/auth/logout"] = "MerchantOwner",
        ["GET /api/companies/{companySlug}/auth/me"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/change-password"] = "MerchantOwner",
        ["GET /api/companies/{companySlug}/auth/sessions"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/sessions/revoke-all"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/2fa/setup"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/2fa/enable"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/2fa/replace/setup"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/2fa/replace/confirm"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/2fa/disable"] = "MerchantOwner",
        ["POST /api/companies/{companySlug}/auth/2fa/recovery-codes"] = "MerchantOwner"
    };

    private static readonly HashSet<string> ExpectedAuthenticatedStoreAuthRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        "POST /api/stores/{slug}/auth/logout",
        "GET /api/stores/{slug}/auth/me",
        "POST /api/stores/{slug}/auth/change-password",
        "GET /api/stores/{slug}/auth/sessions",
        "POST /api/stores/{slug}/auth/sessions/revoke-all",
        "POST /api/stores/{slug}/auth/2fa/setup",
        "POST /api/stores/{slug}/auth/2fa/enable",
        "POST /api/stores/{slug}/auth/2fa/replace/setup",
        "POST /api/stores/{slug}/auth/2fa/replace/confirm",
        "POST /api/stores/{slug}/auth/2fa/disable",
        "POST /api/stores/{slug}/auth/2fa/recovery-codes"
    };

    private readonly CatalogSqlTestFixture _fixture;

    public EndpointAuthorizationInventoryTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AllProductHostApiEndpoints_EnforceExpectedAuthorizationPoliciesAndAnonymousAllowlist()
    {
        await using var scope = _fixture.CreateAsyncScope();
        var endpointDataSource = scope.ServiceProvider.GetRequiredService<EndpointDataSource>();

        var routeEndpoints = endpointDataSource.Endpoints
            .OfType<RouteEndpoint>()
            .ToArray();

        Assert.NotEmpty(routeEndpoints);

        var seenAnonymousRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPlatformAuthRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenAuthenticatedStoreAuthRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenAuthenticatedMerchantAuthRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenAuthenticatedCompanyAuthRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unexpectedAnonymous = new List<string>();
        var missingHttpMethods = new List<string>();
        var policyViolations = new List<string>();
        var unclassifiedRoutes = new List<string>();
        var scopeViolations = new List<string>();
        var mfaCsrfViolations = new List<string>();
        var apiRouteCount = 0;
        var healthDetailsFound = false;

        foreach (var endpoint in routeEndpoints)
        {
            var rawPattern = endpoint.RoutePattern.RawText ?? string.Empty;
            var pattern = NormalizePattern(rawPattern);
            var httpMethods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                ?? Array.Empty<string>();

            var authData = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
            var policies = authData
                .Select(static d => d.Policy)
                .Where(static p => !string.IsNullOrWhiteSpace(p))
                .ToHashSet(StringComparer.Ordinal);
            var hasAuth = authData.Count > 0;
            var hasAllowAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;

            PortalKind? expectedPortalKind = null;
            if (pattern.StartsWith("/api/platform/", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pattern, "/health/ready/details", StringComparison.OrdinalIgnoreCase))
            {
                expectedPortalKind = PortalKind.Platform;
            }
            else if (pattern.StartsWith("/api/merchant-accounts/", StringComparison.OrdinalIgnoreCase) ||
                     pattern.StartsWith("/api/companies/", StringComparison.OrdinalIgnoreCase))
            {
                expectedPortalKind = PortalKind.Company;
            }
            else if (pattern.StartsWith("/api/stores/{slug}/merchant/", StringComparison.OrdinalIgnoreCase))
            {
                expectedPortalKind = PortalKind.Merchant;
            }
            else if (pattern.StartsWith("/api/stores/{slug}", StringComparison.OrdinalIgnoreCase))
            {
                expectedPortalKind = PortalKind.Storefront;
            }

            if (expectedPortalKind.HasValue)
            {
                var portalMetadata = endpoint.Metadata.GetMetadata<PortalKindMetadata>();
                if (portalMetadata is null || portalMetadata.Kind != expectedPortalKind.Value)
                {
                    scopeViolations.Add($"{pattern} must declare PortalKindMetadata({expectedPortalKind.Value}).");
                }
            }

            if (string.Equals(pattern, "/health/ready/details", StringComparison.OrdinalIgnoreCase))
            {
                healthDetailsFound = true;
                // MapHealthChecks is method-agnostic by ASP.NET Core convention, so enforce
                // PlatformAdmin and reject AllowAnonymous regardless of HTTP method.
                if (!hasAuth || !policies.Contains("PlatformAdmin") || hasAllowAnonymous)
                {
                    policyViolations.Add($"{pattern} must require policy 'PlatformAdmin' and must not allow anonymous access.");
                }
                continue;
            }

            if (!pattern.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // In ASP.NET Core, missing or empty HttpMethodMetadata means the endpoint matches any HTTP verb.
            if (httpMethods.Count == 0)
            {
                missingHttpMethods.Add(pattern);
                continue;
            }

            foreach (var method in httpMethods)
            {
                apiRouteCount++;
                var key = $"{method.ToUpperInvariant()} {pattern}";

                if (!hasAuth || hasAllowAnonymous)
                {
                    if (ExpectedAnonymousApiRoutes.Contains(key))
                    {
                        seenAnonymousRoutes.Add(key);
                    }
                    else
                    {
                        unexpectedAnonymous.Add(key);
                    }
                }

                // Explicit policy classification for every API route.
                if (pattern.StartsWith("/api/stores/{slug}/merchant/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    if (ExpectedAuthenticatedMerchantAuthRoutes.Contains(key))
                    {
                        seenAuthenticatedMerchantAuthRoutes.Add(key);
                        if (!hasAuth || hasAllowAnonymous)
                        {
                            policyViolations.Add($"{key} must require authentication and must not allow anonymous access.");
                        }
                    }
                    else if (!ExpectedAnonymousApiRoutes.Contains(key))
                    {
                        unclassifiedRoutes.Add(key);
                    }
                }
                else if (pattern.StartsWith("/api/stores/{slug}/merchant", StringComparison.OrdinalIgnoreCase))
                {
                    if (!hasAuth || !policies.Contains("MerchantPortal") || hasAllowAnonymous)
                    {
                        policyViolations.Add($"{key} must require policy 'MerchantPortal' and must not allow anonymous access.");
                    }
                }
                else if (pattern.StartsWith("/api/companies/{companySlug}/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    if (ExpectedAuthenticatedCompanyAuthRoutes.TryGetValue(key, out var expectedCompanyPolicy))
                    {
                        seenAuthenticatedCompanyAuthRoutes.Add(key);
                        if (!hasAuth || !policies.Contains(expectedCompanyPolicy) || hasAllowAnonymous)
                        {
                            policyViolations.Add($"{key} must require policy '{expectedCompanyPolicy}' and must not allow anonymous access.");
                        }
                    }
                    else if (!ExpectedAnonymousApiRoutes.Contains(key))
                    {
                        unclassifiedRoutes.Add(key);
                    }
                }
                else if (pattern.StartsWith("/api/merchant-accounts/{merchantAccountId:guid}", StringComparison.OrdinalIgnoreCase))
                {
                    if (!hasAuth || !policies.Contains("MerchantPortal") || hasAllowAnonymous)
                    {
                        policyViolations.Add($"{key} must require policy 'MerchantPortal' and must not allow anonymous access.");
                    }
                }
                else if (pattern.StartsWith("/api/stores/{slug}/saved-products", StringComparison.OrdinalIgnoreCase) ||
                         pattern.StartsWith("/api/stores/{slug}/cart", StringComparison.OrdinalIgnoreCase) ||
                         pattern.StartsWith("/api/stores/{slug}/checkout", StringComparison.OrdinalIgnoreCase) ||
                         (pattern.StartsWith("/api/stores/{slug}/orders", StringComparison.OrdinalIgnoreCase) &&
                          !string.Equals(key, "POST /api/stores/{slug}/orders/track", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!hasAuth || !policies.Contains("Customer") || hasAllowAnonymous)
                    {
                        policyViolations.Add($"{key} must require policy 'Customer' and must not allow anonymous access.");
                    }
                }
                else if (pattern.StartsWith("/api/platform/", StringComparison.OrdinalIgnoreCase) &&
                         !pattern.StartsWith("/api/platform/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    if (!hasAuth || !policies.Contains("PlatformAdmin") || hasAllowAnonymous)
                    {
                        policyViolations.Add($"{key} must require policy 'PlatformAdmin' and must not allow anonymous access.");
                    }
                }
                else if (ExpectedPlatformAuthPolicies.TryGetValue(key, out var expectedPlatformPolicy))
                {
                    seenPlatformAuthRoutes.Add(key);
                    if (!hasAuth || !policies.Contains(expectedPlatformPolicy) || hasAllowAnonymous)
                    {
                        policyViolations.Add($"{key} must require policy '{expectedPlatformPolicy}' and must not allow anonymous access.");
                    }
                }
                else if (ExpectedAuthenticatedStoreAuthRoutes.Contains(key))
                {
                    seenAuthenticatedStoreAuthRoutes.Add(key);
                    if (!hasAuth || hasAllowAnonymous)
                    {
                        policyViolations.Add($"{key} must require authentication and must not allow anonymous access.");
                    }
                }
                else if (!ExpectedAnonymousApiRoutes.Contains(key))
                {
                    unclassifiedRoutes.Add(key);
                }

                // Identity scope invariants on auth groups
                if (pattern.StartsWith("/api/stores/{slug}/merchant/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    var scopeMeta = endpoint.Metadata.GetMetadata<IdentityScopeMetadata>();
                    if (scopeMeta is null || scopeMeta.ScopeType != IdentityScopeType.Store)
                    {
                        scopeViolations.Add($"{key} must declare IdentityScopeMetadata(Store).");
                    }

                    if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) &&
                        pattern.StartsWith("/api/stores/{slug}/merchant/auth/mfa/", StringComparison.OrdinalIgnoreCase) &&
                        endpoint.Metadata.GetMetadata<PreAuthMfaCsrfMetadata>() is null)
                    {
                        mfaCsrfViolations.Add($"{key} must declare PreAuthMfaCsrfMetadata.");
                    }
                }
                else if (pattern.StartsWith("/api/companies/{companySlug}/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    var scopeMeta = endpoint.Metadata.GetMetadata<IdentityScopeMetadata>();
                    if (scopeMeta is null || scopeMeta.ScopeType != IdentityScopeType.Company)
                    {
                        scopeViolations.Add($"{key} must declare IdentityScopeMetadata(Company).");
                    }
                }
                else if (pattern.StartsWith("/api/stores/{slug}/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    var scopeMeta = endpoint.Metadata.GetMetadata<IdentityScopeMetadata>();
                    if (scopeMeta is null || scopeMeta.ScopeType != IdentityScopeType.Store)
                    {
                        scopeViolations.Add($"{key} must declare IdentityScopeMetadata(Store).");
                    }

                    if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) &&
                        pattern.StartsWith("/api/stores/{slug}/auth/mfa/", StringComparison.OrdinalIgnoreCase) &&
                        endpoint.Metadata.GetMetadata<PreAuthMfaCsrfMetadata>() is null)
                    {
                        mfaCsrfViolations.Add($"{key} must declare PreAuthMfaCsrfMetadata.");
                    }
                }
                else if (pattern.StartsWith("/api/platform/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    var scopeMeta = endpoint.Metadata.GetMetadata<IdentityScopeMetadata>();
                    if (scopeMeta is null || scopeMeta.ScopeType != IdentityScopeType.Platform)
                    {
                        scopeViolations.Add($"{key} must declare IdentityScopeMetadata(Platform).");
                    }
                }
            }
        }

        var staleAnonymous = ExpectedAnonymousApiRoutes
            .Except(seenAnonymousRoutes, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var stalePlatformAuth = ExpectedPlatformAuthPolicies.Keys
            .Except(seenPlatformAuthRoutes, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var staleStoreAuth = ExpectedAuthenticatedStoreAuthRoutes
            .Except(seenAuthenticatedStoreAuthRoutes, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var staleMerchantAuth = ExpectedAuthenticatedMerchantAuthRoutes
            .Except(seenAuthenticatedMerchantAuthRoutes, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var staleCompanyAuth = ExpectedAuthenticatedCompanyAuthRoutes.Keys
            .Except(seenAuthenticatedCompanyAuthRoutes, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.True(healthDetailsFound, "Expected /health/ready/details endpoint to be mapped.");
        Assert.True(apiRouteCount >= 80, $"Expected full API inventory (>= 80 operations), found {apiRouteCount}.");
        Assert.True(
            missingHttpMethods.Count == 0,
            $"API or sensitive health endpoints missing explicit HTTP methods:\n{string.Join('\n', missingHttpMethods.OrderBy(static x => x, StringComparer.OrdinalIgnoreCase))}");
        Assert.True(
            unexpectedAnonymous.Count == 0,
            $"Unreviewed anonymous API endpoints found:\n{string.Join('\n', unexpectedAnonymous.OrderBy(static x => x, StringComparer.OrdinalIgnoreCase))}");
        Assert.True(
            staleAnonymous.Length == 0,
            $"Stale entries in ExpectedAnonymousApiRoutes:\n{string.Join('\n', staleAnonymous)}");
        Assert.True(
            stalePlatformAuth.Length == 0,
            $"Stale entries in ExpectedPlatformAuthPolicies:\n{string.Join('\n', stalePlatformAuth)}");
        Assert.True(
            staleStoreAuth.Length == 0,
            $"Stale entries in ExpectedAuthenticatedStoreAuthRoutes:\n{string.Join('\n', staleStoreAuth)}");
        Assert.True(
            staleMerchantAuth.Length == 0,
            $"Stale entries in ExpectedAuthenticatedMerchantAuthRoutes:\n{string.Join('\n', staleMerchantAuth)}");
        Assert.True(
            staleCompanyAuth.Length == 0,
            $"Stale entries in ExpectedAuthenticatedCompanyAuthRoutes:\n{string.Join('\n', staleCompanyAuth)}");
        Assert.True(
            unclassifiedRoutes.Count == 0,
            $"Authenticated API endpoints without an explicit expected policy classification:\n{string.Join('\n', unclassifiedRoutes.OrderBy(static x => x, StringComparer.OrdinalIgnoreCase))}");
        Assert.True(
            policyViolations.Count == 0,
            $"Authorization policy violations found:\n{string.Join('\n', policyViolations)}");
        Assert.True(
            scopeViolations.Count == 0,
            $"Identity scope metadata violations found:\n{string.Join('\n', scopeViolations)}");
        Assert.True(
            mfaCsrfViolations.Count == 0,
            $"Pre-auth MFA CSRF metadata violations found:\n{string.Join('\n', mfaCsrfViolations)}");
    }

    private static string NormalizePattern(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "/";
        }

        var normalized = raw.StartsWith('/') ? raw : "/" + raw;
        return normalized.Length > 1 ? normalized.TrimEnd('/') : normalized;
    }
}
