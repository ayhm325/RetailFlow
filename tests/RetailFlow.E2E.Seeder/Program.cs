using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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
    IdentityRoleNames.Customer,
    IdentityCategory.Customer);

var merchantUser = await EnsureStoreUserAsync(
    userManager,
    storeA.Id,
    merchantEmail,
    merchantPassword,
    "E2E Merchant Store Manager",
    IdentityRoleNames.MerchantOwner,
    IdentityCategory.StoreManager);

await EnsureStoreManagerMembershipAsync(db, storeA, merchantUser.Id, now);
await ConfigureTotpMfaAsync(userManager, db, merchantUser, merchantTotpSecret, "merchant");

// Separate company-scoped FoundingOwner identity (ADR-024: FoundingOwner is StoreId=null and distinct from StoreManager).
var foundingOwnerEmail = Environment.GetEnvironmentVariable("E2E_FOUNDING_OWNER_EMAIL")?.Trim();
var foundingOwnerPassword = Environment.GetEnvironmentVariable("E2E_FOUNDING_OWNER_PASSWORD")?.Trim();
if (string.IsNullOrWhiteSpace(foundingOwnerEmail))
{
    foundingOwnerEmail = $"founding-owner+{storeSlug}@cedar.test";
}

if (string.IsNullOrWhiteSpace(foundingOwnerPassword))
{
    foundingOwnerPassword = merchantPassword;
}

scopeAccessor.SetCurrent(IdentityLookupScope.ForCompany(storeA.MerchantAccountId));
var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<RetailFlowIdentityUser>>();
await EnsureFoundingOwnerAsync(
    db,
    passwordHasher,
    storeA.MerchantAccountId,
    foundingOwnerEmail,
    foundingOwnerPassword,
    "E2E Founding Owner",
    now);

// Optional StoreStaff identity on Store A (ADR-024 / ADR-022: strictly one active StoreManager per store).
var merchantPeerEmail = Environment.GetEnvironmentVariable("E2E_MERCHANT_PEER_EMAIL")?.Trim();
var merchantPeerPassword = Environment.GetEnvironmentVariable("E2E_MERCHANT_PEER_PASSWORD")?.Trim();
if (!string.IsNullOrWhiteSpace(merchantPeerEmail) || !string.IsNullOrWhiteSpace(merchantPeerPassword))
{
    if (string.IsNullOrWhiteSpace(merchantPeerEmail) || string.IsNullOrWhiteSpace(merchantPeerPassword))
    {
        throw new InvalidOperationException(
            "Both E2E_MERCHANT_PEER_EMAIL and E2E_MERCHANT_PEER_PASSWORD must be provided together.");
    }

    scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA.Id));
    var staffUser = await EnsureStoreUserAsync(
        userManager,
        storeA.Id,
        merchantPeerEmail,
        merchantPeerPassword,
        "E2E Store Staff",
        IdentityRoleNames.MerchantOwner,
        IdentityCategory.StoreStaff);
    staffUser.IsActive = true;
    staffUser.EmailConfirmed = true;
    var staffUpdateResult = await userManager.UpdateAsync(staffUser);
    if (!staffUpdateResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to update E2E store staff state: {string.Join(", ", staffUpdateResult.Errors.Select(e => e.Code))}");
    }

    await EnsureStoreStaffMembershipAsync(db, storeA, staffUser.Id, now);
}

// Optional isolated PlatformAdmin identity for CI RBAC & Admin Console E2E (requires all 3 env vars together).
var platformAdminEmail = Environment.GetEnvironmentVariable("E2E_PLATFORM_ADMIN_EMAIL")?.Trim();
var platformAdminPassword = Environment.GetEnvironmentVariable("E2E_PLATFORM_ADMIN_PASSWORD")?.Trim();
var platformAdminTotpRaw = Environment.GetEnvironmentVariable("E2E_PLATFORM_ADMIN_TOTP_SECRET")?.Trim();
if (!string.IsNullOrWhiteSpace(platformAdminEmail)
    || !string.IsNullOrWhiteSpace(platformAdminPassword)
    || !string.IsNullOrWhiteSpace(platformAdminTotpRaw))
{
    if (string.IsNullOrWhiteSpace(platformAdminEmail)
        || string.IsNullOrWhiteSpace(platformAdminPassword)
        || string.IsNullOrWhiteSpace(platformAdminTotpRaw))
    {
        throw new InvalidOperationException(
            "E2E_PLATFORM_ADMIN_EMAIL, E2E_PLATFORM_ADMIN_PASSWORD, and E2E_PLATFORM_ADMIN_TOTP_SECRET must be provided together.");
    }

    var platformAdminTotpSecret = ValidateTotpSecret(platformAdminTotpRaw, "E2E_PLATFORM_ADMIN_TOTP_SECRET");
    scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
    await EnsureRoleAsync(roleManager, IdentityRoleNames.PlatformAdmin, RetailFlowIdentityRole.PlatformAdminRoleId);

    var adminUser = await EnsurePlatformAdminUserAsync(
        userManager,
        platformAdminEmail,
        platformAdminPassword,
        "E2E Platform Admin");
    await ConfigureTotpMfaAsync(userManager, db, adminUser, platformAdminTotpSecret, "platform admin");
    Console.WriteLine("E2E Platform Admin seeded in isolated platform scope.");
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
    string roleName,
    IdentityCategory identityCategory)
{
    var user = await userManager.FindByEmailAsync(email);
    if (user is null)
    {
        user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            IdentityCategory = identityCategory,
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
    else if (user.StoreId != storeId || user.IdentityCategory != identityCategory)
    {
        throw new InvalidOperationException(
            $"E2E user '{email}' exists with mismatched scope/category (StoreId={user.StoreId}, Category={user.IdentityCategory}; expected StoreId={storeId}, Category={identityCategory}).");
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

static async Task EnsureFoundingOwnerAsync(
    RetailFlowDbContext db,
    IPasswordHasher<RetailFlowIdentityUser> passwordHasher,
    Guid merchantAccountId,
    string email,
    string password,
    string displayName,
    DateTimeOffset nowUtc)
{
    var trimmedEmail = email.Trim();
    var normalizedEmail = trimmedEmail.ToUpperInvariant();

    // Seed FoundingOwner outside ScopedUserStore.CreateAsync because Company scope intentionally
    // blocks creating/mutating users who are not yet the designated active FoundingOwner.
    IMerchantMembershipSystemProvisioning accountService = new MerchantMembershipService(db, TimeProvider.System);
    await using var tx = await db.Database.BeginTransactionAsync();

    // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2 -> L2b.
    await AppLockResourceFactory.AcquireAsync(
        db,
        tx,
        AppLockResourceFactory.IdentityEmail(normalizedEmail),
        AppLockMode.Exclusive,
        CancellationToken.None);

    await AppLockResourceFactory.AcquireAsync(
        db,
        tx,
        AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
        AppLockMode.Exclusive,
        CancellationToken.None);

    var user = await db.Users
        .FirstOrDefaultAsync(u =>
            u.NormalizedEmail == normalizedEmail &&
            u.StoreId == null &&
            u.IdentityCategory == IdentityCategory.FoundingOwner);

    if (user is null)
    {
        var anyConflict = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail && u.IdentityCategory != IdentityCategory.Customer);
        if (anyConflict is not null)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"E2E FoundingOwner user '{trimmedEmail}' conflicts with existing identity (Id={anyConflict.Id}, StoreId={anyConflict.StoreId}, Category={anyConflict.IdentityCategory}).");
        }

        var userId = Guid.NewGuid();
        user = new RetailFlowIdentityUser
        {
            Id = userId,
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = trimmedEmail,
            NormalizedEmail = normalizedEmail,
            EmailConfirmed = true,
            DisplayName = displayName,
            IsActive = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            CreatedAtUtc = nowUtc,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);

        db.Users.Add(user);
        await db.SaveChangesAsync();
    }
    else if (user.StoreId is not null || user.IdentityCategory != IdentityCategory.FoundingOwner)
    {
        await tx.RollbackAsync();
        throw new InvalidOperationException(
            $"E2E FoundingOwner user '{trimmedEmail}' exists with mismatched scope/category (StoreId={user.StoreId}, Category={user.IdentityCategory}).");
    }

    var merchantOwnerRoleId = await db.Roles
        .AsNoTracking()
        .Where(r => r.NormalizedName == IdentityRoleNames.MerchantOwner.ToUpperInvariant())
        .Select(r => r.Id)
        .SingleAsync();

    var hasRole = await db.UserRoles
        .AsNoTracking()
        .AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == merchantOwnerRoleId);
    if (!hasRole)
    {
        db.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = user.Id,
            RoleId = merchantOwnerRoleId
        });
        await db.SaveChangesAsync();
    }

    var accountMembership = await db.MerchantAccountMemberships
        .AsNoTracking()
        .FirstOrDefaultAsync(m => m.MerchantAccountId == merchantAccountId && m.UserId == user.Id);

    if (accountMembership is not null)
    {
        if (accountMembership.Status != MembershipStatus.Active)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"E2E seeder refused to use non-active FoundingOwner MerchantAccountMembership '{accountMembership.Id}' (Status={accountMembership.Status}).");
        }

        if (accountMembership.Role != MerchantAccountMembershipRole.Owner)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"E2E seeder refused to use FoundingOwner MerchantAccountMembership '{accountMembership.Id}' with role '{accountMembership.Role}' (expected Owner).");
        }
    }

    var account = await db.MerchantAccounts.SingleAsync(a => a.Id == merchantAccountId);
    if (account.FoundingOwnerMembershipId.HasValue)
    {
        if (accountMembership is null || account.FoundingOwnerMembershipId.Value != accountMembership.Id)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"E2E seeder refused to overwrite existing FoundingOwnerMembershipId '{account.FoundingOwnerMembershipId.Value}' on account '{merchantAccountId}'.");
        }

        await tx.CommitAsync();
        return;
    }

    if (accountMembership is null)
    {
        // Canonical lock order: L0 -> L2 (acquired earlier) -> L2b Exclusive.
        await AppLockResourceFactory.AcquireAsync(
            db,
            tx,
            AppLockResourceFactory.MerchantAccountUser(merchantAccountId, user.Id),
            AppLockMode.Exclusive,
            CancellationToken.None);

        var acctResult = await accountService.ProvisionInitialFoundingOwnerWithinLockedTransactionAsync(
            tx.TransactionId,
            merchantAccountId,
            user.Id,
            candidateHumanActorUserId: null,
            reason: "E2ESeederInitialFoundingOwner",
            CancellationToken.None);
        if (!acctResult.Succeeded)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"E2E seeder failed to provision FoundingOwner MerchantAccountMembership ({acctResult.ErrorCode}): {acctResult.ErrorMessage}");
        }

        await tx.CommitAsync();
        return;
    }

    account.DesignateInitialFoundingOwner(accountMembership);
    await db.SaveChangesAsync();
    await tx.CommitAsync();
}

static Task EnsureStoreManagerMembershipAsync(
    RetailFlowDbContext db,
    Store store,
    Guid userId,
    DateTimeOffset nowUtc) =>
    EnsureStoreMemberMembershipAsync(db, store, userId, StoreMembershipRole.StoreManager, nowUtc);

static Task EnsureStoreStaffMembershipAsync(
    RetailFlowDbContext db,
    Store store,
    Guid userId,
    DateTimeOffset nowUtc) =>
    EnsureStoreMemberMembershipAsync(db, store, userId, StoreMembershipRole.StoreStaff, nowUtc);

static async Task EnsureStoreMemberMembershipAsync(
    RetailFlowDbContext db,
    Store store,
    Guid userId,
    StoreMembershipRole expectedStoreRole,
    DateTimeOffset nowUtc)
{
    var accountMembership = await db.MerchantAccountMemberships
        .AsNoTracking()
        .FirstOrDefaultAsync(m => m.MerchantAccountId == store.MerchantAccountId && m.UserId == userId);

    if (accountMembership is not null)
    {
        if (accountMembership.Status != MembershipStatus.Active)
        {
            throw new InvalidOperationException(
                $"E2E seeder refused to use non-active MerchantAccountMembership '{accountMembership.Id}' (Status={accountMembership.Status}) for user '{userId}'.");
        }

        if (accountMembership.Role != MerchantAccountMembershipRole.Member)
        {
            throw new InvalidOperationException(
                $"E2E seeder refused to use MerchantAccountMembership '{accountMembership.Id}' with unexpected role '{accountMembership.Role}' (expected Member for {expectedStoreRole}).");
        }
    }

    var storeMembership = accountMembership is null
        ? null
        : await db.StoreMemberships
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.StoreId == store.Id && m.MerchantAccountMembershipId == accountMembership.Id);

    if (storeMembership is not null)
    {
        if (storeMembership.MerchantAccountId != store.MerchantAccountId)
        {
            throw new InvalidOperationException(
                $"E2E seeder detected inconsistent StoreMembership '{storeMembership.Id}' MerchantAccountId.");
        }

        if (storeMembership.Status != MembershipStatus.Active)
        {
            throw new InvalidOperationException(
                $"E2E seeder refused to use non-active StoreMembership '{storeMembership.Id}' (Status={storeMembership.Status}) for user '{userId}'.");
        }

        if (storeMembership.Role != expectedStoreRole)
        {
            throw new InvalidOperationException(
                $"E2E seeder refused to use StoreMembership '{storeMembership.Id}' with unexpected role '{storeMembership.Role}' (expected {expectedStoreRole}).");
        }
    }

    if (accountMembership is not null && storeMembership is not null)
    {
        return;
    }

    var targetNormalizedEmail = await db.Users
        .AsNoTracking()
        .Where(u => u.Id == userId)
        .Select(u => u.NormalizedEmail)
        .SingleOrDefaultAsync();

    IMerchantMembershipSystemProvisioning accountService = new MerchantMembershipService(db, TimeProvider.System);
    IStoreMembershipSystemProvisioning storeService = new StoreMembershipService(db, TimeProvider.System);

    await using var tx = await db.Database.BeginTransactionAsync();
    // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2b -> L3 -> L4.
    await AcquireIdentityEmailLockAsync(db, tx, userId, targetNormalizedEmail);
    if (accountMembership is null)
    {
        var acctResult = await accountService.CreateForSystemProvisioningAsync(
            store.MerchantAccountId,
            userId,
            MerchantAccountMembershipRole.Member,
            candidateHumanActorUserId: null,
            reason: null,
            CancellationToken.None);
        if (!acctResult.Succeeded)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"E2E seeder failed to create MerchantAccountMembership ({acctResult.ErrorCode}): {acctResult.ErrorMessage}");
        }

        accountMembership = acctResult.Value!;
    }

    if (storeMembership is null)
    {
        var storeResult = await storeService.AssignForSystemProvisioningAsync(
            store.MerchantAccountId,
            store.Id,
            accountMembership.Id,
            expectedStoreRole,
            candidateHumanActorUserId: null,
            reason: null,
            CancellationToken.None);
        if (!storeResult.Succeeded)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"E2E seeder failed to assign StoreMembership ({storeResult.ErrorCode}): {storeResult.ErrorMessage}");
        }
    }

    await tx.CommitAsync();
}

static async Task AcquireIdentityEmailLockAsync(
    RetailFlowDbContext db,
    IDbContextTransaction tx,
    Guid userId,
    string? expectedNormalizedEmail)
{
    if (string.IsNullOrWhiteSpace(expectedNormalizedEmail))
    {
        return;
    }

    await AppLockResourceFactory.AcquireAsync(
        db,
        tx,
        AppLockResourceFactory.IdentityEmail(expectedNormalizedEmail),
        AppLockMode.Exclusive,
        CancellationToken.None);

    var currentNormalizedEmail = await db.Users
        .AsNoTracking()
        .Where(u => u.Id == userId)
        .Select(u => u.NormalizedEmail)
        .SingleOrDefaultAsync();

    if (!string.Equals(currentNormalizedEmail, expectedNormalizedEmail, StringComparison.Ordinal))
    {
        throw new InvalidOperationException(
            $"E2E seeder detected concurrent email change for user '{userId}' while acquiring L0 IdentityEmail lock.");
    }
}

static async Task<RetailFlowIdentityUser> EnsurePlatformAdminUserAsync(
    UserManager<RetailFlowIdentityUser> userManager,
    string email,
    string password,
    string displayName)
{
    var user = await userManager.FindByEmailAsync(email);
    if (user is null)
    {
        var adminId = Guid.NewGuid();
        user = new RetailFlowIdentityUser
        {
            Id = adminId,
            StoreId = null,
            IdentityCategory = IdentityCategory.PlatformAdmin,
            UserName = adminId.ToString("N"),
            Email = email.Trim(),
            EmailConfirmed = true,
            DisplayName = displayName,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Failed to create PlatformAdmin user: {string.Join(", ", createResult.Errors.Select(e => e.Code))}");
        }
    }
    else if (user.StoreId is not null || user.IdentityCategory != IdentityCategory.PlatformAdmin)
    {
        throw new InvalidOperationException(
            $"E2E PlatformAdmin user '{email}' exists with mismatched scope/category (StoreId={user.StoreId}, Category={user.IdentityCategory}).");
    }

    if (!await userManager.IsInRoleAsync(user, IdentityRoleNames.PlatformAdmin))
    {
        var roleResult = await userManager.AddToRoleAsync(user, IdentityRoleNames.PlatformAdmin);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Failed to assign PlatformAdmin role: {string.Join(", ", roleResult.Errors.Select(e => e.Code))}");
        }
    }

    return user;
}

static async Task ConfigureTotpMfaAsync(
    UserManager<RetailFlowIdentityUser> userManager,
    RetailFlowDbContext db,
    RetailFlowIdentityUser user,
    string totpSecret,
    string roleLabel)
{
    // Set the secret through Identity so ScopedUserStore protects it at rest.
    var tokenResult = await userManager.SetAuthenticationTokenAsync(
        user,
        "[AspNetUserStore]",
        "AuthenticatorKey",
        totpSecret);
    if (!tokenResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to persist E2E {roleLabel} authenticator key: {string.Join(", ", tokenResult.Errors.Select(e => e.Description))}");
    }

    var enableResult = await userManager.SetTwoFactorEnabledAsync(user, true);
    if (!enableResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to enable E2E {roleLabel} MFA: {string.Join(", ", enableResult.Errors.Select(e => e.Description))}");
    }

    user.IsActive = true;
    user.EmailConfirmed = true;
    user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
    user.MfaPendingExpiresAtUtc = null;
    user.ProtectedPendingAuthenticatorKey = null;
    user.AccessFailedCount = 0;
    user.LockoutEnd = null;
    user.MfaFailedAttempts = 0;
    user.MfaLockoutEndUtc = null;
    user.LastUsedTotpTimeStep = null;

    var updateResult = await userManager.UpdateAsync(user);
    if (!updateResult.Succeeded)
    {
        throw new InvalidOperationException(
            $"Failed to persist E2E {roleLabel} MFA state: {string.Join(", ", updateResult.Errors.Select(e => e.Description))}");
    }

    // Verify the protected Identity token can be read back by AuthService's API.
    var roundTrippedSecret = await userManager.GetAuthenticatorKeyAsync(user);
    if (!string.Equals(roundTrippedSecret, totpSecret, StringComparison.Ordinal))
    {
        throw new InvalidOperationException($"E2E {roleLabel} authenticator key failed the Identity store round-trip check.");
    }

    await userManager.UpdateSecurityStampAsync(user);

    // A previous failed attempt must not leave a pre-authentication challenge in a reused E2E database.
    await db.MfaChallenges
        .Where(challenge => challenge.UserId == user.Id)
        .ExecuteDeleteAsync();

    await db.SessionTickets.Where(ticket => ticket.UserId == user.Id).ExecuteDeleteAsync();
}

static string ValidateTotpSecret(string secret, string envVarName = "E2E_MERCHANT_TOTP_SECRET")
{
    var normalized = secret.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
    const string base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    if (normalized.Length != 32 || normalized.Any(character => !base32Alphabet.Contains(character)))
    {
        throw new InvalidOperationException(
            $"{envVarName} must be a canonical 32-character Base32 value (20 secret bytes).");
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
