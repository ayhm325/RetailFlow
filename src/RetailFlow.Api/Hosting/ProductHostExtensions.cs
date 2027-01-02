using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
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

        services.Configure<PortalOriginsOptions>(configuration.GetSection(PortalOriginsOptions.SectionName));
        services.AddSingleton<IValidateOptions<PortalOriginsOptions>, PortalOriginsOptionsValidator>();
        services.AddOptions<PortalOriginsOptions>().ValidateOnStart();
        services.AddScoped<IAuthorizationHandler, PortalKindAuthorizationHandler>();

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
            .AddPolicy("Customer", policy =>
            {
                policy.RequireRole(nameof(AppRole.Customer));
                policy.AddRequirements(new PortalKindRequirement());
            })
            .AddPolicy("PlatformAdminEnrollment", policy =>
            {
                policy.RequireRole(nameof(AppRole.PlatformAdmin));
                policy.AddRequirements(new PortalKindRequirement());
            });

        services.AddHttpContextAccessor();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, RetailFlowAuthorizationResultHandler>();
        services.AddScoped<RetailFlow.Api.Merchant.MerchantAuthorizationCache>();
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, RetailFlow.Api.Merchant.StoreOperationAuthHandler>();
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, RetailFlow.Api.Merchant.MerchantAccountAuthHandler>();

        services.AddOptions<Microsoft.AspNetCore.Authorization.AuthorizationOptions>()
            .Configure<IOptions<PlatformSecurityOptions>>((options, platformSecurity) =>
            {
                options.DefaultPolicy = new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .AddRequirements(new PortalKindRequirement())
                    .Build();

                options.AddPolicy("MerchantPortal", policy =>
                {
                    // Dual-actor-safe: do NOT reject Customer role; Customer-only users fail Layer 3 with 403.
                    policy.RequireAuthenticatedUser();
                    policy.AddRequirements(new PortalKindRequirement());
                    policy.RequireAssertion(context => !context.User.IsInRole(nameof(AppRole.PlatformAdmin)));
                    if (platformSecurity.Value.RequireMerchantMfa)
                    {
                        policy.RequireClaim("mfa_enrolled", "true");
                        policy.RequireClaim("amr", "mfa");
                    }
                });

                options.AddPolicy("MerchantOwner", policy =>
                {
                    policy.RequireRole(nameof(AppRole.MerchantOwner));
                    policy.AddRequirements(new PortalKindRequirement());
                    if (platformSecurity.Value.RequireMerchantMfa)
                    {
                        policy.RequireClaim("mfa_enrolled", "true");
                        policy.RequireClaim("amr", "mfa");
                    }
                });

                options.AddPolicy("PlatformAdmin", policy =>
                {
                    policy.RequireRole(nameof(AppRole.PlatformAdmin));
                    policy.AddRequirements(new PortalKindRequirement());
                    if (platformSecurity.Value.RequireAdminMfa)
                    {
                        policy.RequireClaim("mfa_enrolled", "true");
                        policy.RequireClaim("amr", "mfa");
                    }
                });

                // D-03: Scoped platform role policies (PlatformSuperAdmin, PlatformOperations,
                // PlatformSecurity, PlatformSupport) are retired. PlatformAdmin is the sole
                // comprehensive platform authorization policy.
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
