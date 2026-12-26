using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RetailFlow.Api.Hosting;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.E2E.Seeder;

if (args.Contains("--self-test", StringComparer.Ordinal))
{
    RunSelfTests();
    return 0;
}

var rawConn = Environment.GetEnvironmentVariable("RETAILFLOW_E2E_SQL_CONNECTION")
    ?? Environment.GetEnvironmentVariable("RETAILFLOW_CONNECTION");
var validatedConn = E2EDatabaseGuard.ValidateConnectionString(rawConn);

var storeSlug = RequireEnv("E2E_STORE_SLUG");
var storeBSlug = RequireEnv("E2E_STORE_B_SLUG");
var customerEmail = RequireEnv("E2E_CUSTOMER_EMAIL");
var customerPassword = RequireEnv("E2E_CUSTOMER_PASSWORD");
var merchantEmail = RequireEnv("E2E_MERCHANT_EMAIL");
var merchantPassword = RequireEnv("E2E_MERCHANT_PASSWORD");
var merchantTotpSecret = ValidateTotpSecret(RequireEnv("E2E_MERCHANT_TOTP_SECRET"));

var dataProtectionCertificatePath = RequireEnv("DataProtection__CertificatePath");
var dataProtectionCertificatePassword = RequireEnv("DataProtection__CertificatePassword");
var config = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["RETAILFLOW_CONNECTION"] = validatedConn,
        ["ConnectionStrings:RetailFlow"] = validatedConn,
        ["Email:RequireConfiguredInProduction"] = "false",
        ["RateLimiting:UseRedis"] = "false",
        ["BreachedPassword:Enabled"] = "false",
        ["DataProtection:CertificatePath"] = dataProtectionCertificatePath,
        ["DataProtection:CertificatePassword"] = dataProtectionCertificatePassword
    })
    .Build();

// Persist a probe with the E2E Seeder's Data Protection registration, then prove that
// a fresh Product Host service provider can decrypt it from the SQL-backed key ring.
const string dataProtectionProbePurpose = "RetailFlow.E2E.SeederToProductHostCompatibility.v1";
var dataProtectionProbe = Guid.NewGuid().ToString("N");
string protectedDataProtectionProbe;

await using (var seederProvider = BuildE2EServiceProvider(config, useProductHostComposition: false))
{
    await using var seederScope = seederProvider.CreateAsyncScope();
    var seederDb = seederScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
    await seederDb.Database.MigrateAsync();

    var seederDataProtection = seederScope.ServiceProvider
        .GetRequiredService<IDataProtectionProvider>()
        .CreateProtector(dataProtectionProbePurpose);
    protectedDataProtectionProbe = seederDataProtection.Protect(dataProtectionProbe);
}

await using var provider = BuildE2EServiceProvider(config, useProductHostComposition: true);
var productHostDataProtection = provider.GetRequiredService<IDataProtectionProvider>()
    .CreateProtector(dataProtectionProbePurpose);
var unprotectedProbe = productHostDataProtection.Unprotect(protectedDataProtectionProbe);
if (!string.Equals(unprotectedProbe, dataProtectionProbe, StringComparison.Ordinal))
{
    throw new InvalidOperationException(
        "Product Host Data Protection could not round-trip a key persisted by the E2E Seeder registration.");
}

Console.WriteLine("E2E Data Protection Seeder-to-Product-Host compatibility check passed.");

await using var scope = provider.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

var now = DateTimeOffset.UtcNow;
var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");

var storeA = await db.Stores.FirstOrDefaultAsync(s => s.Slug == storeSlug);
if (storeA is null)
{
    storeA = Store.Create(Guid.NewGuid(), "Cedar Craft", storeSlug, StoreType.OnlineOnly, StoreStatus.Active, now);
    var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false);
    var zoneA = DeliveryZone.Create(Guid.NewGuid(), storeA.Id, "Amman - Abdoun", 2.500m, settingsA, currency, now);
    var categoryA = Category.Create(Guid.NewGuid(), storeA.Id, "Featured", "featured", isActive: true, sortOrder: 1);
    var productA = Product.Create(
        Guid.NewGuid(),
        storeA.Id,
        categoryA.Id,
        "Cedar Craft Mug",
        15.000m,
        settingsA,
        currency,
        ProductStatus.Published,
        now,
        "Handcrafted ceramic mug for E2E verification.",
        "E2E-MUG-001");
    var inventoryA = InventoryItem.Create(Guid.NewGuid(), storeA.Id, productA.Id, onHand: 100, reserved: 0);

    db.Stores.Add(storeA);
    db.StoreSettings.Add(settingsA);
    db.DeliveryZones.Add(zoneA);
    db.Categories.Add(categoryA);
    db.Products.Add(productA);
    db.InventoryItems.Add(inventoryA);
    await db.SaveChangesAsync();
}

var storeB = await db.Stores.FirstOrDefaultAsync(s => s.Slug == storeBSlug);
if (storeB is null)
{
    storeB = Store.Create(Guid.NewGuid(), "Olive Market", storeBSlug, StoreType.OnlineOnly, StoreStatus.Active, now);
    var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false);
    db.Stores.Add(storeB);
    db.StoreSettings.Add(settingsB);
    await db.SaveChangesAsync();
}

var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA.Id));

var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
await EnsureRoleAsync(roleManager, IdentityRoleNames.Customer, RetailFlowIdentityRole.CustomerRoleId);
await EnsureRoleAsync(roleManager, IdentityRoleNames.MerchantOwner, RetailFlowIdentityRole.MerchantOwnerRoleId);

var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();

await EnsureStoreUserAsync(
    userManager,
    storeA.Id,
    customerEmail,
    customerPassword,
    "E2E Customer",
    IdentityRoleNames.Customer);

var merchantUser = await EnsureStoreUserAsync(
    userManager,
    storeA.Id,
    merchantEmail,
    merchantPassword,
    "E2E Merchant",
    IdentityRoleNames.MerchantOwner);

await ConfigureMerchantMfaAsync(userManager, db, merchantUser, merchantTotpSecret);

// Optional equal peer MerchantOwner on Store A for live ownership-lifecycle E2E (ADR-020 / ADR-021).
var merchantPeerEmail = Environment.GetEnvironmentVariable("E2E_MERCHANT_PEER_EMAIL")?.Trim();
var merchantPeerPassword = Environment.GetEnvironmentVariable("E2E_MERCHANT_PEER_PASSWORD")?.Trim();
if (!string.IsNullOrWhiteSpace(merchantPeerEmail) || !string.IsNullOrWhiteSpace(merchantPeerPassword))
{
    if (string.IsNullOrWhiteSpace(merchantPeerEmail) || string.IsNullOrWhiteSpace(merchantPeerPassword))
    {
        throw new InvalidOperationException(
            "Both E2E_MERCHANT_PEER_EMAIL and E2E_MERCHANT_PEER_PASSWORD must be provided together.");
    }

    var peerUser = await EnsureStoreUserAsync(
        userManager,
        storeA.Id,
        merchantPeerEmail,
        merchantPeerPassword,
        "E2E Peer Owner",
        IdentityRoleNames.MerchantOwner);
    peerUser.IsActive = true;
    peerUser.EmailConfirmed = true;
    var peerUpdateResult = await userManager.UpdateAsync(peerUser);
    if (!peerUpdateResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to update E2E peer merchant owner state: {string.Join(", ", peerUpdateResult.Errors.Select(e => e.Code))}");
    }
}

Console.WriteLine($"E2E seed completed for stores '{storeSlug}' and '{storeBSlug}'.");
return 0;

static ServiceProvider BuildE2EServiceProvider(
    IConfiguration configuration,
    bool useProductHostComposition)
{
    var hostBuilder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        EnvironmentName = Environments.Production
    });
    hostBuilder.Configuration.AddConfiguration(configuration);

    if (useProductHostComposition)
    {
        hostBuilder.Services.AddProductHostInfrastructure(
            hostBuilder.Configuration,
            hostBuilder.Environment);
    }
    else
    {
        hostBuilder.Services.AddRetailFlowDataProtection(
            hostBuilder.Configuration,
            hostBuilder.Environment);
    }

    // The seeder only needs SQL/Identity services; keep its infrastructure dependencies isolated.
    hostBuilder.Services.AddRetailFlowInfrastructure(
        hostBuilder.Configuration,
        isDevelopment: true);

    return hostBuilder.Services.BuildServiceProvider(
        new ServiceProviderOptions { ValidateScopes = true });
}

static string RequireEnv(string name)
{
    var val = Environment.GetEnvironmentVariable(name)?.Trim();
    if (string.IsNullOrWhiteSpace(val))
    {
        throw new InvalidOperationException($"Missing required E2E environment variable: {name}");
    }
    return val;
}

static async Task EnsureRoleAsync(
    RoleManager<RetailFlowIdentityRole> roleManager,
    string roleName,
    Guid roleId)
{
    if (!await roleManager.RoleExistsAsync(roleName))
    {
        var result = await roleManager.CreateAsync(new RetailFlowIdentityRole
        {
            Id = roleId,
            Name = roleName,
            NormalizedName = roleName.ToUpperInvariant()
        });
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Failed to create role {roleName}: {string.Join(", ", result.Errors.Select(e => e.Description))}");
        }
    }
}

static async Task<RetailFlowIdentityUser> EnsureStoreUserAsync(
    UserManager<RetailFlowIdentityUser> userManager,
    Guid storeId,
    string email,
    string password,
    string displayName,
    string roleName)
{
    var user = await userManager.FindByEmailAsync(email);
    if (user is null)
    {
        user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            UserName = $"{storeId:N}:{email}",
            Email = email,
            EmailConfirmed = true,
            DisplayName = displayName,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException($"Failed to create {roleName} user: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");
        }
    }
    else if (user.StoreId != storeId)
    {
        throw new InvalidOperationException($"E2E user '{email}' exists outside the expected store scope.");
    }

    if (!await userManager.IsInRoleAsync(user, roleName))
    {
        var roleResult = await userManager.AddToRoleAsync(user, roleName);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException($"Failed to assign {roleName} role: {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");
        }
    }

    return user;
}

static async Task ConfigureMerchantMfaAsync(
    UserManager<RetailFlowIdentityUser> userManager,
    RetailFlowDbContext db,
    RetailFlowIdentityUser merchant,
    string totpSecret)
{
    // Set the secret through Identity so ScopedUserStore protects it at rest.
    var tokenResult = await userManager.SetAuthenticationTokenAsync(
        merchant,
        "[AspNetUserStore]",
        "AuthenticatorKey",
        totpSecret);
    if (!tokenResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to persist E2E merchant authenticator key: {string.Join(", ", tokenResult.Errors.Select(e => e.Description))}");
    }

    var enableResult = await userManager.SetTwoFactorEnabledAsync(merchant, true);
    if (!enableResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to enable E2E merchant MFA: {string.Join(", ", enableResult.Errors.Select(e => e.Description))}");
    }

    merchant.IsActive = true;
    merchant.EmailConfirmed = true;
    merchant.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
    merchant.MfaPendingExpiresAtUtc = null;
    merchant.ProtectedPendingAuthenticatorKey = null;
    merchant.AccessFailedCount = 0;
    merchant.LockoutEnd = null;
    merchant.MfaFailedAttempts = 0;
    merchant.MfaLockoutEndUtc = null;
    merchant.LastUsedTotpTimeStep = null;

    var updateResult = await userManager.UpdateAsync(merchant);
    if (!updateResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to persist E2E merchant MFA state: {string.Join(", ", updateResult.Errors.Select(e => e.Description))}");
    }

    // Verify the protected Identity token can be read back by AuthService's API.
    var roundTrippedSecret = await userManager.GetAuthenticatorKeyAsync(merchant);
    if (!string.Equals(roundTrippedSecret, totpSecret, StringComparison.Ordinal))
    {
        throw new InvalidOperationException("E2E merchant authenticator key failed the Identity store round-trip check.");
    }

    await userManager.UpdateSecurityStampAsync(merchant);

    // A previous failed attempt must not leave a pre-authentication challenge in a reused E2E database.
    await db.MfaChallenges
        .Where(challenge => challenge.UserId == merchant.Id)
        .ExecuteDeleteAsync();

    await db.SessionTickets.Where(ticket => ticket.UserId == merchant.Id).ExecuteDeleteAsync();
}

static string ValidateTotpSecret(string secret)
{
    var normalized = secret.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
    const string base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    if (normalized.Length != 32 || normalized.Any(character => !base32Alphabet.Contains(character)))
    {
        throw new InvalidOperationException(
            "E2E_MERCHANT_TOTP_SECRET must be a canonical 32-character Base32 value (20 secret bytes).");
    }

    return normalized;
}

static void RunSelfTests()
{
    AssertThrows(() => E2EDatabaseGuard.ValidateConnectionString(null), "null connection");
    AssertThrows(() => E2EDatabaseGuard.ValidateConnectionString("Server=prod-sql.database.windows.net;Database=RetailFlowE2E;User Id=u;Password=p"), "non-loopback server");
    AssertThrows(() => E2EDatabaseGuard.ValidateConnectionString("Server=localhost,1433;Database=RetailFlowProduct;User Id=sa;Password=p"), "RetailFlowProduct database");
    AssertThrows(() => E2EDatabaseGuard.ValidateConnectionString("Server=localhost,1433;Database=master;User Id=sa;Password=p"), "master database");
    AssertThrows(() => E2EDatabaseGuard.ValidateConnectionString("Server=localhost,1433;Database=RetailFlowE2E;AttachDBFilename=C:\\temp\\db.mdf;User Id=sa;Password=p"), "AttachDBFilename");

    var valid1 = E2EDatabaseGuard.ValidateConnectionString("Server=localhost,1433;Database=RetailFlowE2E;User Id=sa;Password=TestPass123!;Encrypt=True;TrustServerCertificate=True");
    if (string.IsNullOrWhiteSpace(valid1))
    {
        throw new Exception("Expected valid E2E connection string.");
    }

    var valid2 = E2EDatabaseGuard.ValidateConnectionString("Server=127.0.0.1,1433;Database=RetailFlowTest_0123456789abcdef0123456789abcdef;User Id=sa;Password=TestPass123!");
    if (string.IsNullOrWhiteSpace(valid2))
    {
        throw new Exception("Expected valid RetailFlowTest_ connection string.");
    }

    AssertThrows(() => ValidateTotpSecret("invalid-secret"), "invalid E2E TOTP secret");
    var validTotpSecret = new string('A', 32);
    if (ValidateTotpSecret(validTotpSecret) != validTotpSecret)
    {
        throw new Exception("Expected canonical Base32 E2E TOTP secret.");
    }

    Console.WriteLine("E2E seeder self-tests passed (9/9).");
}

static void AssertThrows(Action action, string label)
{
    try
    {
        action();
    }
    catch (InvalidOperationException)
    {
        return;
    }

    throw new Exception($"Expected InvalidOperationException for {label}.");
}
