using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.Options;

using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Auth;

public enum PortalKind
{
    Platform = 1,
    Company = 2,
    Merchant = 3,
    Storefront = 4
}

public sealed record PortalKindMetadata(PortalKind Kind);

public sealed class PortalOriginsOptions
{
    public const string SectionName = "PortalOrigins";
    public string Platform { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Merchant { get; set; } = string.Empty;
    public string Storefront { get; set; } = string.Empty;

    public string GetHost(PortalKind kind) => kind switch
    {
        PortalKind.Platform => Platform,
        PortalKind.Company => Company,
        PortalKind.Merchant => Merchant,
        PortalKind.Storefront => Storefront,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown portal kind.")
    };

    public bool HasAnyValue =>
        !string.IsNullOrWhiteSpace(Platform) ||
        !string.IsNullOrWhiteSpace(Company) ||
        !string.IsNullOrWhiteSpace(Merchant) ||
        !string.IsNullOrWhiteSpace(Storefront);

    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(Platform) &&
        !string.IsNullOrWhiteSpace(Company) &&
        !string.IsNullOrWhiteSpace(Merchant) &&
        !string.IsNullOrWhiteSpace(Storefront);
}

public static class PortalOriginContract
{
    public static string ClaimValue(PortalKind kind) => kind switch
    {
        PortalKind.Platform => "platform",
        PortalKind.Company => "company",
        PortalKind.Merchant => "merchant",
        PortalKind.Storefront => "storefront",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown portal kind.")
    };

    public static PortalKind For(IdentityCategory category) => category switch
    {
        IdentityCategory.PlatformAdmin => PortalKind.Platform,
        IdentityCategory.FoundingOwner => PortalKind.Company,
        IdentityCategory.StoreManager or IdentityCategory.StoreStaff => PortalKind.Merchant,
        IdentityCategory.Customer => PortalKind.Storefront,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unsupported IdentityCategory.")
    };

    public static bool TryResolve(string host, PortalOriginsOptions options, out PortalKind kind)
    {
        ArgumentNullException.ThrowIfNull(options);
        kind = default;
        if (!options.IsComplete || string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        foreach (var candidate in Enum.GetValues<PortalKind>())
        {
            if (string.Equals(host, options.GetHost(candidate), StringComparison.OrdinalIgnoreCase))
            {
                kind = candidate;
                return true;
            }
        }

        return false;
    }

    public static bool IsHostForCategory(
        string host,
        IdentityCategory category,
        PortalOriginsOptions options,
        bool isDevelopment)
    {
        if (!options.IsComplete)
        {
            return isDevelopment && !options.HasAnyValue;
        }

        return TryResolve(host, options, out var actual) && actual == For(category);
    }

    public static bool IsHostForClaim(
        string host,
        string? portalClaim,
        PortalOriginsOptions options,
        bool isDevelopment)
    {
        if (!options.IsComplete)
        {
            return isDevelopment && !options.HasAnyValue;
        }

        return TryResolve(host, options, out var actual) &&
               string.Equals(ClaimValue(actual), portalClaim, StringComparison.Ordinal);
    }

    public static bool IsValidDnsHostname(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !string.Equals(value, value.Trim(), StringComparison.Ordinal))
        {
            return false;
        }

        var host = value.Trim();
        return host.Length <= 253 &&
               host.Contains('.') &&
               !host.EndsWith('.') &&
               !host.Contains(':') &&
               !host.Contains('/') &&
               !host.Contains('*') &&
               !host.Any(char.IsWhiteSpace) &&
               Uri.CheckHostName(host) == UriHostNameType.Dns;
    }
}

public sealed class PortalOriginsOptionsValidator(
    IHostEnvironment environment,
    IConfiguration configuration) : IValidateOptions<PortalOriginsOptions>
{
    public ValidateOptionsResult Validate(string? name, PortalOriginsOptions options)
    {
        if (environment.IsDevelopment() && !options.HasAnyValue)
        {
            return ValidateOptionsResult.Success;
        }

        if (!options.IsComplete)
        {
            return ValidateOptionsResult.Fail(
                "PortalOrigins must define Platform, Company, Merchant, and Storefront hostnames outside Development.");
        }

        var hosts = Enum.GetValues<PortalKind>().Select(options.GetHost).ToArray();
        foreach (var host in hosts)
        {
            if (!PortalOriginContract.IsValidDnsHostname(host))
            {
                return ValidateOptionsResult.Fail(
                    $"PortalOrigins contains invalid DNS hostname '{host}'. Configure an exact hostname without scheme, port, path, wildcard, or trailing dot.");
            }
        }

        if (hosts.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4)
        {
            return ValidateOptionsResult.Fail("PortalOrigins hostnames must be four distinct DNS names.");
        }

        var expectedLabels = new Dictionary<PortalKind, string>
        {
            [PortalKind.Platform] = "platform",
            [PortalKind.Company] = "company",
            [PortalKind.Merchant] = "merchant",
            [PortalKind.Storefront] = "storefront"
        };
        foreach (var (kind, label) in expectedLabels)
        {
            var actualLabel = options.GetHost(kind).Split('.', 2)[0];
            if (!string.Equals(actualLabel, label, StringComparison.OrdinalIgnoreCase))
            {
                return ValidateOptionsResult.Fail($"PortalOrigins:{kind} hostname must begin with '{label}.'.");
            }
        }

        var allowedHosts = (configuration["AllowedHosts"] ?? string.Empty)
            .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (allowedHosts.Length == 0 || allowedHosts.Any(static host => host.Contains('*')))
        {
            return ValidateOptionsResult.Fail("AllowedHosts must contain the four exact PortalOrigins hostnames and no wildcard.");
        }

        var allowed = allowedHosts.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (allowed.Count != 4 || !allowed.SetEquals(hosts))
        {
            return ValidateOptionsResult.Fail(
                "AllowedHosts must contain exactly the four PortalOrigins hostnames and no additional entries.");
        }

        return ValidateOptionsResult.Success;
    }
}

public sealed class PortalKindRequirement : IAuthorizationRequirement
{
}

public sealed class PortalKindAuthorizationHandler(
    IHttpContextAccessor httpContextAccessor,
    IOptions<PortalOriginsOptions> origins,
    IHostEnvironment environment) : AuthorizationHandler<PortalKindRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PortalKindRequirement requirement)
    {
        var httpContext = httpContextAccessor.HttpContext;
        var metadata = httpContext?.GetEndpoint()?.Metadata.GetMetadata<PortalKindMetadata>();
        if (httpContext is null || metadata is null)
        {
            return Task.CompletedTask;
        }

        var claims = context.User.FindAll(IdentityPortalClaim.ClaimType).ToArray();
        if (claims.Length != 1 ||
            !string.Equals(claims[0].Value, PortalOriginContract.ClaimValue(metadata.Kind), StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        if (origins.Value.IsComplete &&
            (!PortalOriginContract.TryResolve(httpContext.Request.Host.Host, origins.Value, out var actual) ||
             actual != metadata.Kind))
        {
            return Task.CompletedTask;
        }

        if (!origins.Value.IsComplete && !environment.IsDevelopment())
        {
            return Task.CompletedTask;
        }

        context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Rejects unknown Host headers and ensures each endpoint is reached only on its designated portal host.
/// X-Forwarded-Host is intentionally not consumed: the trusted proxy forwards the canonical Host header.
/// </summary>
public sealed class PortalHostBoundaryMiddleware(
    RequestDelegate next,
    IOptions<PortalOriginsOptions> origins,
    IHostEnvironment environment)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!origins.Value.IsComplete && environment.IsDevelopment() && !origins.Value.HasAnyValue)
        {
            await next(context);
            return;
        }

        if (!PortalOriginContract.TryResolve(context.Request.Host.Host, origins.Value, out var actualPortal))
        {
            await RejectAsync(context, "Unknown Host", "The request Host is not one of the four configured portal hostnames.");
            return;
        }

        var endpointPortal = context.GetEndpoint()?.Metadata.GetMetadata<PortalKindMetadata>();
        if (endpointPortal is not null && endpointPortal.Kind != actualPortal)
        {
            await RejectAsync(context, "Portal Host Mismatch", "This endpoint is not available on the requested portal hostname.");
            return;
        }

        context.Items[typeof(PortalKindMetadata)] = actualPortal;
        await next(context);
    }

    private static async Task RejectAsync(HttpContext context, string title, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status421MisdirectedRequest,
            Title = title,
            Detail = detail
        });
    }
}
