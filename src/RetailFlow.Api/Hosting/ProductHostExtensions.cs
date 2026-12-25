using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using RetailFlow.Api.Auth;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Infrastructure composition and HTTP pipeline extensions for the RetailFlow Product Host.
/// </summary>
public static partial class ProductHostExtensions
{
    public const long DefaultMaxRequestBodyBytes = 1_048_576; // 1 MiB for JSON API payloads

    public static IServiceCollection AddProductHostInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.AddProblemDetails();
        services.AddExceptionHandler<RetailFlowExceptionHandler>();
        services.Configure<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>(options =>
        {
            options.Limits.MaxRequestBodySize = DefaultMaxRequestBodyBytes;
        });
        services.AddOpenApi();

        services.AddRetailFlowDataProtection(configuration, environment);

        services.Configure<PlatformSecurityOptions>(configuration.GetSection("PlatformSecurity"));
        services.AddSingleton<IValidateOptions<PlatformSecurityOptions>>(
            _ => new PlatformSecurityOptionsValidator(environment));
        services.AddOptions<PlatformSecurityOptions>().ValidateOnStart();
        services.AddRetailFlowObservability(configuration, environment);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITicketStore, SqlSessionTicketStore>();
        services.AddScoped<RetailFlowCookieEvents>();
        services.AddHostedService<MaintenanceBackgroundService>();
        services.AddHostedService<EmailOutboxBackgroundService>();
        services.AddHostedService<EmailOutboxRetentionBackgroundService>();
        services.AddHostedService<MerchantNotificationOutboxBackgroundService>();
        services.AddHostedService<PlatformBootstrapHostedService>();
        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, options =>
            {
                options.Cookie.Name = "__Host-RetailFlow.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
                options.SlidingExpiration = true;
                options.ExpireTimeSpan = TimeSpan.FromHours(12);
                options.EventsType = typeof(RetailFlowCookieEvents);
            })
            .AddCookie(IdentityConstants.ExternalScheme, options =>
            {
                options.Cookie.Name = "__Host-RetailFlow.External";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
            })
            .AddCookie(IdentityConstants.TwoFactorRememberMeScheme, options =>
            {
                options.Cookie.Name = "__Host-RetailFlow.TwoFactorRememberMe";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
            });

        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<ITicketStore>((options, ticketStore) => options.SessionStore = ticketStore);

        services.AddTransient<RetailFlowCookieAuthenticationHandler>();
        services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(options =>
        {
            if (options.SchemeMap.TryGetValue(IdentityConstants.ApplicationScheme, out var appScheme))
            {
                appScheme.HandlerType = typeof(RetailFlowCookieAuthenticationHandler);
            }
        });

        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.Zero;
            options.OnRefreshingPrincipal = context =>
            {
                var currentHadMfa = context.CurrentPrincipal?.HasClaim("amr", "mfa") == true;
                var newIsEnrolled = string.Equals(
                    context.NewPrincipal?.FindFirstValue("mfa_enrolled"),
                    "true",
                    StringComparison.Ordinal);

                if (currentHadMfa &&
                    newIsEnrolled &&
                    context.NewPrincipal?.Identity is ClaimsIdentity newIdentity &&
                    !newIdentity.HasClaim("amr", "mfa"))
                {
                    newIdentity.AddClaim(new Claim("amr", "mfa"));
                }

                return Task.CompletedTask;
            };
        });

        services.AddAuthorizationBuilder()
            .AddPolicy("Customer", policy => policy.RequireRole(nameof(AppRole.Customer)))
            .AddPolicy("PlatformAdminEnrollment", policy => policy.RequireRole(nameof(AppRole.PlatformAdmin)));

        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, RetailFlowAuthorizationResultHandler>();

        services.AddOptions<Microsoft.AspNetCore.Authorization.AuthorizationOptions>()
            .Configure<IOptions<PlatformSecurityOptions>>((options, platformSecurity) =>
            {
                options.AddPolicy("MerchantOwner", policy =>
                {
                    policy.RequireRole(nameof(AppRole.MerchantOwner));
                    if (platformSecurity.Value.RequireMerchantMfa)
                    {
                        policy.RequireClaim("mfa_enrolled", "true");
                        policy.RequireClaim("amr", "mfa");
                    }
                });

                options.AddPolicy("PlatformAdmin", policy =>
                {
                    policy.RequireRole(nameof(AppRole.PlatformAdmin));
                    if (platformSecurity.Value.RequireAdminMfa)
                    {
                        policy.RequireClaim("mfa_enrolled", "true");
                        policy.RequireClaim("amr", "mfa");
                    }
                });

                void ConfigureScopedPlatformPolicy(string policyName, params string[] allowedRoles)
                {
                    options.AddPolicy(policyName, policy =>
                    {
                        policy.RequireRole(allowedRoles);
                        if (platformSecurity.Value.RequireAdminMfa)
                        {
                            policy.RequireClaim("mfa_enrolled", "true");
                            policy.RequireClaim("amr", "mfa");
                        }
                    });
                }

                // Legacy PlatformAdmin accounts remain authorized across all scoped Platform RBAC policies.
                ConfigureScopedPlatformPolicy(
                    IdentityRoleNames.PlatformSuperAdmin,
                    IdentityRoleNames.PlatformSuperAdmin,
                    IdentityRoleNames.PlatformAdmin);

                ConfigureScopedPlatformPolicy(
                    IdentityRoleNames.PlatformOperations,
                    IdentityRoleNames.PlatformOperations,
                    IdentityRoleNames.PlatformSuperAdmin,
                    IdentityRoleNames.PlatformAdmin);

                ConfigureScopedPlatformPolicy(
                    IdentityRoleNames.PlatformSecurity,
                    IdentityRoleNames.PlatformSecurity,
                    IdentityRoleNames.PlatformSuperAdmin,
                    IdentityRoleNames.PlatformAdmin);

                ConfigureScopedPlatformPolicy(
                    IdentityRoleNames.PlatformSupport,
                    IdentityRoleNames.PlatformSupport,
                    IdentityRoleNames.PlatformOperations,
                    IdentityRoleNames.PlatformSecurity,
                    IdentityRoleNames.PlatformSuperAdmin,
                    IdentityRoleNames.PlatformAdmin);
            });

        ConfigureForwardedHeaders(services, configuration);
        ConfigureRateLimiting(services, configuration, environment);

        services.Configure<PlatformAuditLogPermissionOptions>(options =>
        {
            configuration.GetSection(PlatformAuditLogPermissionOptions.SectionName).Bind(options);
            if (environment.IsDevelopment() &&
                configuration[$"{PlatformAuditLogPermissionOptions.SectionName}:RequireAppendOnlyPermissions"] is null)
            {
                options.RequireAppendOnlyPermissions = false;
            }
        });
        services.AddSingleton<IValidateOptions<PlatformAuditLogPermissionOptions>>(
            _ => new PlatformAuditLogPermissionOptionsValidator(environment));
        services.AddOptions<PlatformAuditLogPermissionOptions>().ValidateOnStart();
        services.AddSingleton<PlatformAuditLogPermissionGateState>();
        services.AddScoped<PlatformAuditLogPermissionVerifier>();
        services.AddHostedService<PlatformAuditLogPermissionMonitorService>();

        services.AddHealthChecks()
            .AddCheck<DatabaseReadinessHealthCheck>(
                "database",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready"],
                timeout: TimeSpan.FromSeconds(5))
            .AddCheck<PlatformAuditLogPermissionHealthCheck>(
                "platform_audit_log_permissions",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready"],
                timeout: TimeSpan.FromSeconds(5))
            .AddCheck<EmailOutboxHealthCheck>(
                "email_outbox",
                failureStatus: HealthStatus.Degraded,
                tags: ["ready"],
                timeout: TimeSpan.FromSeconds(5))
            .AddCheck<RedisRateLimiterHealthCheck>(
                "redis_rate_limiter",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready"],
                timeout: TimeSpan.FromSeconds(5));

        services.AddSingleton<IValidateOptions<HostFilteringOptions>>(
            _ => new HostFilteringAllowedHostsValidator(environment));

        services
            .AddOptions<HostFilteringOptions>()
            .ValidateOnStart();

        return services;
    }
}
