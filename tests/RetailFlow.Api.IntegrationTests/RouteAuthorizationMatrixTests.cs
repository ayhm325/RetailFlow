using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.Orders;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Systematic BOLA / BFLA / BOPLA route and nested-resource isolation verification (R-15).
/// </summary>
public sealed class RouteAuthorizationMatrixTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    private readonly CatalogSqlTestFixture _fixture;

    public RouteAuthorizationMatrixTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task NestedResourceAndCrossActorMatrix_EnforcesTenantAndOwnershipBoundaries()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeA = Store.Create(Guid.NewGuid(), $"Matrix Store A {suffix}", $"matrix-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var storeB = Store.Create(Guid.NewGuid(), $"Matrix Store B {suffix}", $"matrix-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
        var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);

        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Cat A", $"cat-a-{suffix}", true, 1);
        var prodA = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Prod A", 10m, settingsA, Jod, ProductStatus.Published, DateTimeOffset.UtcNow, "Desc", $"SKU-{suffix}");
        var invA = InventoryItem.Create(Guid.NewGuid(), storeA.Id, prodA.Id, 10, 0);

        var zoneA = DeliveryZone.Create(Guid.NewGuid(), storeA.Id, "Amman", 2.000m, settingsA, Jod, DateTimeOffset.UtcNow);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.Add(catA);
            db.Products.Add(prodA);
            db.InventoryItems.Add(invA);
            db.DeliveryZones.Add(zoneA);
            await db.SaveChangesAsync();
        }

        var password = "MatrixUserPass!2026";
        var custAEmail = $"cust-a-{suffix}@example.com";
        var custBEmail = $"cust-b-{suffix}@example.com";
        var merchAEmail = $"merch-a-{suffix}@example.com";
        Guid custAId = Guid.Empty, custBId = Guid.Empty, merchAId = Guid.Empty, adminId = Guid.Empty;

        try
        {
            using var custAClient = _fixture.CreateHttpsClient();
            custAClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                _fixture, custAClient, storeA.Slug, storeA.Id, custAEmail, "Customer A", password);

            using var custBClient = _fixture.CreateHttpsClient();
            custBClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                _fixture, custBClient, storeB.Slug, storeB.Id, custBEmail, "Customer B", password);

            await using (var scope = _fixture.CreateAsyncScope())
            {
                var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

                if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
                {
                    await roleManager.CreateAsync(new RetailFlowIdentityRole
                    {
                        Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                        Name = IdentityRoleNames.MerchantOwner,
                        NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                    });
                }

                if (!await roleManager.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
                {
                    await roleManager.CreateAsync(new RetailFlowIdentityRole
                    {
                        Id = RetailFlowIdentityRole.PlatformAdminRoleId,
                        Name = IdentityRoleNames.PlatformAdmin,
                        NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                    });
                }

                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA.Id));
                custAId = (await userManager.FindByEmailAsync(custAEmail))!.Id;

                var merchUserId = Guid.NewGuid();
                var merchUser = new RetailFlowIdentityUser
                {
                    Id = merchUserId,
                    StoreId = storeA.Id,
                    IdentityCategory = IdentityCategory.StoreManager,
                    UserName = merchUserId.ToString("N"),
                    Email = merchAEmail,
                    DisplayName = "Merchant A",
                    EmailConfirmed = true,
                    IsActive = true,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };
                Assert.True((await userManager.CreateAsync(merchUser, password)).Succeeded);
                Assert.True((await userManager.AddToRoleAsync(merchUser, IdentityRoleNames.MerchantOwner)).Succeeded);
                merchAId = merchUser.Id;

                var matrixDb = scope.ServiceProvider.GetRequiredService<RetailFlow.Infrastructure.Persistence.RetailFlowDbContext>();
                var matrixStoreA = await matrixDb.Stores.AsNoTracking().SingleAsync(s => s.Id == storeA.Id);
                var merchAccountMem = MerchantAccountMembership.Create(
                    Guid.NewGuid(),
                    matrixStoreA.MerchantAccountId,
                    merchUser.Id,
                    MerchantAccountMembershipRole.Owner,
                    DateTimeOffset.UtcNow);
                var merchStoreMem = StoreMembership.Create(
                    Guid.NewGuid(),
                    matrixStoreA.MerchantAccountId,
                    storeA.Id,
                    merchAccountMem.Id,
                    StoreMembershipRole.StoreManager,
                    DateTimeOffset.UtcNow);
                matrixDb.MerchantAccountMemberships.Add(merchAccountMem);
                matrixDb.StoreMemberships.Add(merchStoreMem);
                await matrixDb.SaveChangesAsync();

                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeB.Id));
                custBId = (await userManager.FindByEmailAsync(custBEmail))!.Id;

                scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
                var adminEmail = $"admin-{suffix}@example.com";
                var adminUserId = Guid.NewGuid();
                var adminUser = new RetailFlowIdentityUser
                {
                    Id = adminUserId,
                    StoreId = null,
                    IdentityCategory = IdentityCategory.PlatformAdmin,
                    UserName = adminUserId.ToString("N"),
                    Email = adminEmail,
                    DisplayName = "Platform Admin",
                    EmailConfirmed = true,
                    IsActive = true,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };
                Assert.True((await userManager.CreateAsync(adminUser, password)).Succeeded);
                Assert.True((await userManager.AddToRoleAsync(adminUser, IdentityRoleNames.PlatformAdmin)).Succeeded);
                adminId = adminUser.Id;
            }

            // Customer A places an order in Store A
            using var putCart = await custAClient.PutAsJsonAsync(
                $"/api/stores/{storeA.Slug}/cart/items",
                new UpsertCartItemCommand(prodA.Id, 1));
            Assert.Equal(HttpStatusCode.OK, putCart.StatusCode);

            var checkoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/checkout");
            checkoutReq.Headers.Add("Idempotency-Key", $"matrix-co-{suffix}");
            checkoutReq.Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Delivery, zoneA.Id, "Amman St 1", "+962790000001"));
            using var checkoutResp = await custAClient.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
            var orderA = await checkoutResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.NotNull(orderA);

            // 1. Public Order Tracking: Store A order number + phone MUST NOT resolve on Store B
            using var anonClient = _fixture.CreateHttpsClient();
            anonClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var crossStoreTrack = await anonClient.PostAsJsonAsync(
                $"/api/stores/{storeB.Slug}/orders/track",
                new CustomerOrderEndpoints.TrackPublicOrderRequest(orderA!.OrderNumber, "+962790000001"));
            Assert.Equal(HttpStatusCode.NotFound, crossStoreTrack.StatusCode);

            // Wrong phone on Store A -> 404
            using var wrongPhoneTrack = await anonClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/orders/track",
                new CustomerOrderEndpoints.TrackPublicOrderRequest(orderA.OrderNumber, "+962799999999"));
            Assert.Equal(HttpStatusCode.NotFound, wrongPhoneTrack.StatusCode);

            // 2. Merchant Customer Detail: Store A merchant cannot fetch Store B's customerId OR its own MerchantOwner userId
            using var merchAClient = _fixture.CreateHttpsClient();
            merchAClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var merchLogin = await merchAClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/auth/login",
                new LoginCommand(merchAEmail, password));
            Assert.Equal(HttpStatusCode.OK, merchLogin.StatusCode);

            using var crossStoreCustomer = await merchAClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/customers/{custBId}");
            Assert.Equal(HttpStatusCode.NotFound, crossStoreCustomer.StatusCode);

            using var merchantAsCustomer = await merchAClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/customers/{merchAId}");
            Assert.Equal(HttpStatusCode.NotFound, merchantAsCustomer.StatusCode);

            // 3. PlatformAdmin scope isolation: PlatformAdmin cannot access store-scoped merchant/customer endpoints
            using var adminClient = _fixture.CreateHttpsClient();
            adminClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var adminLogin = await adminClient.PostAsJsonAsync(
                "/api/platform/auth/login",
                new LoginCommand($"admin-{suffix}@example.com", password));
            Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

            using var adminToMerchant = await adminClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/orders");
            Assert.True(adminToMerchant.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

            using var adminToCustomer = await adminClient.GetAsync($"/api/stores/{storeA.Slug}/orders");
            Assert.True(adminToCustomer.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

            // 4. F01B-09 (2026-12-30 Owner Decision): Legacy platform store-level owner invitation POST/Resend are permanently retired (410 Gone, no-store).
            using var createInv = await adminClient.PostAsJsonAsync(
                $"/api/platform/stores/{storeA.Id}/invitations",
                new CreateMerchantInvitationCommand($"invited-{suffix}@example.com"));
            Assert.Equal(HttpStatusCode.Gone, createInv.StatusCode);
            Assert.True(createInv.Headers.CacheControl?.NoStore);
            Assert.Contains("LEGACY_MERCHANT_OWNER_INVITATION_DISABLED", await createInv.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            using var crossStoreResend = await adminClient.PostAsync(
                $"/api/platform/stores/{storeB.Id}/invitations/{Guid.NewGuid()}/resend",
                null);
            Assert.Equal(HttpStatusCode.Gone, crossStoreResend.StatusCode);
            Assert.True(crossStoreResend.Headers.CacheControl?.NoStore);

            using var crossStoreRevoke = await adminClient.PostAsync(
                $"/api/platform/stores/{storeB.Id}/invitations/{Guid.NewGuid()}/revoke",
                null);
            Assert.Equal(HttpStatusCode.NotFound, crossStoreRevoke.StatusCode);
        }
        finally
        {
            await using var scope = _fixture.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlow.Infrastructure.Persistence.RetailFlowDbContext>();
            var ids = new[] { custAId, custBId, adminId }.Where(id => id != Guid.Empty).ToArray();
            if (ids.Length > 0)
            {
                await db.Users.Where(u => ids.Contains(u.Id)).ExecuteDeleteAsync();
            }

            // Stage 2 H17 forbids hard-deleting MerchantAccountMemberships / StoreMemberships;
            // disposable test databases isolate store/merchant rows across runs.
            if (merchAId == Guid.Empty)
            {
                await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
            }
        }
    }
}
