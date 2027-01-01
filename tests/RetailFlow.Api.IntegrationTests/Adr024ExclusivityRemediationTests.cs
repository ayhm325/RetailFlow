using System.Net;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.IntegrationTests.Helpers;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// ADR-024 v3 remediation regression suite against real SQL Server:
/// - Concurrent cross-company invitation acceptance serialized by L0 IdentityEmail lock.
/// - FoundingOwnerUserId / FoundingOwnerEmail exclusivity &amp; mismatch rejection.
/// - Two-way PlatformAdmin exclusivity (Admin -&gt; Customer and Customer -&gt; Admin).
/// - SignInStoreUserAsync rejects StoreManager without Customer fallback.
/// - StoreId-scoped RevokeStoreInvitationAsync rejects cross-store &amp; FoundingOwner revoking StoreStaff.
/// - ScopedUserStore Company(A) isolation and Role &lt;-&gt; IdentityCategory enforcement.
/// - StoreMembershipService.AssignAsync rejects mismatched IdentityCategory.
/// </summary>
public sealed class Adr024ExclusivityRemediationTests
{
    private const string StrongPassword = "RetailFlow!Str0ng#Pass2026";

    private static WebApplicationFactory<Program> CreateFactory(string connectionString) =>
        new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("environment", "Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var settings = new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:RetailFlow"] = connectionString,
                        ["RETAILFLOW_CONNECTION"] = connectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:UseRedis"] = "false",
                        ["BreachedPassword:Enabled"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(settings);
                    config.AddInMemoryCollection(settings);
                });
                builder.ConfigureTestServices(services =>
                {
                    services.Configure<PlatformSecurityOptions>(o => o.RequireMerchantMfa = false);
                });
            });

    private static async Task EnsureRolesAsync(RoleManager<RetailFlowIdentityRole> roleManager)
    {
        foreach (var (role, name) in new[]
                 {
                     (AppRole.PlatformAdmin, IdentityRoleNames.PlatformAdmin),
                     (AppRole.MerchantOwner, IdentityRoleNames.MerchantOwner),
                     (AppRole.Customer, IdentityRoleNames.Customer)
                 })
        {
            if (!await roleManager.RoleExistsAsync(name))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.GetSystemRoleId(role),
                    Name = name,
                    NormalizedName = name.ToUpperInvariant()
                });
            }
        }
    }

    private static async Task<(MerchantAccount Account, Store Store, Guid FounderUserId)> SeedActiveCompanyWithStoreAsync(
        IServiceProvider sp,
        string prefix)
    {
        var db = sp.GetRequiredService<RetailFlowDbContext>();
        var userManager = sp.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = sp.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        var scopeAccessor = sp.GetRequiredService<IIdentityLookupScopeAccessor>();
        var now = DateTimeOffset.UtcNow;

        await EnsureRolesAsync(roleManager);

        var account = MerchantAccount.Create(
            Guid.NewGuid(),
            $"{prefix} Co",
            now,
            slug: $"{prefix}-{Guid.NewGuid():N}"[..16]);
        db.MerchantAccounts.Add(account);

        var store = Store.Create(
            Guid.NewGuid(),
            account.Id,
            $"{prefix} Store",
            $"{prefix}-st-{Guid.NewGuid():N}"[..18],
            StoreType.OnlineOnly,
            StoreStatus.Active,
            now);
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var (foId, _) = await TestIdentityProvisioner.SeedDesignatedFoundingOwnerAsync(
            sp,
            account,
            $"fo.{prefix}.{Guid.NewGuid():N}@example.test",
            $"{prefix} Founder",
            StrongPassword);
        scopeAccessor.Clear();

        return (account, store, foId);
    }

    private static async Task<Guid> SeedPlatformAdminAsync(IServiceProvider sp, string email)
    {
        var userManager = sp.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = sp.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        var scopeAccessor = sp.GetRequiredService<IIdentityLookupScopeAccessor>();
        await EnsureRolesAsync(roleManager);

        var adminId = Guid.NewGuid();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
        var admin = new RetailFlowIdentityUser
        {
            Id = adminId,
            UserName = adminId.ToString("N"),
            Email = email,
            DisplayName = "Platform Admin",
            StoreId = null,
            IdentityCategory = IdentityCategory.PlatformAdmin,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.True((await userManager.CreateAsync(admin, StrongPassword)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
        scopeAccessor.Clear();
        return adminId;
    }

    [Fact]
    public async Task L0_ConcurrentCrossCompanyInvitationAcceptance_AllowsAtMostOneCompany()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        Guid companyAId, storeAId, foAId, companyBId, storeBId, foBId;
        var sharedEmail = $"race.{Guid.NewGuid():N}@example.test";
        string tokenA, tokenB;

        using (var seed = factory.Services.CreateScope())
        {
            var (accA, stA, fA) = await SeedActiveCompanyWithStoreAsync(seed.ServiceProvider, "racea");
            var (accB, stB, fB) = await SeedActiveCompanyWithStoreAsync(seed.ServiceProvider, "raceb");
            companyAId = accA.Id; storeAId = stA.Id; foAId = fA;
            companyBId = accB.Id; storeBId = stB.Id; foBId = fB;

            var invSvc = seed.ServiceProvider.GetRequiredService<IMerchantAccountInvitationService>();
            var invA = await invSvc.CreateAsync(
                companyAId,
                foAId,
                new CreateMerchantAccountInvitationRequest(sharedEmail, MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeAId, StoreMembershipRole.StoreManager),
                CancellationToken.None);
            Assert.True(invA.Succeeded, invA.ErrorMessage);
            tokenA = invA.Value!.RawToken;

            var invB = await invSvc.CreateAsync(
                companyBId,
                foBId,
                new CreateMerchantAccountInvitationRequest(sharedEmail, MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeBId, StoreMembershipRole.StoreManager),
                CancellationToken.None);
            Assert.True(invB.Succeeded, invB.ErrorMessage);
            tokenB = invB.Value!.RawToken;
        }

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<bool> AcceptAsync(Guid storeId, string token)
        {
            using var scope = factory.Services.CreateScope();
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            await startGate.Task;
            try
            {
                await auth.AcceptMerchantInvitationAsync(
                    storeId,
                    new AcceptMerchantInvitationCommand(token, "Race User", StrongPassword),
                    CancellationToken.None);
                return true;
            }
            catch (IdentityOperationException)
            {
                return false;
            }
        }

        var t1 = Task.Run(() => AcceptAsync(storeAId, tokenA));
        var t2 = Task.Run(() => AcceptAsync(storeBId, tokenB));
        startGate.SetResult();
        var results = await Task.WhenAll(t1, t2);

        Assert.Equal(1, results.Count(r => r));
        Assert.Equal(1, results.Count(r => !r));

        using var verify = factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var normalized = sharedEmail.ToUpperInvariant();
        var companyIds = await (
            from mam in db.MerchantAccountMemberships.AsNoTracking()
            join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
            where u.NormalizedEmail == normalized && mam.Status != MembershipStatus.Revoked
            select mam.MerchantAccountId)
            .Distinct()
            .ToListAsync();
        Assert.Single(companyIds);
    }

    [Fact]
    public async Task FoundingOwnerUserId_RejectsCrossCompany_And_EmailMismatch()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var adminEmail = $"pa.{Guid.NewGuid():N}@example.test";
        var adminId = await SeedPlatformAdminAsync(scope.ServiceProvider, adminEmail);
        var (_, _, fo1Id) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "orig");

        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var auditSvc = scope.ServiceProvider.GetRequiredService<IPlatformAuditLogService>();
        var membershipSvc = scope.ServiceProvider.GetRequiredService<IMerchantMembershipService>();
        var svc = new RetailFlow.Infrastructure.Stores.PlatformMerchantAccountService(
            db,
            auditSvc,
            membershipSvc,
            TimeProvider.System,
            TestCurrentActorAccessor.ForPlatformAdmin(adminId),
            dataProtectionProvider: null,
            authService: Helpers.TestPlatformAuthServiceStub.CreateForActor(adminId));
        var actor = new PlatformAuditActor(adminId, adminEmail);

        // 1. Existing FoundingOwner from Company 1 MUST be rejected for Company 2.
        var crossCompany = await svc.CreateAsync(
            new CreatePlatformMerchantAccountCommand(
                Name: "Blocked Co",
                FoundingOwnerUserId: fo1Id,
                FoundingOwnerEmail: null,
                Reason: "Test cross-company block",
                Slug: $"blk-{Guid.NewGuid():N}"[..16],
                TwoFactorCode: Helpers.TestPlatformAuthServiceStub.AcceptedCode),
            actor,
            CancellationToken.None);
        Assert.False(crossCompany.Succeeded);
        Assert.Equal("CrossCompanyIdentityConflict", crossCompany.ErrorCode);

        // 2. Mismatched FoundingOwnerUserId + FoundingOwnerEmail MUST be rejected.
        var mismatch = await svc.CreateAsync(
            new CreatePlatformMerchantAccountCommand(
                Name: "Mismatch Co",
                FoundingOwnerUserId: fo1Id,
                FoundingOwnerEmail: "different@example.test",
                Reason: "Test mismatch",
                Slug: $"msm-{Guid.NewGuid():N}"[..16],
                TwoFactorCode: Helpers.TestPlatformAuthServiceStub.AcceptedCode),
            actor,
            CancellationToken.None);
        Assert.False(mismatch.Succeeded);
    }

    [Fact]
    public async Task PlatformAdmin_TwoWayExclusivity_BlocksCustomerThenAdmin()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var (_, store, _) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "twoway");
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var sharedEmail = $"custfirst.{Guid.NewGuid():N}@example.test";

        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
        var customer = await auth.RegisterCustomerAsync(
            store.Id,
            new RegisterCustomerCommand(sharedEmail, "Shopper", StrongPassword),
            CancellationToken.None);
        Assert.NotNull(customer);
        scopeAccessor.Clear();

        // Direction 2: Creating PlatformAdmin with an existing Customer email MUST throw.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            auth.EnsurePlatformAdminAsync(sharedEmail, "Blocked Admin", StrongPassword, CancellationToken.None));
    }

    [Fact]
    public async Task CustomerLogin_RejectsStoreManagerWithoutCustomerFallback()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var (_, store, _) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "nofb");
        var mgrEmail = $"mgronly.{Guid.NewGuid():N}@example.test";
        await TestIdentityProvisioner.CreateMerchantOwnerAsync(
            scope.ServiceProvider,
            store.Id,
            new CreateMerchantUserCommand(mgrEmail, "Manager Only", StrongPassword),
            CancellationToken.None);

        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));

        var result = await auth.SignInStoreUserAsync(
            store.Id,
            new LoginCommand(mgrEmail, StrongPassword),
            CancellationToken.None);
        Assert.Equal(AuthSignInOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task ScopedUserStore_IsolatesCompanyScope_And_EnforcesRoleCategoryAlignment()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var (companyA, storeA, _) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "isoa");
        var (_, _, foBId) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "isob");

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();

        // 1. Company(A) MUST NOT see Company(B)'s FoundingOwner.
        scopeAccessor.SetCurrent(IdentityLookupScope.ForCompany(companyA.Id));
        var crossCompanyLookup = await userManager.FindByIdAsync(foBId.ToString());
        Assert.Null(crossCompanyLookup);

        // 2. Store scope MUST reject assigning MerchantOwner role to a Customer identity.
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA.Id));
        var cust = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            UserName = Guid.NewGuid().ToString("N"),
            Email = $"custrole.{Guid.NewGuid():N}@example.test",
            DisplayName = "Customer",
            StoreId = storeA.Id,
            IdentityCategory = IdentityCategory.Customer,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.True((await userManager.CreateAsync(cust, StrongPassword)).Succeeded);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            userManager.AddToRoleAsync(cust, IdentityRoleNames.MerchantOwner));
    }

    [Fact]
    public async Task RevokeStoreInvitationAsync_RejectsCrossStore_And_FoundingOwnerForStoreStaff()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var (company, store1, foId) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "revk");

        var store2 = Store.Create(
            Guid.NewGuid(),
            company.Id,
            "revk Store 2",
            $"revk-s2-{Guid.NewGuid():N}"[..18],
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        db.Stores.Add(store2);
        await db.SaveChangesAsync();

        var invSvc = scope.ServiceProvider.GetRequiredService<IMerchantAccountInvitationService>();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();

        // Appoint a StoreManager (Member, StoreManager) for Store 1.
        var mgrEmail = $"mgr1.{Guid.NewGuid():N}@example.test";
        var mgrInv = await invSvc.CreateAsync(
            company.Id,
            foId,
            new CreateMerchantAccountInvitationRequest(mgrEmail, MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1.Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(mgrInv.Succeeded, mgrInv.ErrorMessage);
        var mgr = await auth.AcceptMerchantInvitationAsync(
            store1.Id,
            new AcceptMerchantInvitationCommand(mgrInv.Value!.RawToken, "Mgr 1", StrongPassword),
            CancellationToken.None);

        // Store 1 manager invites StoreStaff.
        var staffEmail = $"staff1.{Guid.NewGuid():N}@example.test";
        var staffInv = await invSvc.CreateAsync(
            company.Id,
            mgr.UserId,
            new CreateMerchantAccountInvitationRequest(staffEmail, MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1.Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(staffInv.Succeeded, staffInv.ErrorMessage);
        var staffInvId = staffInv.Value!.Invitation.Id;

        // 1. Cross-store revoke attempt (passing store2.Id) MUST return NotFound.
        var wrongStore = await invSvc.RevokeStoreInvitationAsync(company.Id, store2.Id, staffInvId, mgr.UserId, CancellationToken.None);
        Assert.False(wrongStore.Succeeded);
        Assert.Equal("NotFound", wrongStore.ErrorCode);

        // 2. FoundingOwner attempting to revoke StoreStaff invitation MUST return Forbidden.
        var foAttempt = await invSvc.RevokeStoreInvitationAsync(company.Id, store1.Id, staffInvId, foId, CancellationToken.None);
        Assert.False(foAttempt.Succeeded);
        Assert.Equal("Forbidden", foAttempt.ErrorCode);

        // 3. Store 1 manager revoking with exact store1.Id MUST succeed.
        var ok = await invSvc.RevokeStoreInvitationAsync(company.Id, store1.Id, staffInvId, mgr.UserId, CancellationToken.None);
        Assert.True(ok.Succeeded, ok.ErrorMessage);
    }

    [Fact]
    public async Task TransactionLockCoordinator_RejectsL0AfterL2OnSameTransaction()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var (company, _, _) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "lockord");

        await using var tx = await db.Database.BeginTransactionAsync();
        await AppLockResourceFactory.AcquireAsync(
            db,
            tx,
            AppLockResourceFactory.MerchantAccountOwnerSet(company.Id),
            AppLockMode.Exclusive,
            CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AppLockResourceFactory.AcquireAsync(
                db,
                tx,
                AppLockResourceFactory.IdentityEmail("violation@example.test"),
                AppLockMode.Exclusive,
                CancellationToken.None));
        Assert.Contains("AppLock hierarchy violation", ex.Message, StringComparison.Ordinal);
        await tx.RollbackAsync();
    }

    [Fact]
    public async Task ScopedUserStore_FindByEmailAsync_ThrowsAmbiguous_WhileCategoryAwareLookupSucceeds()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var (_, store, _) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "ambig");
        var sharedEmail = $"dual.{Guid.NewGuid():N}@example.test";

        var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(
            scope.ServiceProvider,
            store.Id,
            new CreateMerchantUserCommand(sharedEmail, "Store Mgr", StrongPassword),
            CancellationToken.None);

        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var custId = Guid.NewGuid();
        var custUser = new RetailFlowIdentityUser
        {
            Id = custId,
            UserName = custId.ToString("N"),
            Email = sharedEmail,
            DisplayName = "Store Customer",
            StoreId = store.Id,
            IdentityCategory = IdentityCategory.Customer,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        var custCreate = await userManager.CreateAsync(custUser, StrongPassword);
        Assert.True(custCreate.Succeeded, string.Join("; ", custCreate.Errors.Select(e => $"{e.Code}: {e.Description}")));
        var custRole = await userManager.AddToRoleAsync(custUser, IdentityRoleNames.Customer);
        Assert.True(custRole.Succeeded, string.Join("; ", custRole.Errors.Select(e => $"{e.Code}: {e.Description}")));

        await Assert.ThrowsAsync<AmbiguousIdentityLookupException>(() =>
            userManager.FindByEmailAsync(sharedEmail));

        var categoryLookup = scope.ServiceProvider.GetRequiredService<IUserStore<RetailFlowIdentityUser>>() as ICategoryAwareUserLookup;
        Assert.NotNull(categoryLookup);

        var resolvedCust = await categoryLookup!.FindByEmailAndCategoryAsync(
            IdentityLookupScope.ForStore(store.Id),
            sharedEmail,
            IdentityCategory.Customer,
            CancellationToken.None);
        var resolvedMgr = await categoryLookup.FindByEmailAndCategoryAsync(
            IdentityLookupScope.ForStore(store.Id),
            sharedEmail,
            IdentityCategory.StoreManager,
            CancellationToken.None);

        Assert.Equal(custId, resolvedCust!.Id);
        Assert.Equal(mgrDto.UserId, resolvedMgr!.Id);
    }

    [Fact]
    public async Task ScopedUserStore_UpdateAsync_BlocksDetachedEmailChangeToPlatformAdmin()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var (_, store, _) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "chg");
        var adminEmail = $"admin.{Guid.NewGuid():N}@example.test";
        await SeedPlatformAdminAsync(scope.ServiceProvider, adminEmail);

        var custEmail = $"cust.{Guid.NewGuid():N}@example.test";
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
        var cust = await auth.RegisterCustomerAsync(
            store.Id,
            new RegisterCustomerCommand(custEmail, "Cust", StrongPassword),
            CancellationToken.None);
        Assert.NotNull(cust);

        // Simulate Detached entity email mutation bypassing SetEmailAsync.
        using var detachedScope = factory.Services.CreateScope();
        var detachedDb = detachedScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var detachedUser = await detachedDb.Users.AsNoTracking().SingleAsync(u => u.Id == cust!.UserId);
        detachedUser.Email = adminEmail;
        detachedUser.NormalizedEmail = adminEmail.ToUpperInvariant();

        var detachedScopeAccessor = detachedScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        detachedScopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
        var detachedUserManager = detachedScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();

        var result = await detachedUserManager.UpdateAsync(detachedUser);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Code == "PlatformAdminEmailConflict");
    }

    [Fact]
    public async Task PlatformAdmin_TwoWayExclusivity_BlocksAdminThenCustomer()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var (_, store, _) = await SeedActiveCompanyWithStoreAsync(scope.ServiceProvider, "admfirst");
        var sharedEmail = $"admfirst.{Guid.NewGuid():N}@example.test";
        await SeedPlatformAdminAsync(scope.ServiceProvider, sharedEmail);

        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));

        var cust = await auth.RegisterCustomerAsync(
            store.Id,
            new RegisterCustomerCommand(sharedEmail, "Blocked Cust", StrongPassword),
            CancellationToken.None);
        Assert.Null(cust);
    }

    [Fact]
    public async Task CompanyLogin_RejectsSuspendedFoundingOwner()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var account = MerchantAccount.Create(Guid.NewGuid(), "Susp Co", DateTimeOffset.UtcNow, slug: $"susp-{Guid.NewGuid():N}"[..16]);
        db.MerchantAccounts.Add(account);
        await db.SaveChangesAsync();

        var foEmail = $"nondesigfo.{Guid.NewGuid():N}@example.test";
        // Seed a valid designated FoundingOwner first, then a second NON-designated Owner membership and suspend it
        // (SQL Server trigger forbids suspending the designated FoundingOwner directly).
        await TestIdentityProvisioner.SeedDesignatedFoundingOwnerAsync(
            scope.ServiceProvider,
            account,
            $"primaryfo.{Guid.NewGuid():N}@example.test",
            "Primary FO",
            StrongPassword);

        var nonDesigId = Guid.NewGuid();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<RetailFlowIdentityUser>>();
        var merchantRoleId = await db.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName == IdentityRoleNames.MerchantOwner.ToUpperInvariant())
            .Select(r => r.Id)
            .SingleAsync();
        var nonDesigUser = new RetailFlowIdentityUser
        {
            Id = nonDesigId,
            UserName = nonDesigId.ToString("N"),
            NormalizedUserName = nonDesigId.ToString("N").ToUpperInvariant(),
            Email = foEmail,
            NormalizedEmail = foEmail.ToUpperInvariant(),
            DisplayName = "Non-Designated Suspended FO",
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        nonDesigUser.PasswordHash = hasher.HashPassword(nonDesigUser, StrongPassword);
        db.Users.Add(nonDesigUser);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = nonDesigId, RoleId = merchantRoleId });
        await db.SaveChangesAsync();

        _ = await TestMembershipSeedHelper.SeedLegacySuspendedOwnerAsync(
            db,
            account.Id,
            nonDesigId,
            "Suspended for test");

        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForCompany(account.Id));

        var signIn = await auth.SignInCompanyFoundingOwnerAsync(
            account.Id,
            new LoginCommand(foEmail, StrongPassword),
            CancellationToken.None);
        Assert.Equal(AuthSignInOutcome.Failed, signIn.Outcome);

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        Assert.Null(await userManager.FindByIdAsync(nonDesigId.ToString()));
    }
}
