using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Finance;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Inventory;
using RetailFlow.Application.Notifications;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Returns;
using RetailFlow.Application.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Finance;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Notifications;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Returns;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRetailFlowInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IValidateOptions<RetailFlowDatabaseOptions>>(sp =>
            new RetailFlowDatabaseOptionsValidator(
                sp.GetRequiredService<IConfiguration>(),
                isDevelopment));

        services
            .AddOptions<RetailFlowDatabaseOptions>()
            .ValidateOnStart();

        services.AddDbContext<RetailFlowDbContext>((sp, options) =>
        {
            var resolvedConfig = sp.GetRequiredService<IConfiguration>();
            var connectionString = ConnectionStringResolver.ResolveRuntime(
                resolvedConfig,
                isDevelopment);

            options.UseSqlServer(connectionString);
        });

        services.Configure<EmailSettings>(configuration.GetSection("Email"));
        services.AddSingleton<IValidateOptions<EmailSettings>>(_ =>
            new EmailSettingsValidator(isDevelopment));
        services.AddOptions<EmailSettings>().ValidateOnStart();
        services.AddScoped<IEmailSuppressionStore, SqlEmailSuppressionStore>();
        services.AddScoped<SmtpEmailSender>();
        services.AddHttpClient<BrevoEmailSender>((sp, client) =>
        {
            var emailOpts = sp.GetRequiredService<IOptions<EmailSettings>>().Value;
            var baseUrl = string.IsNullOrWhiteSpace(emailOpts.BrevoBaseUrl)
                ? BrevoEmailSender.ApiBaseAddress
                : emailOpts.BrevoBaseUrl.TrimEnd('/') + "/";
            client.BaseAddress = new Uri(baseUrl);
            // BrevoEmailSender applies the configured timeout with a linked CancellationToken.
            client.Timeout = Timeout.InfiniteTimeSpan;
        });
        services.AddScoped<IRetailFlowEmailSender>(sp =>
        {
            var emailOpts = sp.GetRequiredService<IOptions<EmailSettings>>().Value;
            return string.Equals(emailOpts.Provider?.Trim(), "Brevo", StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<BrevoEmailSender>()
                : sp.GetRequiredService<SmtpEmailSender>();
        });

        services.Configure<EmailCooldownOptions>(configuration.GetSection(EmailCooldownOptions.SectionName));
        services.AddSingleton<IValidateOptions<EmailCooldownOptions>>(_ =>
            new EmailCooldownOptionsValidator(isDevelopment));
        services.AddOptions<EmailCooldownOptions>().ValidateOnStart();
        services.AddSingleton<EmailCooldownFingerprintService>();
        services.AddScoped<IEmailCooldownStore, SqlEmailCooldownStore>();

        services.Configure<EmailOutboxOptions>(configuration.GetSection(EmailOutboxOptions.SectionName));
        services.AddSingleton<IValidateOptions<EmailOutboxOptions>>(sp =>
            new EmailOutboxOptionsValidator(sp.GetRequiredService<IOptions<EmailSettings>>(), isDevelopment));
        services.AddOptions<EmailOutboxOptions>().ValidateOnStart();
        services.AddSingleton<EmailOutboxProcessor>();
        services.AddSingleton<EmailOutboxRetentionProcessor>();

        services.Configure<DataProtectionTokenProviderOptions>(options =>
        {
            options.TokenLifespan = TimeSpan.FromMinutes(30);
        });

        services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
        services.AddScoped<IPasswordHasher<RetailFlowIdentityUser>, RetailFlowPasswordHasher>();
        services.AddScoped<IUserValidator<RetailFlowIdentityUser>, RetailFlowUserValidator>();
        services.AddScoped<IUserClaimsPrincipalFactory<RetailFlowIdentityUser>, RetailFlowClaimsPrincipalFactory>();

        services
            .AddIdentityCore<RetailFlowIdentityUser>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.Password.RequiredLength = 15;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.SignIn.RequireConfirmedEmail = true;
            })
            .AddRoles<RetailFlowIdentityRole>()
            .AddEntityFrameworkStores<RetailFlowDbContext>()
            .AddUserStore<ScopedUserStore>()
            .AddRoleStore<ScopedRoleStore>()
            .AddPasswordValidator<RetailFlowPasswordValidator>()
            .AddClaimsPrincipalFactory<RetailFlowClaimsPrincipalFactory>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.Configure<AccountRateLimitingOptions>(configuration.GetSection("RateLimiting"));
        services.AddSingleton<IValidateOptions<AccountRateLimitingOptions>>(sp =>
            new AccountRateLimitingOptionsValidator(sp.GetRequiredService<IConfiguration>(), isDevelopment));
        services.AddOptions<AccountRateLimitingOptions>().ValidateOnStart();
        services.AddSingleton<IAccountRateLimiter>(sp =>
        {
            var resolvedConfig = sp.GetRequiredService<IConfiguration>();
            var opts = sp.GetRequiredService<IOptionsMonitor<AccountRateLimitingOptions>>();
            var redisConnStr = opts.CurrentValue.RedisConnectionString
                ?? resolvedConfig["RateLimiting:RedisConnectionString"]
                ?? resolvedConfig.GetConnectionString("Redis");
            var explicitUseRedis = resolvedConfig["RateLimiting:UseRedis"];
            var useRedis = isDevelopment
                ? !string.Equals(explicitUseRedis, "false", StringComparison.OrdinalIgnoreCase) &&
                  (opts.CurrentValue.UseRedis ||
                   string.Equals(explicitUseRedis, "true", StringComparison.OrdinalIgnoreCase) ||
                   !string.IsNullOrWhiteSpace(redisConnStr))
                : true;

            if (!useRedis)
            {
                return new InMemoryAccountRateLimiter(
                    opts,
                    sp.GetRequiredService<ILogger<InMemoryAccountRateLimiter>>());
            }

            StackExchange.Redis.IConnectionMultiplexer? mux = null;
            if (!string.IsNullOrWhiteSpace(redisConnStr))
            {
                var configOpts = StackExchange.Redis.ConfigurationOptions.Parse(redisConnStr);
                configOpts.AbortOnConnectFail = false;
                mux = StackExchange.Redis.ConnectionMultiplexer.Connect(configOpts);
            }

            return new RedisAccountRateLimiter(
                mux,
                opts,
                sp.GetRequiredService<ILogger<RedisAccountRateLimiter>>(),
                sp.GetService<TimeProvider>(),
                ownsMultiplexer: mux is not null);
        });

        services.Configure<BreachedPasswordOptions>(configuration.GetSection("BreachedPassword"));
        if (!isDevelopment && configuration["BreachedPassword:Enabled"] is null)
        {
            services.PostConfigure<BreachedPasswordOptions>(o => o.Enabled = true);
        }
        services.AddSingleton<IValidateOptions<BreachedPasswordOptions>, BreachedPasswordOptionsValidator>();
        services.AddOptions<BreachedPasswordOptions>().ValidateOnStart();
        services.AddSingleton(sp => new HibpCircuitBreaker(
            sp.GetService<TimeProvider>() ?? TimeProvider.System));
        services.AddHttpClient<ICompromisedPasswordChecker, HibpCompromisedPasswordChecker>((sp, client) =>
        {
            var baseAddress = configuration["BreachedPassword:BaseAddress"];
            client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(baseAddress)
                ? "https://api.pwnedpasswords.com/"
                : baseAddress);
        });

        services.AddScoped<IStoreRequestContextAccessor, StoreRequestContextAccessor>();
        services.AddScoped<IStoreDirectoryResolver, StoreDirectoryResolver>();
        services.AddScoped<IPublicCatalogQueryService, PublicCatalogQueryService>();
        services.AddScoped<IStorefrontSeoQueryService, StorefrontSeoQueryService>();
        services.AddScoped<IMerchantStoreService, MerchantStoreService>();
        services.AddScoped<IMerchantOverviewService, MerchantOverviewService>();
        services.AddScoped<IMerchantReportsService, MerchantReportsService>();
        services.AddScoped<IFinancialOperationsService, FinancialOperationsService>();
        services.AddScoped<ICustomerReturnService, CustomerReturnService>();
        services.AddScoped<IStockCountService, StockCountService>();
        services.AddScoped<IMerchantCatalogService, MerchantCatalogService>();
        services.AddScoped<IPlatformStoreService, PlatformStoreService>();
        services.AddScoped<IMerchantStoreOwnerInvitationService, MerchantStoreOwnerInvitationService>();
        services.AddScoped<IPlatformMerchantAccountService, PlatformMerchantAccountService>();
        services.AddScoped<ICompanyManagementService, CompanyManagementService>();
        services.AddScoped<IPlatformAuditLogService, PlatformAuditLogService>();
        services.AddScoped<IPlatformOperationsService, PlatformOperationsService>();
        services.AddScoped<IPlatformAccessService, PlatformAccessService>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<ICustomerSavedProductService, CustomerSavedProductService>();
        services.AddScoped<ICheckoutService, CheckoutService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IMerchantSavedOrderViewService, MerchantSavedOrderViewService>();
        services.AddScoped<IMerchantNotificationOutboxWriter, MerchantNotificationOutboxWriter>();
        services.AddScoped<IMerchantNotificationInboxService, MerchantNotificationInboxService>();
        services.AddSingleton<MerchantNotificationOutboxProcessor>();
        services.Configure<MerchantNotificationOutboxOptions>(configuration.GetSection(MerchantNotificationOutboxOptions.SectionName));
        services.AddScoped<ICurrentActorAccessor, HttpCurrentActorAccessor>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IMembershipIdentityResolver, MembershipIdentityResolver>();
        services.AddScoped<MerchantMembershipService>();
        services.AddScoped<IMerchantMembershipService>(sp => sp.GetRequiredService<MerchantMembershipService>());
        services.AddScoped<IMerchantMembershipSystemProvisioning>(sp => sp.GetRequiredService<MerchantMembershipService>());
        services.AddScoped<StoreMembershipService>();
        services.AddScoped<IStoreMembershipService>(sp => sp.GetRequiredService<StoreMembershipService>());
        services.AddScoped<IStoreMembershipLockedOperations>(sp => sp.GetRequiredService<StoreMembershipService>());
        services.AddScoped<IStoreMembershipSystemProvisioning>(sp => sp.GetRequiredService<StoreMembershipService>());
        services.AddScoped<IMerchantAccountInvitationService>(sp =>
            MerchantAccountInvitationService.CreateWithLockedOperations(
                sp.GetRequiredService<RetailFlowDbContext>(),
                sp.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IStoreMembershipLockedOperations>(),
                sp.GetRequiredService<IMerchantMembershipSystemProvisioning>()));

        return services;
    }

    private sealed class RetailFlowDatabaseOptions;

    private sealed class RetailFlowDatabaseOptionsValidator(
        IConfiguration configuration,
        bool isDevelopment) : IValidateOptions<RetailFlowDatabaseOptions>
    {
        public ValidateOptionsResult Validate(string? name, RetailFlowDatabaseOptions options)
        {
            try
            {
                _ = ConnectionStringResolver.ResolveRuntime(configuration, isDevelopment);
                return ValidateOptionsResult.Success;
            }
            catch (InvalidOperationException ex)
            {
                return ValidateOptionsResult.Fail(ex.Message);
            }
        }
    }

    private sealed class AccountRateLimitingOptionsValidator(
        IConfiguration configuration,
        bool isDevelopment) : IValidateOptions<AccountRateLimitingOptions>
    {
        public ValidateOptionsResult Validate(string? name, AccountRateLimitingOptions options)
        {
            if (options.AccountAuthPermitLimit < 1 || options.AccountGlobalPermitLimit < 1 || options.WindowSeconds < 1)
            {
                return ValidateOptionsResult.Fail("RateLimiting account permit limits and window seconds must be at least 1.");
            }

            var explicitUseRedis = configuration["RateLimiting:UseRedis"];
            var redisConnStr = options.RedisConnectionString
                ?? configuration["RateLimiting:RedisConnectionString"]
                ?? configuration.GetConnectionString("Redis");

            if (!isDevelopment)
            {
                if (string.Equals(explicitUseRedis, "false", StringComparison.OrdinalIgnoreCase) ||
                    (explicitUseRedis is not null && !options.UseRedis))
                {
                    return ValidateOptionsResult.Fail(
                        "RateLimiting:UseRedis cannot be disabled outside Development.");
                }

                if (string.IsNullOrWhiteSpace(redisConnStr))
                {
                    return ValidateOptionsResult.Fail(
                        "A Redis connection string (RateLimiting:RedisConnectionString or ConnectionStrings:Redis) is required outside Development.");
                }

                StackExchange.Redis.ConfigurationOptions redisOptions;
                try
                {
                    redisOptions = StackExchange.Redis.ConfigurationOptions.Parse(redisConnStr);
                }
                catch (Exception ex) when (ex is ArgumentException or FormatException)
                {
                    return ValidateOptionsResult.Fail(
                        "RateLimiting Redis connection string is malformed.");
                }

                if (!redisOptions.Ssl)
                {
                    return ValidateOptionsResult.Fail(
                        "RateLimiting Redis must use TLS outside Development (set ssl=true).");
                }

                if (string.IsNullOrWhiteSpace(redisOptions.User) ||
                    string.Equals(redisOptions.User, "default", StringComparison.OrdinalIgnoreCase))
                {
                    return ValidateOptionsResult.Fail(
                        "RateLimiting Redis must use a dedicated named ACL user outside Development.");
                }

                if (string.IsNullOrWhiteSpace(redisOptions.Password))
                {
                    return ValidateOptionsResult.Fail(
                        "RateLimiting Redis must provide the dedicated ACL user's password outside Development.");
                }

                if (string.IsNullOrWhiteSpace(options.HmacKeyBase64))
                {
                    return ValidateOptionsResult.Fail(
                        "RateLimiting:HmacKeyBase64 is required when Redis rate limiting is configured outside Development.");
                }
            }
            else if (!string.Equals(explicitUseRedis, "false", StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(redisConnStr))
            {
                try
                {
                    _ = StackExchange.Redis.ConfigurationOptions.Parse(redisConnStr);
                }
                catch (Exception ex) when (ex is ArgumentException or FormatException)
                {
                    return ValidateOptionsResult.Fail(
                        "RateLimiting Redis connection string is malformed.");
                }
            }

            if (!string.IsNullOrWhiteSpace(options.HmacKeyBase64))
            {
                try
                {
                    var keyBytes = Convert.FromBase64String(options.HmacKeyBase64);
                    if (keyBytes.Length < 32)
                    {
                        return ValidateOptionsResult.Fail("RateLimiting:HmacKeyBase64 must decode to at least 32 bytes.");
                    }
                }
                catch (FormatException)
                {
                    return ValidateOptionsResult.Fail("RateLimiting:HmacKeyBase64 must be valid Base64.");
                }
            }

            return ValidateOptionsResult.Success;
        }
    }

    private sealed class BreachedPasswordOptionsValidator : IValidateOptions<BreachedPasswordOptions>
    {
        public ValidateOptionsResult Validate(string? name, BreachedPasswordOptions options)
        {
            if (!string.IsNullOrWhiteSpace(options.BaseAddress))
            {
                if (!Uri.TryCreate(options.BaseAddress, UriKind.Absolute, out var uri) ||
                    !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                {
                    return ValidateOptionsResult.Fail("BreachedPassword:BaseAddress must be an absolute HTTPS URI.");
                }
            }

            return ValidateOptionsResult.Success;
        }
    }
}
