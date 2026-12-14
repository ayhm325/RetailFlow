using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

var config = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["RETAILFLOW_CONNECTION"] = validatedConn,
        ["ConnectionStrings:RetailFlow"] = validatedConn,
        ["Email:RequireConfiguredInProduction"] = "false",
        ["RateLimiting:UseRedis"] = "false",
        ["BreachedPassword:Enabled"] = "false"
    })
    .Build();

var services = new ServiceCollection();
services.AddLogging();
services.AddSingleton<IConfiguration>(config);
services.AddDataProtection()
    .SetApplicationName("RetailFlow")
    .PersistKeysToDbContext<RetailFlowDbContext>();
services.AddRetailFlowInfrastructure(config, isDevelopment: true);

await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();

var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
await db.Database.MigrateAsync();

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

await EnsureStoreUserAsync(
    userManager,
    storeA.Id,
    merchantEmail,
    merchantPassword,
    "E2E Merchant",
    IdentityRoleNames.MerchantOwner);

Console.WriteLine($"E2E seed completed for stores '{storeSlug}' and '{storeBSlug}'.");
return 0;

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

static async Task EnsureStoreUserAsync(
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
            IsActive = true
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException($"Failed to create {roleName} user: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");
        }

        var roleResult = await userManager.AddToRoleAsync(user, roleName);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException($"Failed to assign {roleName} role: {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");
        }
    }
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

    Console.WriteLine("E2EDatabaseGuard self-tests passed (7/7).");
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
