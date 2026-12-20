using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.Auth;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Exhaustively inventories every mapped Product Host route via <see cref="EndpointDataSource"/>
/// and enforces explicit authorization policies, identity scope metadata, and an exact
/// allowlist of intentionally anonymous endpoints.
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
        "POST /api/stores/{slug}/auth/accept-invitation",
        "POST /api/stores/{slug}/auth/login",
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
        var unexpectedAnonymous = new List<string>();
        var policyViolations = new List<string>();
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

            if (string.Equals(pattern, "/health/ready/details", StringComparison.OrdinalIgnoreCase))
            {
                healthDetailsFound = true;
                if (!hasAuth || !policies.Contains("PlatformAdmin"))
                {
                    policyViolations.Add($"GET {pattern} must require policy 'PlatformAdmin'.");
                }
                continue;
            }

            if (!pattern.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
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

                // Group policy invariants
                if (pattern.StartsWith("/api/stores/{slug}/merchant", StringComparison.OrdinalIgnoreCase))
                {
                    if (!hasAuth || !policies.Contains("MerchantOwner"))
                    {
                        policyViolations.Add($"{key} must require policy 'MerchantOwner'.");
                    }
                }
                else if (pattern.StartsWith("/api/stores/{slug}/saved-products", StringComparison.OrdinalIgnoreCase) ||
                         pattern.StartsWith("/api/stores/{slug}/cart", StringComparison.OrdinalIgnoreCase) ||
                         pattern.StartsWith("/api/stores/{slug}/checkout", StringComparison.OrdinalIgnoreCase) ||
                         (pattern.StartsWith("/api/stores/{slug}/orders", StringComparison.OrdinalIgnoreCase) &&
                          !string.Equals(key, "POST /api/stores/{slug}/orders/track", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!hasAuth || !policies.Contains("Customer"))
                    {
                        policyViolations.Add($"{key} must require policy 'Customer'.");
                    }
                }
                else if (pattern.StartsWith("/api/platform/", StringComparison.OrdinalIgnoreCase) &&
                         !pattern.StartsWith("/api/platform/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    if (!hasAuth || !policies.Contains("PlatformAdmin"))
                    {
                        policyViolations.Add($"{key} must require policy 'PlatformAdmin'.");
                    }
                }

                // Identity scope invariants on auth groups
                if (pattern.StartsWith("/api/stores/{slug}/auth/", StringComparison.OrdinalIgnoreCase))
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

        Assert.True(healthDetailsFound, "Expected /health/ready/details endpoint to be mapped.");
        Assert.True(apiRouteCount >= 80, $"Expected full API inventory (>= 80 operations), found {apiRouteCount}.");
        Assert.True(
            unexpectedAnonymous.Count == 0,
            $"Unreviewed anonymous API endpoints found:\n{string.Join('\n', unexpectedAnonymous.OrderBy(static x => x, StringComparer.OrdinalIgnoreCase))}");
        Assert.True(
            staleAnonymous.Length == 0,
            $"Stale entries in ExpectedAnonymousApiRoutes:\n{string.Join('\n', staleAnonymous)}");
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
