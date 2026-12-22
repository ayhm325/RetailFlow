using System.Net;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Hosting;

public static partial class ProductHostExtensions
{
    private static void ConfigureForwardedHeaders(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<ForwardedHeadersSettings>(configuration.GetSection("ForwardedHeaders"));
        services.AddSingleton<IValidateOptions<ForwardedHeadersSettings>>(serviceProvider =>
            new ForwardedHeadersSettingsValidator(
                serviceProvider.GetRequiredService<IHostEnvironment>(),
                serviceProvider.GetRequiredService<IConfiguration>()));
        services.AddOptions<ForwardedHeadersSettings>().ValidateOnStart();
        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ForwardedHeadersSettings>>((options, fhSettings) =>
            {
                var cfg = fhSettings.Value;
                if (cfg.Enabled || cfg.KnownProxies.Length > 0 || cfg.KnownNetworks.Length > 0)
                {
                    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                    options.ForwardLimit = Math.Max(1, cfg.ForwardLimit);
                    options.RequireHeaderSymmetry = false;
                }

                foreach (var proxy in cfg.KnownProxies)
                {
                    if (IPAddress.TryParse(proxy, out var ip))
                    {
                        options.KnownProxies.Add(ip);
                    }
                }

                foreach (var network in cfg.KnownNetworks)
                {
                    if (System.Net.IPNetwork.TryParse(network, out var parsedNetwork))
                    {
                        options.KnownIPNetworks.Add(parsedNetwork);
                    }
                }
            });
    }

    private sealed class HostFilteringAllowedHostsValidator
        : IValidateOptions<HostFilteringOptions>
    {
        private readonly IHostEnvironment _environment;

        public HostFilteringAllowedHostsValidator(IHostEnvironment environment)
        {
            _environment = environment;
        }

        public ValidateOptionsResult Validate(
            string? name,
            HostFilteringOptions options)
        {
            if (_environment.IsDevelopment())
            {
                return ValidateOptionsResult.Success;
            }

            if (options.AllowedHosts is null || options.AllowedHosts.Count == 0)
            {
                return ValidateOptionsResult.Fail(
                    "AllowedHosts must be explicitly configured outside Development.");
            }

            foreach (var host in options.AllowedHosts)
            {
                if (string.IsNullOrWhiteSpace(host) ||
                    host.StartsWith('.') ||
                    host.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase) ||
                    host.Equals("[::]", StringComparison.OrdinalIgnoreCase) ||
                    host.Contains('*', StringComparison.Ordinal) ||
                    host.Contains('/', StringComparison.Ordinal) ||
                    host.Any(char.IsWhiteSpace))
                {
                    return ValidateOptionsResult.Fail(
                        $"AllowedHosts contains an invalid or unrestricted value '{host}' outside Development.");
                }
            }

            return ValidateOptionsResult.Success;
        }
    }

    private sealed class ForwardedHeadersSettings
    {
        public bool Enabled { get; set; }
        public int ForwardLimit { get; set; } = 1;
        public string[] KnownProxies { get; set; } = [];
        public string[] KnownNetworks { get; set; } = [];
    }

    private sealed class PlatformSecurityOptionsValidator(IHostEnvironment environment)
        : IValidateOptions<PlatformSecurityOptions>
    {
        public ValidateOptionsResult Validate(string? name, PlatformSecurityOptions options)
        {
            if (!environment.IsDevelopment() && (!options.RequireAdminMfa || !options.RequireMerchantMfa))
            {
                return ValidateOptionsResult.Fail(
                    "PlatformSecurity:RequireAdminMfa and PlatformSecurity:RequireMerchantMfa must be enabled outside Development and cannot be disabled.");
            }

            return ValidateOptionsResult.Success;
        }
    }

    private sealed class ForwardedHeadersSettingsValidator(
        IHostEnvironment environment,
        IConfiguration configuration) : IValidateOptions<ForwardedHeadersSettings>
    {
        public ValidateOptionsResult Validate(string? name, ForwardedHeadersSettings options)
        {
            if (!environment.IsDevelopment()
                && (IsEnabled(configuration["FORWARDEDHEADERS_ENABLED"])
                    || IsEnabled(configuration["ASPNETCORE_FORWARDEDHEADERS_ENABLED"])))
            {
                return ValidateOptionsResult.Fail(
                    "Automatic forwarded-header trust is disabled outside Development. " +
                    "Use ForwardedHeaders:Enabled with explicit KnownProxies or KnownNetworks.");
            }

            var forwardingEnabled = options.Enabled
                || options.KnownProxies.Length > 0
                || options.KnownNetworks.Length > 0;
            if (!environment.IsDevelopment()
                && forwardingEnabled
                && options.KnownProxies.Length == 0
                && options.KnownNetworks.Length == 0)
            {
                return ValidateOptionsResult.Fail(
                    "ForwardedHeaders:Enabled requires at least one explicit KnownProxies or KnownNetworks entry outside Development.");
            }

            if (options.ForwardLimit < 1)
            {
                return ValidateOptionsResult.Fail("ForwardedHeaders:ForwardLimit must be at least 1.");
            }

            foreach (var proxy in options.KnownProxies)
            {
                if (!IPAddress.TryParse(proxy, out _))
                {
                    return ValidateOptionsResult.Fail($"ForwardedHeaders:KnownProxies contains invalid IP '{proxy}'.");
                }
            }

            foreach (var network in options.KnownNetworks)
            {
                if (!System.Net.IPNetwork.TryParse(network, out _))
                {
                    return ValidateOptionsResult.Fail($"ForwardedHeaders:KnownNetworks contains invalid CIDR '{network}'.");
                }
            }

            return ValidateOptionsResult.Success;
        }

        private static bool IsEnabled(string? value) =>
            bool.TryParse(value, out var enabled) && enabled;
    }
}
