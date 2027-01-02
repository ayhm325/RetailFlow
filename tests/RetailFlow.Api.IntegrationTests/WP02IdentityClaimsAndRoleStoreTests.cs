using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Auth;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class WP02IdentityClaimsAndRoleStoreTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public WP02IdentityClaimsAndRoleStoreTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    // --- RoleClaimType protection & ScopedRoleStore DI (Section 4) ---

    [Fact]
    public async Task ScopedUserStore_RoleClaimTypeMutation_AddRemoveReplace_AreRejected_WhileOrdinaryClaimsAllowed()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-uclaim-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var roleClaimType = userManager.Options.ClaimsIdentity.RoleClaimType;
            var user = await userManager.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);

            // Ordinary user claim works
            var ordinaryClaim = new Claim("rf_custom_pref", "dark");
            var addOrdinary = await userManager.AddClaimAsync(user!, ordinaryClaim);
            Assert.True(addOrdinary.Succeeded);

            // Add reserved RoleClaimType must be rejected
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => userManager.AddClaimAsync(user!, new Claim(roleClaimType, nameof(AppRole.MerchantOwner))));

            // AddClaimsAsync with mixed claims (one-shot enumerable) must also reject and not persist either
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => userManager.AddClaimsAsync(user!, [new Claim("rf_other", "1"), new Claim(roleClaimType, nameof(AppRole.Customer))]));

            // ReplaceClaimAsync (old or new is RoleClaimType) must be rejected
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => userManager.ReplaceClaimAsync(user!, ordinaryClaim, new Claim(roleClaimType, nameof(AppRole.MerchantOwner))));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => userManager.ReplaceClaimAsync(user!, new Claim(roleClaimType, nameof(AppRole.Customer)), new Claim("rf_other", "2")));

            // RemoveClaimsAsync with RoleClaimType must be rejected
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => userManager.RemoveClaimAsync(user!, new Claim(roleClaimType, nameof(AppRole.Customer))));

            // Clean up ordinary claim works
            var removeOrdinary = await userManager.RemoveClaimAsync(user!, ordinaryClaim);
            Assert.True(removeOrdinary.Succeeded);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(0, await verifyDb.UserClaims.CountAsync(c => c.UserId == userId && c.ClaimType == roleClaimType));
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task ScopedRoleStore_DiResolution_And_RoleManagerAddRemove_RejectRoleClaimType_WhileOrdinaryAllowed()
    {
        var roleName = $"WP02TestRole_{Guid.NewGuid():N}";
        Guid roleId = Guid.Empty;

        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            var roleStore = scope.ServiceProvider.GetRequiredService<IRoleStore<RetailFlowIdentityRole>>();
            Assert.Equal("ScopedRoleStore", roleStore.GetType().Name);

            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            var identityOptions = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value;
            var roleClaimType = identityOptions.ClaimsIdentity.RoleClaimType;

            var role = new RetailFlowIdentityRole
            {
                Id = Guid.NewGuid(),
                Name = roleName,
                NormalizedName = roleName.ToUpperInvariant()
            };
            var createResult = await roleManager.CreateAsync(role);
            Assert.True(createResult.Succeeded);
            roleId = role.Id;

            // Ordinary role claim succeeds
            var ordinaryRoleClaim = new Claim("rf_role_meta", "ok");
            var addOrdinary = await roleManager.AddClaimAsync(role, ordinaryRoleClaim);
            Assert.True(addOrdinary.Succeeded);

            // RoleManager.AddClaimAsync with RoleClaimType must reach ScopedRoleStore and reject
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => roleManager.AddClaimAsync(role, new Claim(roleClaimType, nameof(AppRole.PlatformAdmin))));

            // RoleManager.RemoveClaimAsync with RoleClaimType must reach ScopedRoleStore and reject
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => roleManager.RemoveClaimAsync(role, new Claim(roleClaimType, nameof(AppRole.PlatformAdmin))));

            // Ordinary role claim removal succeeds
            var removeOrdinary = await roleManager.RemoveClaimAsync(role, ordinaryRoleClaim);
            Assert.True(removeOrdinary.Succeeded);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(0, await verifyDb.RoleClaims.CountAsync(c => c.RoleId == roleId && c.ClaimType == roleClaimType));
        }
        finally
        {
            if (roleId != Guid.Empty)
            {
                await using var db = _fixture.CreateDbContext();
                await db.RoleClaims.Where(rc => rc.RoleId == roleId).ExecuteDeleteAsync();
                await db.Roles.Where(r => r.Id == roleId).ExecuteDeleteAsync();
            }
        }
    }

    // --- StoreId edge cases (Scenarios #5, #6, #7, #8) ---

    [Fact]
    public async Task StoreAsync_StoreIdClaimEdgeCases_MissingDuplicateMalformedEmpty_AllRejectTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-sid-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var stamp = await GetSecurityStampAsync(userId);

            // #5 Missing store_id
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, storeIds: [], [nameof(AppRole.Customer)], [stamp]),
                IdentityLookupScope.ForStore(storeId),
                userId);

            // #6 Duplicate store_id
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, storeIds: [storeId.ToString(), storeId.ToString()], [nameof(AppRole.Customer)], [stamp]),
                IdentityLookupScope.ForStore(storeId),
                userId);

            // #7 Malformed store_id
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, storeIds: ["not-a-guid"], [nameof(AppRole.Customer)], [stamp]),
                IdentityLookupScope.ForStore(storeId),
                userId);

            // #8 Guid.Empty store_id
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, storeIds: [Guid.Empty.ToString()], [nameof(AppRole.Customer)], [stamp]),
                IdentityLookupScope.ForStore(storeId),
                userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- SecurityStamp validation on StoreAsync & RenewAsync (Scenarios #11-#14) ---

    [Fact]
    public async Task StoreAsync_SecurityStampValidation_MissingDuplicateEmptyStaleReject_ValidPersists()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? validKey = null;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-stamp-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var stamp = await GetSecurityStampAsync(userId);

            // #12 Missing SecurityStamp
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], securityStamps: []),
                IdentityLookupScope.ForStore(storeId),
                userId);

            // #13 Duplicate SecurityStamp
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], securityStamps: [stamp, stamp]),
                IdentityLookupScope.ForStore(storeId),
                userId);

            // Empty SecurityStamp
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], securityStamps: [""]),
                IdentityLookupScope.ForStore(storeId),
                userId);

            // #14 Stale SecurityStamp
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], securityStamps: ["stale-stamp-value"]),
                IdentityLookupScope.ForStore(storeId),
                userId);

            // #11 Valid SecurityStamp persists ticket
            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));
            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
            var ticket = CreateTicket(BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], securityStamps: [stamp]));

            validKey = await ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);
            Assert.False(string.IsNullOrWhiteSpace(validKey));

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(1, await verifyDb.SessionTickets.CountAsync(t => t.Key == validKey && t.UserId == userId));
        }
        finally
        {
            await CleanupAsync([userId], [storeId], validKey);
        }
    }

    [Fact]
    public async Task RenewAsync_Scoped_StaleSecurityStamp_And_InactiveUser_RejectRenewal()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? issuedKey = null;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-renew-stamp-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var stamp = await GetSecurityStampAsync(userId);
            var principal = BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], [stamp]);
            var ticket = CreateTicket(principal);

            await using (var issueScope = _fixture.CreateAsyncScope())
            {
                issueScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var store = issueScope.ServiceProvider.GetRequiredService<ITicketStore>();
                issuedKey = await store.StoreAsync(ticket, CreateHttpContext(issueScope.ServiceProvider), CancellationToken.None);
            }

            // Rotate security stamp in DB
            await using (var rotateScope = _fixture.CreateAsyncScope())
            {
                rotateScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var um = rotateScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var u = await um.FindByIdAsync(userId.ToString());
                Assert.True((await um.UpdateSecurityStampAsync(u!)).Succeeded);
            }

            // Scoped RenewAsync with old stamp must reject
            await using (var renewScope = _fixture.CreateAsyncScope())
            {
                renewScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var store = renewScope.ServiceProvider.GetRequiredService<ITicketStore>();
                await Assert.ThrowsAsync<SessionRenewalRejectedException>(
                    () => store.RenewAsync(issuedKey, ticket, CreateHttpContext(renewScope.ServiceProvider), CancellationToken.None));
            }

            // Also test inactive user with current stamp on scoped RenewAsync
            var newStamp = await GetSecurityStampAsync(userId);
            await using (var db = _fixture.CreateDbContext())
            {
                await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
            }

            await using (var inactiveRenewScope = _fixture.CreateAsyncScope())
            {
                inactiveRenewScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var store = inactiveRenewScope.ServiceProvider.GetRequiredService<ITicketStore>();
                var freshTicket = CreateTicket(BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], [newStamp]));
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => store.RenewAsync(issuedKey, freshTicket, CreateHttpContext(inactiveRenewScope.ServiceProvider), CancellationToken.None));
            }
        }
        finally
        {
            await CleanupAsync([userId], [storeId], issuedKey);
        }
    }

    // --- Pre-existing RoleClaimType collisions in DB (Scenario #22) ---

    [Fact]
    public async Task StoreAsync_PreExistingUserRoleClaimCollisionInDb_RejectsWithoutRepairing()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? validKey = null;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-ucol-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var stamp = await GetSecurityStampAsync(userId);

            // Seed a RoleClaimType row directly into AspNetUserClaims (bypassing ScopedUserStore)
            // matching Customer so even a matching-value collision is caught
            await using (var db = _fixture.CreateDbContext())
            {
                db.UserClaims.Add(new IdentityUserClaim<Guid>
                {
                    UserId = userId,
                    ClaimType = ClaimTypes.Role,
                    ClaimValue = nameof(AppRole.Customer)
                });
                await db.SaveChangesAsync();
            }

            // StoreAsync must reject and leave DB claim untouched (no silent repair)
            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], [stamp]),
                IdentityLookupScope.ForStore(storeId),
                userId);

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                Assert.Equal(1, await verifyDb.UserClaims.CountAsync(c => c.UserId == userId && c.ClaimType == ClaimTypes.Role));
                Assert.Equal(0, await verifyDb.SessionTickets.CountAsync(t => t.UserId == userId));
            }
        }
        finally
        {
            await CleanupAsync([userId], [storeId], validKey);
        }
    }

    [Fact]
    public async Task StoreAsync_PreExistingRoleClaimCollisionInDb_RejectsTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        int insertedRoleClaimId = 0;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-rcol-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var stamp = await GetSecurityStampAsync(userId);

            await using (var db = _fixture.CreateDbContext())
            {
                var customerRoleId = await db.Roles
                    .Where(r => r.NormalizedName == nameof(AppRole.Customer).ToUpperInvariant())
                    .Select(r => r.Id)
                    .SingleAsync();

                var rc = new IdentityRoleClaim<Guid>
                {
                    RoleId = customerRoleId,
                    ClaimType = ClaimTypes.Role,
                    ClaimValue = nameof(AppRole.MerchantOwner)
                };
                db.RoleClaims.Add(rc);
                await db.SaveChangesAsync();
                insertedRoleClaimId = rc.Id;
            }

            await AssertStoreRejectedAsync(
                BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], [stamp]),
                IdentityLookupScope.ForStore(storeId),
                userId);
        }
        finally
        {
            if (insertedRoleClaimId != 0)
            {
                await using var db = _fixture.CreateDbContext();
                await db.RoleClaims.Where(rc => rc.Id == insertedRoleClaimId).ExecuteDeleteAsync();
            }

            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- A2-D2 Public unscoped renewal & Scoped principal role refresh (Section 8) ---

    [Fact]
    public async Task RenewAsync_PublicUnscoped_RenewsExistingTicketClampedToAbsolute_WithoutIdentityLookup()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? issuedKey = null;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-pub-renew-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var stamp = await GetSecurityStampAsync(userId);
            var principal = BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], [stamp]);
            var ticket = CreateTicket(principal);

            await using (var issueScope = _fixture.CreateAsyncScope())
            {
                issueScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var store = issueScope.ServiceProvider.GetRequiredService<ITicketStore>();
                issuedKey = await store.StoreAsync(ticket, CreateHttpContext(issueScope.ServiceProvider), CancellationToken.None);
            }

            // Unscoped public renewal (Scope == null) MUST fail closed with SessionRenewalRejectedException.
            await using (var publicScope = _fixture.CreateAsyncScope())
            {
                publicScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().Clear();
                var store = publicScope.ServiceProvider.GetRequiredService<ITicketStore>();
                await Assert.ThrowsAsync<RetailFlow.Api.Auth.SessionRenewalRejectedException>(() =>
                    store.RenewAsync(issuedKey, ticket, CreateHttpContext(publicScope.ServiceProvider), CancellationToken.None));
            }

            await using var verifyDb = _fixture.CreateDbContext();
            var persisted = await verifyDb.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == issuedKey);
            Assert.True(persisted.ExpiresAtUtc <= persisted.AbsoluteExpiresAtUtc);
        }
        finally
        {
            await CleanupAsync([userId], [storeId], issuedKey);
        }
    }

    [Fact]
    public async Task ScopedRequest_RemovedMerchantOwnerRole_RegeneratesPrincipalAndDeniesMerchantEndpoint()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var slug = $"wp02-role-ref-{suffix}";
        var email = $"merchant-{suffix}@test.local";
        Guid storeId = Guid.Empty;
        Guid userId = Guid.Empty;

        try
        {
            await using var factory = CreateFactory();

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = true
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            // Create store + dual-role user (Customer + MerchantOwner)
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(seedScope.ServiceProvider);
                var store = await platform.CreateStoreAsync(
                    new CreateStoreCommand($"WP02 Refresh {suffix}", slug, StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
                    CancellationToken.None);
                storeId = store.Id;
                Assert.True(await platform.ApproveStoreAsync(storeId, CancellationToken.None));

                seedScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));

                var dto = await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                    factory.Services,
                    client,
                    slug,
                    storeId,
                    email,
                    "Dual Role Merchant",
                    "Str0ngPassphrase!2026");
                userId = dto.UserId;

                var rm = seedScope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
                if (!await rm.RoleExistsAsync(nameof(AppRole.MerchantOwner)))
                {
                    await rm.CreateAsync(new RetailFlowIdentityRole
                    {
                        Id = Guid.NewGuid(),
                        Name = nameof(AppRole.MerchantOwner),
                        NormalizedName = nameof(AppRole.MerchantOwner).ToUpperInvariant()
                    });
                }

                // Logout storefront session before mutating IdentityCategory to StoreManager
                var logoutResp = await client.PostAsync($"/api/stores/{slug}/auth/logout", null);
                Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);

                var seedDb = seedScope.ServiceProvider.GetRequiredService<RetailFlow.Infrastructure.Persistence.RetailFlowDbContext>();
                var merchantRoleId = await seedDb.Roles
                    .AsNoTracking()
                    .Where(r => r.NormalizedName == nameof(AppRole.MerchantOwner).ToUpperInvariant())
                    .Select(r => r.Id)
                    .SingleAsync();
                // Seed legacy dual-role DB row directly to avoid weakening ScopedUserStore.EnsureRoleAllowedInScope.
                seedDb.UserRoles.Add(new IdentityUserRole<Guid> { UserId = userId, RoleId = merchantRoleId });
                await seedDb.Users.Where(u => u.Id == userId)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreManager));
                await seedDb.SaveChangesAsync();
                await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(seedDb, storeId, userId);
            }

            var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/auth/login",
                new LoginCommand(email, "Str0ngPassphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // Merchant endpoint succeeds initially
            var okResp = await client.GetAsync($"/api/stores/{slug}/merchant/orders");
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

            // Remove MerchantOwner role directly in DB (without changing SecurityStamp)
            await using (var db = _fixture.CreateDbContext())
            {
                var merchantRoleId = await db.Roles
                    .Where(r => r.NormalizedName == nameof(AppRole.MerchantOwner).ToUpperInvariant())
                    .Select(r => r.Id)
                    .SingleAsync();
                await db.UserRoles
                    .Where(ur => ur.UserId == userId && ur.RoleId == merchantRoleId)
                    .ExecuteDeleteAsync();

                // Stage 2 MerchantPortal authorization is backed by StoreMembership; revoke it
                // alongside the legacy MerchantOwner role so the next request fails closed with 403.
                var accountMembershipIds = await db.MerchantAccountMemberships
                    .Where(m => m.UserId == userId)
                    .Select(m => m.Id)
                    .ToArrayAsync();
                if (accountMembershipIds.Length > 0)
                {
                    var storeMembership = await db.StoreMemberships
                        .SingleOrDefaultAsync(sm => sm.StoreId == storeId && accountMembershipIds.Contains(sm.MerchantAccountMembershipId));
                    if (storeMembership is not null)
                    {
                        storeMembership.Revoke("TestRoleRemoved", DateTimeOffset.UtcNow);
                        await db.SaveChangesAsync();
                    }
                }
            }

            // Next eligible scoped request triggers SecurityStampValidator (ValidationInterval=0),
            // regenerates principal with only Customer, and denies Merchant endpoint with 403.
            var deniedResp = await client.GetAsync($"/api/stores/{slug}/merchant/orders");
            Assert.Equal(HttpStatusCode.Forbidden, deniedResp.StatusCode);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- Corrective Pass: Pre-Authorization claim collision detection & Renewal rejection (Tests A-E) ---

    [Fact]
    public async Task Corrective_TestA_PreAuth_UserRoleClaimCollision_RejectedBeforeAuthorization_AndEndpointHandlerNeverExecutes()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var slug = $"wp02-preauth-uc-{suffix}";
        var originalStoreName = $"WP02 PreAuth UC {suffix}";
        var email = $"cust-{suffix}@test.local";
        Guid storeId = Guid.Empty;
        Guid userId = Guid.Empty;

        try
        {
            await using var factory = CreateFactory();

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = true
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(seedScope.ServiceProvider);
                var store = await platform.CreateStoreAsync(
                    new CreateStoreCommand(originalStoreName, slug, StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
                    CancellationToken.None);
                storeId = store.Id;
                Assert.True(await platform.ApproveStoreAsync(storeId, CancellationToken.None));
            }

            userId = (await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                client,
                slug,
                storeId,
                email,
                "Customer Only",
                "Str0ngPassphrase!2026")).UserId;

            // Direct SQL/DB insert into AspNetUserClaims (without changing SecurityStamp)
            await using (var db = _fixture.CreateDbContext())
            {
                await using var scope = factory.Services.CreateAsyncScope();
                var roleClaimType = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.RoleClaimType;
                db.UserClaims.Add(new IdentityUserClaim<Guid>
                {
                    UserId = userId,
                    ClaimType = roleClaimType,
                    ClaimValue = nameof(AppRole.MerchantOwner)
                });
                await db.SaveChangesAsync();
            }

            // Attempt mutating Merchant endpoint: must be rejected BEFORE Authorization & handler execution
            var resp = await client.PutAsJsonAsync(
                $"/api/stores/{slug}/merchant/branding",
                new UpdateStoreBrandingCommand("Tampered Name", null, null, null, null));

            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            Assert.True(resp.Headers.TryGetValues("Set-Cookie", out var setCookies));
            Assert.Contains(setCookies, h =>
                h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal) &&
                h.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

            await using var verifyDb = _fixture.CreateDbContext();
            var persistedStore = await verifyDb.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
            Assert.Equal(originalStoreName, persistedStore.Name);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task Corrective_TestB_PreAuth_RoleClaimCollisionOnCustomerRole_RejectedBeforeAuthorization_AndEndpointHandlerNeverExecutes()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var slug = $"wp02-preauth-rc-{suffix}";
        var originalStoreName = $"WP02 PreAuth RC {suffix}";
        var email = $"cust-rc-{suffix}@test.local";
        Guid storeId = Guid.Empty;
        Guid userId = Guid.Empty;
        int insertedRoleClaimId = 0;

        try
        {
            await using var factory = CreateFactory();

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = true
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(seedScope.ServiceProvider);
                var store = await platform.CreateStoreAsync(
                    new CreateStoreCommand(originalStoreName, slug, StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
                    CancellationToken.None);
                storeId = store.Id;
                Assert.True(await platform.ApproveStoreAsync(storeId, CancellationToken.None));
            }

            userId = (await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                client,
                slug,
                storeId,
                email,
                "Customer Only",
                "Str0ngPassphrase!2026")).UserId;

            // Direct DB insert into AspNetRoleClaims for Customer role (without changing SecurityStamp)
            await using (var db = _fixture.CreateDbContext())
            {
                await using var scope = factory.Services.CreateAsyncScope();
                var roleClaimType = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.RoleClaimType;
                var customerRoleId = await db.Roles
                    .Where(r => r.NormalizedName == nameof(AppRole.Customer).ToUpperInvariant())
                    .Select(r => r.Id)
                    .SingleAsync();

                var rc = new IdentityRoleClaim<Guid>
                {
                    RoleId = customerRoleId,
                    ClaimType = roleClaimType,
                    ClaimValue = nameof(AppRole.MerchantOwner)
                };
                db.RoleClaims.Add(rc);
                await db.SaveChangesAsync();
                insertedRoleClaimId = rc.Id;
            }

            var resp = await client.PutAsJsonAsync(
                $"/api/stores/{slug}/merchant/branding",
                new UpdateStoreBrandingCommand("Tampered Name RC", null, null, null, null));

            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            Assert.True(resp.Headers.TryGetValues("Set-Cookie", out var setCookies));
            Assert.Contains(setCookies, h =>
                h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal) &&
                h.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

            await using var verifyDb = _fixture.CreateDbContext();
            var persistedStore = await verifyDb.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
            Assert.Equal(originalStoreName, persistedStore.Name);
        }
        finally
        {
            if (insertedRoleClaimId != 0)
            {
                await using var db = _fixture.CreateDbContext();
                await db.RoleClaims.Where(rc => rc.Id == insertedRoleClaimId).ExecuteDeleteAsync();
            }

            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task Corrective_TestC_LegitimateDualRole_CustomerAndMerchantOwner_CanAccessMerchantEndpoint_WithMerchantLifetime()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var slug = $"wp02-dual-{suffix}";
        var newName = $"Updated Dual {suffix}";
        var email = $"dual-{suffix}@test.local";
        Guid storeId = Guid.Empty;
        Guid userId = Guid.Empty;

        try
        {
            await using var factory = CreateFactory();

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = true
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(seedScope.ServiceProvider);
                var store = await platform.CreateStoreAsync(
                    new CreateStoreCommand($"WP02 Dual {suffix}", slug, StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
                    CancellationToken.None);
                storeId = store.Id;
                Assert.True(await platform.ApproveStoreAsync(storeId, CancellationToken.None));

                seedScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));

                userId = (await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                    factory.Services,
                    client,
                    slug,
                    storeId,
                    email,
                    "Dual Role",
                    "Str0ngPassphrase!2026")).UserId;

                // Logout storefront session before mutating IdentityCategory to StoreManager
                var logoutResp = await client.PostAsync($"/api/stores/{slug}/auth/logout", null);
                Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);

                var seedDb = seedScope.ServiceProvider.GetRequiredService<RetailFlow.Infrastructure.Persistence.RetailFlowDbContext>();
                var merchantRoleId = await seedDb.Roles
                    .AsNoTracking()
                    .Where(r => r.NormalizedName == nameof(AppRole.MerchantOwner).ToUpperInvariant())
                    .Select(r => r.Id)
                    .SingleAsync();
                // Seed legacy dual-role DB row directly to avoid weakening ScopedUserStore.EnsureRoleAllowedInScope.
                seedDb.UserRoles.Add(new IdentityUserRole<Guid> { UserId = userId, RoleId = merchantRoleId });
                await seedDb.Users.Where(u => u.Id == userId)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreManager));
                await seedDb.SaveChangesAsync();
                await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(seedDb, storeId, userId);
            }

            var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/auth/login",
                new LoginCommand(email, "Str0ngPassphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            var settingsResp = await client.GetAsync($"/api/stores/{slug}/merchant/settings");
            Assert.Equal(HttpStatusCode.OK, settingsResp.StatusCode);
            var settingsPayload = (await settingsResp.Content.ReadFromJsonAsync<MerchantStoreSettingsDto>())!;

            using var brandReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/merchant/branding");
            brandReq.Headers.TryAddWithoutValidation("If-Match", $"\"{settingsPayload.StoreVersion}\"");
            brandReq.Content = JsonContent.Create(new UpdateStoreBrandingCommand(newName, null, null, null, null));
            var brandResp = await client.SendAsync(brandReq);
            Assert.Equal(HttpStatusCode.OK, brandResp.StatusCode);
            var updatedBranding = (await brandResp.Content.ReadFromJsonAsync<MerchantStoreSettingsDto>())!;
            Assert.Equal(newName, updatedBranding.StoreName);
            Assert.False(string.IsNullOrWhiteSpace(updatedBranding.StoreVersion));

            await using var verifyDb = _fixture.CreateDbContext();
            var persistedStore = await verifyDb.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
            Assert.Equal(newName, persistedStore.Name);
            var ticket = await verifyDb.SessionTickets.AsNoTracking().SingleAsync(t => t.UserId == userId);
            Assert.Equal(TimeSpan.FromHours(24), ticket.AbsoluteExpiresAtUtc - ticket.CreatedAtUtc);
            Assert.Equal(TimeSpan.FromHours(4), ticket.ExpiresAtUtc - ticket.LastSeenAtUtc);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Corrective_TestD_ScopedRenewAsync_WithUserOrRoleClaimCollision_ThrowsSessionRenewalRejectedException(bool useRoleClaimCollision)
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? issuedKey = null;
        int insertedRoleClaimId = 0;

        try
        {
            userId = await CreateUserAsync(storeId, $"wp02-rencol-{useRoleClaimCollision}-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var stamp = await GetSecurityStampAsync(userId);
            var principal = BuildPrincipal(userId, [storeId.ToString()], [nameof(AppRole.Customer)], [stamp]);
            var ticket = CreateTicket(principal);

            await using (var issueScope = _fixture.CreateAsyncScope())
            {
                issueScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var store = issueScope.ServiceProvider.GetRequiredService<ITicketStore>();
                issuedKey = await store.StoreAsync(ticket, CreateHttpContext(issueScope.ServiceProvider), CancellationToken.None);
            }

            DateTimeOffset beforeExpires;
            await using (var db = _fixture.CreateDbContext())
            {
                beforeExpires = await db.SessionTickets
                    .Where(t => t.Key == issuedKey)
                    .Select(t => t.ExpiresAtUtc)
                    .SingleAsync();

                if (useRoleClaimCollision)
                {
                    var customerRoleId = await db.Roles
                        .Where(r => r.NormalizedName == nameof(AppRole.Customer).ToUpperInvariant())
                        .Select(r => r.Id)
                        .SingleAsync();
                    var rc = new IdentityRoleClaim<Guid>
                    {
                        RoleId = customerRoleId,
                        ClaimType = ClaimTypes.Role,
                        ClaimValue = nameof(AppRole.MerchantOwner)
                    };
                    db.RoleClaims.Add(rc);
                    await db.SaveChangesAsync();
                    insertedRoleClaimId = rc.Id;
                }
                else
                {
                    db.UserClaims.Add(new IdentityUserClaim<Guid>
                    {
                        UserId = userId,
                        ClaimType = ClaimTypes.Role,
                        ClaimValue = nameof(AppRole.MerchantOwner)
                    });
                    await db.SaveChangesAsync();
                }
            }

            await using (var renewScope = _fixture.CreateAsyncScope())
            {
                renewScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var store = renewScope.ServiceProvider.GetRequiredService<ITicketStore>();
                await Assert.ThrowsAsync<SessionRenewalRejectedException>(
                    () => store.RenewAsync(issuedKey, ticket, CreateHttpContext(renewScope.ServiceProvider), CancellationToken.None));
            }

            await using var verifyDb = _fixture.CreateDbContext();
            var after = await verifyDb.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == issuedKey);
            Assert.Equal(beforeExpires, after.ExpiresAtUtc);
        }
        finally
        {
            if (insertedRoleClaimId != 0)
            {
                await using var db = _fixture.CreateDbContext();
                await db.RoleClaims.Where(rc => rc.Id == insertedRoleClaimId).ExecuteDeleteAsync();
            }

            await CleanupAsync([userId], [storeId], issuedKey);
        }
    }

    [Fact]
    public async Task Corrective_TestE_PublicUnscopedRequestAndRenewal_SkipsTenantClaimLookup()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var slug = $"wp02-pub-{suffix}";
        var email = $"pub-{suffix}@test.local";
        Guid storeId = Guid.Empty;
        Guid userId = Guid.Empty;

        try
        {
            await using var factory = CreateFactory();

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = true
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(seedScope.ServiceProvider);
                var store = await platform.CreateStoreAsync(
                    new CreateStoreCommand($"WP02 Pub {suffix}", slug, StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
                    CancellationToken.None);
                storeId = store.Id;
                Assert.True(await platform.ApproveStoreAsync(storeId, CancellationToken.None));
            }

            userId = (await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                client,
                slug,
                storeId,
                email,
                "Public Route User",
                "Str0ngPassphrase!2026")).UserId;

            // Public unscoped route (/health/live) succeeds even with an authenticated cookie
            // without running tenant-scoped UserStore/claim collision lookups.
            var healthResp = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);

            // Protected route without IdentityLookupScope fails closed via RetailFlowCookieEvents (401)
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
                var key = await _fixture.CreateDbContext().SessionTickets
                    .Where(t => t.UserId == userId)
                    .Select(t => t.Key)
                    .SingleAsync();
                var ticket = await ticketStore.RetrieveAsync(
                    key,
                    TestPortalOriginsHelper.CreatePortalHttpContext(scope.ServiceProvider, RetailFlow.Api.Auth.PortalKind.Storefront),
                    CancellationToken.None);
                Assert.NotNull(ticket);

                // Unscoped renewal MUST fail closed with SessionRenewalRejectedException.
                scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().Clear();
                await Assert.ThrowsAsync<RetailFlow.Api.Auth.SessionRenewalRejectedException>(() =>
                    ticketStore.RenewAsync(key, ticket!, CreateHttpContext(scope.ServiceProvider), CancellationToken.None));
            }
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- Helpers ---

    private async Task AssertStoreRejectedAsync(
        ClaimsPrincipal principal,
        IdentityLookupScope scopeOverride,
        Guid userIdToCheck)
    {
        var ticket = CreateTicket(principal);

        await using var scope = _fixture.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(scopeOverride);
        var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None));

        await using var db = _fixture.CreateDbContext();
        Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == userIdToCheck));
    }

    private async Task<string> GetSecurityStampAsync(Guid userId)
    {
        await using var db = _fixture.CreateDbContext();
        return (await db.Users.Where(u => u.Id == userId).Select(u => u.SecurityStamp).SingleAsync())!;
    }

    private static ClaimsPrincipal BuildPrincipal(
        Guid userId,
        IReadOnlyList<string> storeIds,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> securityStamps,
        string mfaEnrolled = "false")
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString())
        };

        foreach (var sid in storeIds)
        {
            claims.Add(new Claim("store_id", sid));
        }

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        foreach (var stamp in securityStamps)
        {
            claims.Add(new Claim("AspNet.Identity.SecurityStamp", stamp));
        }

        claims.Add(new Claim("mfa_enrolled", mfaEnrolled));

        if (roles.Contains(nameof(AppRole.PlatformAdmin)))
        {
            claims.Add(new Claim("rf:portal", "platform"));
        }
        else if (roles.Contains(nameof(AppRole.MerchantOwner)))
        {
            claims.Add(new Claim("rf:portal", "merchant"));
        }
        else if (roles.Contains(nameof(AppRole.Customer)))
        {
            claims.Add(new Claim("rf:portal", "storefront"));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["PlatformSecurity:RequireMerchantMfa"] = "false"
                    });
                });
            });
    }

    private static DefaultHttpContext CreateHttpContext(IServiceProvider requestServices) =>
        new()
        {
            RequestServices = requestServices,
            Request =
            {
                Scheme = "https",
                Host = new Microsoft.AspNetCore.Http.HostString("localhost")
            }
        };

    private static AuthenticationTicket CreateTicket(ClaimsPrincipal principal) =>
        new(principal, new AuthenticationProperties(), CookieAuthenticationDefaults.AuthenticationScheme);

    private async Task<Guid> CreateStoreAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        await using var scope = _fixture.CreateAsyncScope();
        var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(scope.ServiceProvider);
        var store = await platform.CreateStoreAsync(
            new CreateStoreCommand($"WP02 Store {suffix}", $"wp02-{suffix}", StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
            CancellationToken.None);
        Assert.True(await platform.ApproveStoreAsync(store.Id, CancellationToken.None));
        return store.Id;
    }

    private async Task<Guid> CreateUserAsync(Guid? storeId, string email, IReadOnlyList<string> roles)
    {
        await using var scope = _fixture.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
            .SetCurrent(storeId.HasValue ? IdentityLookupScope.ForStore(storeId.Value) : IdentityLookupScope.ForPlatform());

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var rRes = await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = Guid.NewGuid(),
                    Name = role,
                    NormalizedName = role.ToUpperInvariant()
                });
                Assert.True(rRes.Succeeded, string.Join("; ", rRes.Errors.Select(e => e.Description)));
            }
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = "WP02 Test User",
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var createResult = await userManager.CreateAsync(user, "Wp02!StrongPass#2026");
        Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(e => e.Description)));

        if (roles.Count > 0)
        {
            var addRoleResult = await userManager.AddToRolesAsync(user, roles);
            Assert.True(addRoleResult.Succeeded, string.Join("; ", addRoleResult.Errors.Select(e => e.Description)));
        }

        return user.Id;
    }

    private async Task CleanupAsync(
        IEnumerable<Guid> userIds,
        IEnumerable<Guid> storeIds,
        params string?[] ticketKeys)
    {
        var validKeys = ticketKeys.Where(k => !string.IsNullOrWhiteSpace(k)).Cast<string>().Distinct().ToArray();
        var validUserIds = userIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        var validStoreIds = storeIds.Where(id => id != Guid.Empty).Distinct().ToArray();

        await using var db = _fixture.CreateDbContext();
        if (validKeys.Length > 0)
        {
            await db.SessionTickets.Where(t => validKeys.Contains(t.Key)).ExecuteDeleteAsync();
        }

        if (validUserIds.Length > 0)
        {
            await db.SessionTickets.Where(t => validUserIds.Contains(t.UserId)).ExecuteDeleteAsync();
            await db.UserClaims.Where(uc => validUserIds.Contains(uc.UserId)).ExecuteDeleteAsync();
        }

        if (validStoreIds.Length > 0)
        {
            await _fixture.DeleteStoresAsync(validStoreIds);
        }

        if (validUserIds.Length > 0)
        {
            await db.Users.Where(u => validUserIds.Contains(u.Id)).ExecuteDeleteAsync();
        }
    }
}
