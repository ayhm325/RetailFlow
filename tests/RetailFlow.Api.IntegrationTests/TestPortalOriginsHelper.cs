using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Auth;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Test-only helper for non-Development integration test hosts that must supply
/// valid four-portal hostnames and matching AllowedHosts, and create HttpClient
/// instances whose BaseAddress targets the intended portal origin.
/// Never referenced by Product Host source code.
/// </summary>
internal static class TestPortalOriginsHelper
{
    public const string PlatformHost = "platform.example.com";
    public const string CompanyHost = "company.example.com";
    public const string MerchantHost = "merchant.example.com";
    public const string StorefrontHost = "storefront.example.com";

    public const string DefaultAllowedHosts =
        "platform.example.com;company.example.com;merchant.example.com;storefront.example.com";

    /// <summary>
    /// Explicitly applies the four-portal hostnames and matching AllowedHosts,
    /// overwriting any legacy single-host AllowedHosts entry (such as "localhost" or "retail.example.com").
    /// Do NOT call this in negative-validation tests that intentionally test missing/invalid AllowedHosts or PortalOrigins.
    /// </summary>
    public static void ApplyDefaultPortalOrigins(IDictionary<string, string?> config)
    {
        ArgumentNullException.ThrowIfNull(config);

        config["AllowedHosts"] = DefaultAllowedHosts;
        config["PortalOrigins:Platform"] = PlatformHost;
        config["PortalOrigins:Company"] = CompanyHost;
        config["PortalOrigins:Merchant"] = MerchantHost;
        config["PortalOrigins:Storefront"] = StorefrontHost;
    }

    public static string GetHost(PortalKind portal) => portal switch
    {
        PortalKind.Platform => PlatformHost,
        PortalKind.Company => CompanyHost,
        PortalKind.Merchant => MerchantHost,
        PortalKind.Storefront => StorefrontHost,
        _ => throw new ArgumentOutOfRangeException(nameof(portal), portal, "Unsupported portal kind.")
    };

    public static Uri GetBaseUri(PortalKind portal) => new($"https://{GetHost(portal)}/");

    public static HttpClient CreatePortalClient(
        WebApplicationFactory<Program> factory,
        PortalKind portal,
        WebApplicationFactoryClientOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var effectiveOptions = options ?? new WebApplicationFactoryClientOptions();
        effectiveOptions.BaseAddress = GetBaseUri(portal);
        return factory.CreateClient(effectiveOptions);
    }

    public static DefaultHttpContext CreatePortalHttpContext(
        IServiceProvider requestServices,
        PortalKind portal)
    {
        ArgumentNullException.ThrowIfNull(requestServices);

        return new DefaultHttpContext
        {
            RequestServices = requestServices,
            Request =
            {
                Scheme = "https",
                Host = new HostString(GetHost(portal))
            }
        };
    }

    public static void AddPortalOriginsForTest(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(Options.Create(new PortalOriginsOptions
        {
            Platform = PlatformHost,
            Company = CompanyHost,
            Merchant = MerchantHost,
            Storefront = StorefrontHost
        }));
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment());
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "RetailFlow.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
