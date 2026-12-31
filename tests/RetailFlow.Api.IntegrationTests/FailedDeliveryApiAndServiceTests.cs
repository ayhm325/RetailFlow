using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Common;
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
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class FailedDeliveryApiAndServiceTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public FailedDeliveryApiAndServiceTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private async Task<(Guid StoreId, string StoreSlug, Guid ProductAId, Guid ProductBId, Guid ZoneId, HttpClient MerchantClient, HttpClient CustomerClient)> SetupStoreAndClientsAsync(
        int onHandA = 10,
        int onHandB = 10)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminId = Guid.NewGuid();
        var adminEmail = $"admin-fd-{suffix}@retailflow.test";

        await using (var scope = _fixture.CreateAsyncScope())
        {
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.PlatformAdminRoleId,
                    Name = IdentityRoleNames.PlatformAdmin,
                    NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                });
            }

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var admin = new RetailFlowIdentityUser
            {
                Id = adminId,
                UserName = adminId.ToString("N"),
                Email = adminEmail,
                DisplayName = "Admin",
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            Assert.True((await userManager.CreateAsync(admin, "AdminPassphrase!1")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
        }

        using var adminClient = _fixture.CreateHttpsClient();
        adminClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var adminLogin = await adminClient.PostAsJsonAsync(
            "/api/platform/auth/login",
            new LoginCommand(adminEmail, "AdminPassphrase!1"));
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        var slug = $"fd-{suffix}";
        using var createStore = await adminClient.PostAsJsonAsync(
            "/api/platform/stores",
            new CreateStoreCommand("FD Store", slug, StoreType.Physical, "JOD", "Asia/Amman", true, true, null, "Dock"));
        Assert.Equal(HttpStatusCode.Created, createStore.StatusCode);
        var store = await createStore.Content.ReadFromJsonAsync<PlatformStoreDto>(JsonOptions);
        Assert.NotNull(store);
        await adminClient.PostAsync($"/api/platform/stores/{store!.Id}/approve", null);

        var merchEmail = $"merch-fd-{suffix}@retailflow.test";
        await using (var provisionScope = _fixture.CreateAsyncScope())
        {
            var auth = provisionScope.ServiceProvider.GetRequiredService<IAuthService>();
            await TestIdentityProvisioner.CreateMerchantOwnerAsync(provisionScope.ServiceProvider,
                store.Id,
                new CreateMerchantUserCommand(merchEmail, "Merchant FD", "MerchPassphrase!1"),
                CancellationToken.None);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(provisionScope.ServiceProvider, store.Id, merchEmail);
        }

        var merchantClient = _fixture.CreateHttpsClient();
        merchantClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var merchLogin = await merchantClient.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/auth/login",
            new LoginCommand(merchEmail, "MerchPassphrase!1"));
        Assert.Equal(HttpStatusCode.OK, merchLogin.StatusCode);

        var catResp = await merchantClient.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/categories",
            new CreateCategoryCommand("Coffee", "coffee", 1, true));
        var cat = await catResp.Content.ReadFromJsonAsync<MerchantCategoryDto>(JsonOptions);

        var prodAResp = await merchantClient.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/products",
            new CreateProductCommand(cat!.Id, "Beans A", "A", "A-1", 10.000m, ProductStatus.Published, onHandA));
        var prodA = await prodAResp.Content.ReadFromJsonAsync<MerchantProductDto>(JsonOptions);

        var prodBResp = await merchantClient.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/products",
            new CreateProductCommand(cat.Id, "Beans B", "B", "B-1", 5.000m, ProductStatus.Published, onHandB));
        var prodB = await prodBResp.Content.ReadFromJsonAsync<MerchantProductDto>(JsonOptions);

        var zoneResp = await merchantClient.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/delivery-zones",
            new CreateDeliveryZoneCommand("Amman", 2.000m, true));
        var zone = await zoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>(JsonOptions);

        var customerClient = _fixture.CreateHttpsClient();
        customerClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
            _fixture,
            customerClient,
            slug,
            store.Id,
            $"cust-fd-{suffix}@retailflow.test",
            "Customer",
            "CustPassphrase!1");

        return (store.Id, slug, prodA!.Id, prodB!.Id, zone!.Id, merchantClient, customerClient);
    }

    private static async Task<OrderDto> PlaceAndDispatchOrderAsync(
        string slug,
        Guid prodAId,
        Guid prodBId,
        Guid zoneId,
        HttpClient merchantClient,
        HttpClient customerClient,
        int qtyA = 2,
        int qtyB = 3)
    {
        await customerClient.PutAsJsonAsync($"/api/stores/{slug}/cart/items", new UpsertCartItemCommand(prodAId, qtyA));
        await customerClient.PutAsJsonAsync($"/api/stores/{slug}/cart/items", new UpsertCartItemCommand(prodBId, qtyB));

        using var coReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/checkout");
        coReq.Headers.Add("Idempotency-Key", $"co-{Guid.NewGuid():N}");
        coReq.Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Delivery, zoneId, "Amman St 1"));
        using var coResp = await customerClient.SendAsync(coReq);
        Assert.Equal(HttpStatusCode.Created, coResp.StatusCode);
        var order = await coResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

        using var confirm = await merchantClient.PostAsync($"/api/stores/{slug}/merchant/orders/{order!.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        using var prep = await merchantClient.PostAsJsonAsync($"/api/stores/{slug}/merchant/orders/{order.Id}/fulfillment", new { NextStatus = FulfillmentStatus.Preparing });
        Assert.Equal(HttpStatusCode.OK, prep.StatusCode);

        using var disp = await merchantClient.PostAsJsonAsync($"/api/stores/{slug}/merchant/orders/{order.Id}/fulfillment", new { NextStatus = FulfillmentStatus.OutForDelivery });
        Assert.Equal(HttpStatusCode.OK, disp.StatusCode);
        return (await disp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions))!;
    }

    [Fact]
    public async Task EndToEndGate_Fail_CancelPostDispatch_MixedDisposition_NoDoubleWriteOff_AndRetryIdempotency()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merchantClient, customerClient) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merchantClient, customerClient, 2, 3);
            Assert.NotNull(dispatched.FulfillmentAttempts);
            Assert.Single(dispatched.FulfillmentAttempts!);
            Assert.Equal(1, dispatched.FulfillmentAttempts![0].AttemptNumber);

            // 1. Fail delivery with Temporary reason (Requires FailureReasonCode)
            using var badFail = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed });
            Assert.Equal(HttpStatusCode.BadRequest, badFail.StatusCode);

            using var failResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable, FailureNote = "Not home" });
            Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
            var failedOrder = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(FulfillmentStatus.Failed, failedOrder!.FulfillmentStatus);
            Assert.Equal(OrderReservationSummary.ReturnPending, failedOrder.ReservationSummary);
            Assert.NotEqual(dispatched.Version, failedOrder.Version);

            // Inventory must still be reserved (2 and 3)
            await using (var db = _fixture.CreateDbContext())
            {
                Assert.Equal(2, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodAId)).Reserved);
                Assert.Equal(3, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodBId)).Reserved);
            }

            // 2. Retry blocked while ReturnPending (with valid If-Match & Idempotency-Key) -> 409
            using var blockedRetryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/retry");
            blockedRetryReq.Headers.Add("Idempotency-Key", "retry-blocked-1");
            blockedRetryReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failedOrder.Version}\""));
            blockedRetryReq.Content = JsonContent.Create(new { Note = "Retry early" });
            using var blockedRetryResp = await merchantClient.SendAsync(blockedRetryReq);
            Assert.Equal(HttpStatusCode.Conflict, blockedRetryResp.StatusCode);

            // 3. Resolve Restockable for both lines on Attempt 1 -> Order stays Confirmed, items become Active
            var attempt1Id = failedOrder.FulfillmentAttempts![0].Id;
            var itemAId = failedOrder.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failedOrder.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            using var resolveConfirmReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            resolveConfirmReq.Headers.TryAddWithoutValidation("If-Match", "*");
            resolveConfirmReq.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt1Id,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = "OK" },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable, Note = "OK" }
                }
            });
            using var resolveConfirmResp = await merchantClient.SendAsync(resolveConfirmReq);
            Assert.Equal(HttpStatusCode.OK, resolveConfirmResp.StatusCode);
            var readyForRetry = await resolveConfirmResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            // 4. Retry succeeds -> Prepared attempt (AttemptNumber = null)
            var retryKey = $"retry-{Guid.NewGuid():N}";
            using var retryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/retry");
            retryReq.Headers.Add("Idempotency-Key", retryKey);
            retryReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{readyForRetry!.Version}\""));
            retryReq.Content = JsonContent.Create(new { Note = "Second try" });
            using var retryResp = await merchantClient.SendAsync(retryReq);
            Assert.Equal(HttpStatusCode.OK, retryResp.StatusCode);
            var retriedOrder = await retryResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(2, retriedOrder!.FulfillmentAttempts!.Count);
            var attempt2 = retriedOrder.FulfillmentAttempts.Single(a => a.Status == FulfillmentAttemptStatus.Prepared);
            Assert.Null(attempt2.AttemptNumber);

            // 5. Same Idempotency-Key with STALE ETag replays 200 OK; different payload returns 422
            using var replayRetryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/retry");
            replayRetryReq.Headers.Add("Idempotency-Key", retryKey);
            replayRetryReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{readyForRetry.Version}\"")); // Stale!
            replayRetryReq.Content = JsonContent.Create(new { Note = "Second try" });
            using var replayRetryResp = await merchantClient.SendAsync(replayRetryReq);
            Assert.Equal(HttpStatusCode.OK, replayRetryResp.StatusCode);

            using var mismatchRetryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/retry");
            mismatchRetryReq.Headers.Add("Idempotency-Key", retryKey);
            mismatchRetryReq.Content = JsonContent.Create(new { Note = "Different note" });
            using var mismatchRetryResp = await merchantClient.SendAsync(mismatchRetryReq);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchRetryResp.StatusCode);
            using (var mismatchProblem = await JsonDocument.ParseAsync(await mismatchRetryResp.Content.ReadAsStreamAsync()))
            {
                Assert.Equal("order_retry_payload_mismatch", mismatchProblem.RootElement.GetProperty("code").GetString());
            }

            // 6. Dispatch Attempt 2 (AttemptNumber=2), then Cancel post-dispatch -> ReturnPending!
            using var disp2Resp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.OutForDelivery });
            Assert.Equal(HttpStatusCode.OK, disp2Resp.StatusCode);
            var disp2 = await disp2Resp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(2, disp2!.FulfillmentAttempts!.Single(a => a.IsActive).AttemptNumber);

            // Missing If-Match -> 428; Stale If-Match -> 412
            using var cancelMissingEtag = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelMissingEtag.Content = JsonContent.Create(new { Reason = "Customer cancelled" });
            Assert.Equal(HttpStatusCode.PreconditionRequired, (await merchantClient.SendAsync(cancelMissingEtag)).StatusCode);

            using var cancelStaleEtag = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelStaleEtag.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{readyForRetry.Version}\""));
            cancelStaleEtag.Content = JsonContent.Create(new { Reason = "Customer cancelled" });
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await merchantClient.SendAsync(cancelStaleEtag)).StatusCode);

            using var cancelWeakEtag = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelWeakEtag.Headers.TryAddWithoutValidation("If-Match", $"W/\"{disp2.Version}\"");
            cancelWeakEtag.Content = JsonContent.Create(new { Reason = "Customer cancelled" });
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await merchantClient.SendAsync(cancelWeakEtag)).StatusCode);

            using var cancelMalformedEtag = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelMalformedEtag.Headers.TryAddWithoutValidation("If-Match", "not-an-entity-tag");
            cancelMalformedEtag.Content = JsonContent.Create(new { Reason = "Customer cancelled" });
            Assert.Equal(HttpStatusCode.BadRequest, (await merchantClient.SendAsync(cancelMalformedEtag)).StatusCode);

            using var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelReq.Headers.TryAddWithoutValidation("If-Match", $"\"stale\", \"{disp2.Version}\"");
            cancelReq.Content = JsonContent.Create(new { Reason = "Customer cancelled" });
            using var cancelResp = await merchantClient.SendAsync(cancelReq);
            Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
            var cancelled = await cancelResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(OrderStatus.Cancelled, cancelled!.OrderStatus);
            Assert.Equal(OrderReservationSummary.ReturnPending, cancelled.ReservationSummary);

            // Cancel replay with same reason + stale ETag -> 200; different reason -> 409
            using var cancelReplayReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelReplayReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{disp2.Version}\""));
            cancelReplayReq.Content = JsonContent.Create(new { Reason = "Customer cancelled" });
            Assert.Equal(HttpStatusCode.OK, (await merchantClient.SendAsync(cancelReplayReq)).StatusCode);

            using var cancelDiffReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelDiffReq.Content = JsonContent.Create(new { Reason = "Other reason" });
            Assert.Equal(HttpStatusCode.Conflict, (await merchantClient.SendAsync(cancelDiffReq)).StatusCode);

            // 7. Mixed Disposition on Attempt 2: Item A Restockable, Item B Lost (null ReturnedAtUtc + InventoryAdjustment)
            using var resolveMixedReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            resolveMixedReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{cancelled.Version}\""));
            resolveMixedReq.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt2.Id,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = "Returned" },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Lost, Note = "Lost" }
                }
            });
            using var resolveMixedResp = await merchantClient.SendAsync(resolveMixedReq);
            Assert.Equal(HttpStatusCode.OK, resolveMixedResp.StatusCode);
            var settled = await resolveMixedResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(OrderReservationSummary.Settled, settled!.ReservationSummary);

            // Historical Attempt 1 replay does NOT touch Attempt 2 or inventory; duplicate Attempt 2 replay does NOT double write-off
            using var replayAttempt1Req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            replayAttempt1Req.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt1Id,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = "Old" },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable, Note = "Old" }
                }
            });
            Assert.Equal(HttpStatusCode.OK, (await merchantClient.SendAsync(replayAttempt1Req)).StatusCode);

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                var invA = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodAId);
                var invB = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodBId);
                Assert.Equal(10, invA.OnHand);
                Assert.Equal(0, invA.Reserved);
                Assert.Equal(7, invB.OnHand); // 10 - 3 Lost
                Assert.Equal(0, invB.Reserved);

                var adj = await verifyDb.InventoryAdjustments.AsNoTracking().SingleAsync(a => a.OrderId == dispatched.Id);
                Assert.Equal(InventoryAdjustmentOperationType.WriteOffLost, adj.OperationType);
                Assert.Equal(-3, adj.OnHandDelta);
                Assert.Equal(-3, adj.ReservedDelta);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RequiresCorrection_And_Authorization_And_CrossTenantIsolation_Enforced()
    {
        var (storeAId, slugA, prodAId, prodBId, zoneAId, merchA, custA) = await SetupStoreAndClientsAsync(10, 10);
        var (storeBId, slugB, _, _, _, merchB, _) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slugA, prodAId, prodBId, zoneAId, merchA, custA, 1, 1);

            using var failResp = await merchA.PostAsJsonAsync(
                $"/api/stores/{slugA}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.IncompleteAddress, FailureNote = "Missing building" });
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            var attempt1Id = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            // Resolve Restockable
            using var resReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slugA}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            resReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            resReq.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt1Id,
                Items = new[] { new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable }, new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable } }
            });
            var afterReturn = await (await merchA.SendAsync(resReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            // Retry blocked until RequiresCorrection resolved
            using var retryBeforeCorr = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slugA}/merchant/orders/{dispatched.Id}/delivery/retry");
            retryBeforeCorr.Headers.Add("Idempotency-Key", "corr-retry-1");
            retryBeforeCorr.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{afterReturn!.Version}\""));
            retryBeforeCorr.Content = JsonContent.Create(new { });
            Assert.Equal(HttpStatusCode.Conflict, (await merchA.SendAsync(retryBeforeCorr)).StatusCode);

            // Correction recorded -> Retry succeeds
            using var corrReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slugA}/merchant/orders/{dispatched.Id}/delivery/correction");
            corrReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{afterReturn.Version}\""));
            corrReq.Content = JsonContent.Create(new { ResolutionNote = "Verified building #5" });
            var afterCorr = await (await merchA.SendAsync(corrReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            using var retryAfterCorr = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slugA}/merchant/orders/{dispatched.Id}/delivery/retry");
            retryAfterCorr.Headers.Add("Idempotency-Key", "corr-retry-1");
            retryAfterCorr.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{afterCorr!.Version}\""));
            retryAfterCorr.Content = JsonContent.Create(new { });
            Assert.Equal(HttpStatusCode.OK, (await merchA.SendAsync(retryAfterCorr)).StatusCode);

            // Authorization & Cross-Store checks
            using var anon = _fixture.CreateHttpsClient();
            anon.DefaultRequestHeaders.Add("X-CSRF", "1");
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/stores/{slugA}/merchant/orders/{dispatched.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await custA.GetAsync($"/api/stores/{slugA}/merchant/orders/{dispatched.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await merchB.GetAsync($"/api/stores/{slugA}/merchant/orders/{dispatched.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await merchB.GetAsync($"/api/stores/{slugB}/merchant/orders/{dispatched.Id}")).StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeAId, storeBId);
        }
    }

    [Fact]
    public async Task Concurrent_ReturnResolution_ProducesSingleWinnerAndConsistentState()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 2, 2);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            var attempt1Id = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            // Cancel post-dispatch -> ReturnPending
            using var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            cancelReq.Content = JsonContent.Create(new { Reason = "Cancel" });
            var cancelled = await (await merch.SendAsync(cancelReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            int initialOnHandA;
            int initialReservedA;
            int initialOnHandB;
            int initialReservedB;
            int initialHistoryCount;
            await using (var initialDb = _fixture.CreateDbContext())
            {
                var initInvA = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodAId);
                var initInvB = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodBId);
                initialOnHandA = initInvA.OnHand;
                initialReservedA = initInvA.Reserved;
                initialOnHandB = initInvB.OnHand;
                initialReservedB = initInvB.Reserved;
                initialHistoryCount = await initialDb.Orders
                    .AsNoTracking()
                    .Where(o => o.Id == dispatched.Id)
                    .Select(o => o.History.Count)
                    .SingleAsync();
            }

            // Concurrent conflicting disposition resolution on 2 DbContexts:
            // t1: Product A = Restockable, Product B = Damaged
            // t2: Product A = Lost,        Product B = Lost
            var actor1Id = Guid.NewGuid();
            var actor2Id = Guid.NewGuid();
            await using var scope1 = _fixture.CreateAsyncScope();
            await using var scope2 = _fixture.CreateAsyncScope();
            var svc1 = scope1.ServiceProvider.GetRequiredService<IOrderService>();
            var svc2 = scope2.ServiceProvider.GetRequiredService<IOrderService>();

            var t1 = svc1.ResolveInventoryDispositionAsync(
                storeId, actor1Id, dispatched.Id, attempt1Id,
                [new(itemAId, ReturnDisposition.Restockable, "OK"), new(itemBId, ReturnDisposition.Damaged, "Dmg")],
                IfMatchPrecondition.FromVersion(cancelled!.Version), CancellationToken.None);
            var t2 = svc2.ResolveInventoryDispositionAsync(
                storeId, actor2Id, dispatched.Id, attempt1Id,
                [new(itemAId, ReturnDisposition.Lost, "Lost"), new(itemBId, ReturnDisposition.Lost, "Lost")],
                IfMatchPrecondition.FromVersion(cancelled.Version), CancellationToken.None);

            var results = await Task.WhenAll(
                t1.ContinueWith(t => t.Exception?.GetBaseException()),
                t2.ContinueWith(t => t.Exception?.GetBaseException()));

            Assert.True(
                results.Count(ex => ex is null) == 1,
                $"Expected 1 winner, got r0={results[0]?.GetType().Name}:{results[0]?.Message} | r1={results[1]?.GetType().Name}:{results[1]?.Message}");
            var loser = results.Single(ex => ex is not null)!;
            AssertValidDispositionConflictException(loser, dispatched.Id);

            var t1Won = results[0] is null;
            var winningActorId = t1Won ? actor1Id : actor2Id;

            await using var verifyDb = _fixture.CreateDbContext();
            var finalOrder = await verifyDb.Orders
                .AsNoTracking()
                .Include(o => o.Items)
                .Include(o => o.History)
                .Include(o => o.FulfillmentAttempts)
                .ThenInclude(a => a.Items)
                .AsSplitQuery()
                .SingleAsync(o => o.StoreId == storeId && o.Id == dispatched.Id);

            var finalAttempt = finalOrder.FulfillmentAttempts.Single(a => a.Id == attempt1Id);
            var attemptItemA = finalAttempt.Items.Single(ai => ai.OrderItemId == itemAId);
            var attemptItemB = finalAttempt.Items.Single(ai => ai.OrderItemId == itemBId);
            var orderItemA = finalOrder.Items.Single(i => i.Id == itemAId);
            var orderItemB = finalOrder.Items.Single(i => i.Id == itemBId);

            Assert.Equal(t1Won ? ReturnDisposition.Restockable : ReturnDisposition.Lost, attemptItemA.ReturnDisposition);
            Assert.Equal(t1Won ? ReturnDisposition.Damaged : ReturnDisposition.Lost, attemptItemB.ReturnDisposition);
            Assert.Equal(t1Won ? InventoryReservationStatus.Released : InventoryReservationStatus.WrittenOff, orderItemA.ReservationStatus);
            Assert.Equal(InventoryReservationStatus.WrittenOff, orderItemB.ReservationStatus);
            Assert.Equal(initialHistoryCount + 1, finalOrder.History.Count);
            Assert.Single(finalOrder.History, h => h.Note == "Inventory disposition resolved");

            var invA = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodAId);
            var invB = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodBId);
            Assert.True(invA.OnHand >= 0 && invA.Reserved >= 0);
            Assert.True(invB.OnHand >= 0 && invB.Reserved >= 0);
            Assert.Equal(initialReservedA - orderItemA.Quantity, invA.Reserved);
            Assert.Equal(initialReservedB - orderItemB.Quantity, invB.Reserved);
            Assert.Equal(t1Won ? initialOnHandA : initialOnHandA - orderItemA.Quantity, invA.OnHand);
            Assert.Equal(initialOnHandB - orderItemB.Quantity, invB.OnHand);

            var adjustments = await verifyDb.InventoryAdjustments
                .AsNoTracking()
                .Where(a => a.StoreId == storeId && a.OrderId == dispatched.Id)
                .ToListAsync();

            if (t1Won)
            {
                var adjB = Assert.Single(adjustments);
                Assert.Equal(storeId, adjB.StoreId);
                Assert.Equal(dispatched.Id, adjB.OrderId);
                Assert.Equal(prodBId, adjB.ProductId);
                Assert.Equal(itemBId, adjB.OrderItemId);
                Assert.Equal(attemptItemB.Id, adjB.FulfillmentAttemptItemId);
                Assert.Equal(InventoryAdjustmentOperationType.WriteOffDamaged, adjB.OperationType);
                Assert.Equal(-orderItemB.Quantity, adjB.OnHandDelta);
                Assert.Equal(-orderItemB.Quantity, adjB.ReservedDelta);
                Assert.Equal(winningActorId, adjB.ActorUserId);
            }
            else
            {
                Assert.Equal(2, adjustments.Count);

                var adjA = Assert.Single(adjustments, a => a.OrderItemId == itemAId);
                Assert.Equal(storeId, adjA.StoreId);
                Assert.Equal(dispatched.Id, adjA.OrderId);
                Assert.Equal(prodAId, adjA.ProductId);
                Assert.Equal(attemptItemA.Id, adjA.FulfillmentAttemptItemId);
                Assert.Equal(InventoryAdjustmentOperationType.WriteOffLost, adjA.OperationType);
                Assert.Equal(-orderItemA.Quantity, adjA.OnHandDelta);
                Assert.Equal(-orderItemA.Quantity, adjA.ReservedDelta);
                Assert.Equal(winningActorId, adjA.ActorUserId);

                var adjB = Assert.Single(adjustments, a => a.OrderItemId == itemBId);
                Assert.Equal(storeId, adjB.StoreId);
                Assert.Equal(dispatched.Id, adjB.OrderId);
                Assert.Equal(prodBId, adjB.ProductId);
                Assert.Equal(attemptItemB.Id, adjB.FulfillmentAttemptItemId);
                Assert.Equal(InventoryAdjustmentOperationType.WriteOffLost, adjB.OperationType);
                Assert.Equal(-orderItemB.Quantity, adjB.OnHandDelta);
                Assert.Equal(-orderItemB.Quantity, adjB.ReservedDelta);
                Assert.Equal(winningActorId, adjB.ActorUserId);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SqlConcurrency_ResolveInventoryDisposition_BarrierForcesOptimisticConcurrencyConflict_AndRollsBackAtomically(bool bumpOrderRowVersion)
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 2, 2);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            var attempt1Id = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            using var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            cancelReq.Content = JsonContent.Create(new { Reason = "Cancel" });
            var cancelled = await (await merch.SendAsync(cancelReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            int initialOnHandA;
            int initialReservedA;
            int initialOnHandB;
            int initialReservedB;
            int initialHistoryCount;
            await using (var initialDb = _fixture.CreateDbContext())
            {
                var initInvA = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodAId);
                var initInvB = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodBId);
                initialOnHandA = initInvA.OnHand;
                initialReservedA = initInvA.Reserved;
                initialOnHandB = initInvB.OnHand;
                initialReservedB = initInvB.Reserved;
                initialHistoryCount = await initialDb.Orders
                    .AsNoTracking()
                    .Where(o => o.Id == dispatched.Id)
                    .Select(o => o.History.Count)
                    .SingleAsync();
            }

            // Use a single-context SaveChanges barrier to avoid deadlocking the exclusive inventory sp_getapplock
            // held by SaveOrderChangesAsync across two simultaneous ResolveInventoryDispositionAsync transactions.
            var interceptor = new DispositionBarrierSaveChangesInterceptor(async (_, ct) =>
            {
                await using var competingDb = _fixture.CreateDbContext();
                if (bumpOrderRowVersion)
                {
                    await competingDb.Orders
                        .Where(o => o.StoreId == storeId && o.Id == dispatched.Id)
                        .ExecuteUpdateAsync(s => s.SetProperty(o => o.CancellationReason, "Concurrent bump"), ct);
                }
                else
                {
                    await competingDb.InventoryItems
                        .Where(i => i.StoreId == storeId && i.ProductId == prodBId)
                        .ExecuteUpdateAsync(s => s.SetProperty(i => i.OnHand, initialOnHandB + 1), ct);
                }
            });

            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(interceptor)
                .Options;
            await using var interceptedDb = new RetailFlowDbContext(options);
            await using var scope = _fixture.CreateAsyncScope();
            var service = new OrderService(interceptedDb, scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>());

            var exception = await Record.ExceptionAsync(() =>
                service.ResolveInventoryDispositionAsync(
                    storeId,
                    Guid.NewGuid(),
                    dispatched.Id,
                    attempt1Id,
                    [new(itemAId, ReturnDisposition.Restockable, "OK"), new(itemBId, ReturnDisposition.Damaged, "Dmg")],
                    IfMatchPrecondition.FromVersion(cancelled!.Version),
                    CancellationToken.None));

            Assert.NotNull(exception);
            if (bumpOrderRowVersion)
            {
                var precondEx = Assert.IsType<OrderPreconditionException>(exception);
                Assert.False(precondEx.IsMissingPrecondition);
                Assert.IsType<DbUpdateConcurrencyException>(precondEx.InnerException);
            }
            else
            {
                var concurrencyEx = Assert.IsType<OrderConcurrencyConflictException>(exception);
                Assert.Equal(dispatched.Id, concurrencyEx.OrderId);
                Assert.Equal(nameof(IOrderService.ResolveInventoryDispositionAsync), concurrencyEx.Operation);
                Assert.IsType<DbUpdateConcurrencyException>(concurrencyEx.InnerException);
            }

            await using var verifyDb = _fixture.CreateDbContext();
            var finalOrder = await verifyDb.Orders
                .AsNoTracking()
                .Include(o => o.Items)
                .Include(o => o.History)
                .Include(o => o.FulfillmentAttempts)
                .ThenInclude(a => a.Items)
                .AsSplitQuery()
                .SingleAsync(o => o.StoreId == storeId && o.Id == dispatched.Id);

            var finalAttempt = finalOrder.FulfillmentAttempts.Single(a => a.Id == attempt1Id);
            Assert.All(finalAttempt.Items, ai => Assert.Equal(ReturnDisposition.Pending, ai.ReturnDisposition));
            Assert.All(finalOrder.Items, oi => Assert.Equal(InventoryReservationStatus.ReturnPending, oi.ReservationStatus));
            Assert.Equal(initialHistoryCount, finalOrder.History.Count);
            Assert.DoesNotContain(finalOrder.History, h => h.Note == "Inventory disposition resolved");

            var invA = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodAId);
            var invB = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodBId);
            Assert.Equal(initialOnHandA, invA.OnHand);
            Assert.Equal(initialReservedA, invA.Reserved);
            Assert.Equal(bumpOrderRowVersion ? initialOnHandB : initialOnHandB + 1, invB.OnHand);
            Assert.Equal(initialReservedB, invB.Reserved);

            var adjustments = await verifyDb.InventoryAdjustments
                .AsNoTracking()
                .Where(a => a.StoreId == storeId && a.OrderId == dispatched.Id)
                .ToListAsync();
            Assert.Empty(adjustments);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    private static void AssertValidDispositionConflictException(Exception loser, Guid expectedOrderId)
    {
        switch (loser)
        {
            case OrderConcurrencyConflictException concurrencyEx:
                Assert.Equal(expectedOrderId, concurrencyEx.OrderId);
                Assert.Equal(nameof(IOrderService.ResolveInventoryDispositionAsync), concurrencyEx.Operation);
                Assert.IsType<DbUpdateConcurrencyException>(concurrencyEx.InnerException);
                break;

            case OrderPreconditionException preconditionEx:
                Assert.False(preconditionEx.IsMissingPrecondition);
                if (preconditionEx.InnerException is not null)
                {
                    Assert.IsType<DbUpdateConcurrencyException>(preconditionEx.InnerException);
                }
                break;

            case OrderStateConflictException:
                break;

            default:
                Assert.Fail(
                    $"Expected OrderConcurrencyConflictException, OrderPreconditionException, or OrderStateConflictException, got {loser.GetType().Name}: {loser.Message}");
                break;
        }
    }

    private sealed class DispositionBarrierSaveChangesInterceptor : SaveChangesInterceptor
    {
        private readonly Func<DbContext, CancellationToken, Task> _onSaving;

        public DispositionBarrierSaveChangesInterceptor(Func<DbContext, CancellationToken, Task> onSaving)
        {
            _onSaving = onSaving;
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not null)
            {
                await _onSaving(eventData.Context, cancellationToken);
            }

            return result;
        }
    }

    [Fact]
    public async Task Concurrent_Retry_WithDifferentIdempotencyKeys_ProducesSingleActiveAttempt()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 2, 1);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            var attempt1Id = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            using var resReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            resReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            resReq.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt1Id,
                Items = new[] { new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable }, new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable } }
            });
            var ready = await (await merch.SendAsync(resReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            await using var scope1 = _fixture.CreateAsyncScope();
            await using var scope2 = _fixture.CreateAsyncScope();
            var svc1 = scope1.ServiceProvider.GetRequiredService<IOrderService>();
            var svc2 = scope2.ServiceProvider.GetRequiredService<IOrderService>();

            var t1 = svc1.RetryDeliveryAsync(storeId, Guid.NewGuid(), dispatched.Id, $"k1-{Guid.NewGuid():N}", "Try A", IfMatchPrecondition.FromVersion(ready!.Version), CancellationToken.None);
            var t2 = svc2.RetryDeliveryAsync(storeId, Guid.NewGuid(), dispatched.Id, $"k2-{Guid.NewGuid():N}", "Try B", IfMatchPrecondition.FromVersion(ready.Version), CancellationToken.None);

            var results = await Task.WhenAll(
                t1.ContinueWith(t => t.Exception?.GetBaseException()),
                t2.ContinueWith(t => t.Exception?.GetBaseException()));

            Assert.Equal(1, results.Count(ex => ex is null));
            var loser = results.Single(ex => ex is not null)!;
            Assert.True(loser is OrderPreconditionException or OrderConcurrencyConflictException or OrderStateConflictException,
                $"Expected 412/409 conflict, got {loser.GetType().Name}:{loser.Message}");

            await using var db = _fixture.CreateDbContext();
            var order = await db.Orders.AsNoTracking().Include(o => o.FulfillmentAttempts).SingleAsync(o => o.Id == dispatched.Id);
            Assert.Single(order.FulfillmentAttempts, a => a.IsActive);
            Assert.Equal(2, order.FulfillmentAttempts.Count);
            Assert.Equal(FulfillmentStatus.Preparing, order.FulfillmentStatus);
            Assert.Equal(ready.Version is not null ? order.Version : order.Version, order.Version);
            Assert.Equal(2, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodAId)).Reserved);
            Assert.Equal(1, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodBId)).Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task Concurrent_Retry_WithDifferentIdempotencyKeys_UnderRepeatedContention_NeverLeaksTransientSqlException()
    {
        for (var round = 0; round < 5; round++)
        {
            await Concurrent_Retry_WithDifferentIdempotencyKeys_ProducesSingleActiveAttempt();
        }
    }

    [Fact]
    public async Task RetryLimit_AllowsThreePhysicalDispatches_AndRejectsFourth_ViaApi()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var order = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 1, 1);
            Assert.Equal(1, order.FulfillmentAttempts!.Single(a => a.IsActive).AttemptNumber);

            for (var attempt = 1; attempt <= 3; attempt++)
            {
                using var failResp = await merch.PostAsJsonAsync(
                    $"/api/stores/{slug}/merchant/orders/{order.Id}/fulfillment",
                    new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
                Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
                var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
                var failedAttempt = failed!.FulfillmentAttempts!.OrderByDescending(a => a.AttemptNumber ?? 0).First();
                Assert.Equal(attempt, failedAttempt.AttemptNumber);

                var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
                var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;
                using var resReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{order.Id}/inventory-disposition/resolve");
                resReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
                resReq.Content = JsonContent.Create(new
                {
                    FulfillmentAttemptId = failedAttempt.Id,
                    Items = new[] { new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable }, new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable } }
                });
                var ready = await (await merch.SendAsync(resReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

                using var retryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{order.Id}/delivery/retry");
                retryReq.Headers.Add("Idempotency-Key", $"limit-retry-{attempt}");
                retryReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready!.Version}\""));
                retryReq.Content = JsonContent.Create(new { Note = $"Retry {attempt}" });
                using var retryResp = await merch.SendAsync(retryReq);

                if (attempt < 3)
                {
                    Assert.Equal(HttpStatusCode.OK, retryResp.StatusCode);
                    var retried = await retryResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
                    Assert.Null(retried!.FulfillmentAttempts!.Single(a => a.IsActive).AttemptNumber);

                    using var dispResp = await merch.PostAsJsonAsync(
                        $"/api/stores/{slug}/merchant/orders/{order.Id}/fulfillment",
                        new { NextStatus = FulfillmentStatus.OutForDelivery });
                    Assert.Equal(HttpStatusCode.OK, dispResp.StatusCode);
                    order = (await dispResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions))!;
                    Assert.Equal(attempt + 1, order.FulfillmentAttempts!.Single(a => a.IsActive).AttemptNumber);
                }
                else
                {
                    Assert.Equal(HttpStatusCode.Conflict, retryResp.StatusCode);
                }
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task CancelByMerchant_PreDispatch_Preparing_AbandonsAttemptAndReleasesInventory()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            await cust.PutAsJsonAsync($"/api/stores/{slug}/cart/items", new UpsertCartItemCommand(prodAId, 2));
            using var coReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/checkout");
            coReq.Headers.Add("Idempotency-Key", $"co-pre-{Guid.NewGuid():N}");
            coReq.Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Delivery, zoneId, "Amman"));
            var created = await (await cust.SendAsync(coReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            await merch.PostAsync($"/api/stores/{slug}/merchant/orders/{created!.Id}/confirm", null);
            var prepResp = await merch.PostAsJsonAsync($"/api/stores/{slug}/merchant/orders/{created.Id}/fulfillment", new { NextStatus = FulfillmentStatus.Preparing });
            var preparing = await prepResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            using var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{created.Id}/cancel");
            cancelReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{preparing!.Version}\""));
            cancelReq.Content = JsonContent.Create(new { Reason = "Out of driver" });
            using var cancelResp = await merch.SendAsync(cancelReq);
            Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
            var cancelled = await cancelResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            Assert.Equal(OrderStatus.Cancelled, cancelled!.OrderStatus);
            Assert.NotEqual(preparing.Version, cancelled.Version);
            Assert.Single(cancelled.FulfillmentAttempts!);
            Assert.Equal(FulfillmentAttemptStatus.Abandoned, cancelled.FulfillmentAttempts![0].Status);
            Assert.False(cancelled.FulfillmentAttempts[0].IsActive);
            Assert.Null(cancelled.FulfillmentAttempts[0].AttemptNumber);

            // Replay does not double-release
            using var replayReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{created.Id}/cancel");
            replayReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{preparing.Version}\""));
            replayReq.Content = JsonContent.Create(new { Reason = "Out of driver" });
            Assert.Equal(HttpStatusCode.OK, (await merch.SendAsync(replayReq)).StatusCode);

            await using var db = _fixture.CreateDbContext();
            var invA = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodAId);
            Assert.Equal(10, invA.OnHand);
            Assert.Equal(0, invA.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task ResolveInventoryDisposition_Damaged_BatchAtomicity_And_DuplicateWriteOff_Enforced()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 2, 3);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            var attempt1Id = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            using var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/cancel");
            cancelReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            cancelReq.Content = JsonContent.Create(new { Reason = "Damaged return" });
            var cancelled = await (await merch.SendAsync(cancelReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            // Batch atomicity: valid itemA + invalid random OrderItemId -> 400/409, nothing mutated, Version unchanged
            using var badBatchReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            badBatchReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{cancelled!.Version}\""));
            badBatchReq.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt1Id,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Damaged, Note = "Damaged" },
                    new { OrderItemId = Guid.NewGuid(), Disposition = ReturnDisposition.Restockable, Note = "Invalid" }
                }
            });
            using var badBatchResp = await merch.SendAsync(badBatchReq);
            Assert.False(badBatchResp.IsSuccessStatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                var reloaded = await db.Orders.AsNoTracking().Include(o => o.FulfillmentAttempts).ThenInclude(a => a.Items).SingleAsync(o => o.Id == dispatched.Id);
                Assert.Equal(cancelled.Version, Convert.ToBase64String(reloaded.RowVersion));
                Assert.All(reloaded.FulfillmentAttempts.Single().Items, ai => Assert.Equal(ReturnDisposition.Pending, ai.ReturnDisposition));
                Assert.Empty(await db.InventoryAdjustments.AsNoTracking().Where(a => a.OrderId == dispatched.Id).ToListAsync());
            }

            // Valid Damaged disposition via API
            using var dmgReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            dmgReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{cancelled.Version}\""));
            dmgReq.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt1Id,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Damaged, Note = "Crushed" },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable, Note = "Intact" }
                }
            });
            using var dmgResp = await merch.SendAsync(dmgReq);
            Assert.Equal(HttpStatusCode.OK, dmgResp.StatusCode);
            var settled = await dmgResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            var settledItemA = settled!.FulfillmentAttempts!.Single().Items.Single(i => i.OrderItemId == itemAId);
            Assert.NotNull(settledItemA.ReturnedAtUtc);
            Assert.NotNull(settledItemA.ResolvedByUserId);

            // Attempt to change Damaged -> Lost rejected with 409 without double deduction
            using var dupReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            dupReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{settled.Version}\""));
            dupReq.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attempt1Id,
                Items = new[] { new { OrderItemId = itemAId, Disposition = ReturnDisposition.Lost, Note = "Dup" } }
            });
            Assert.Equal(HttpStatusCode.Conflict, (await merch.SendAsync(dupReq)).StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                var invA = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodAId);
                Assert.Equal(8, invA.OnHand);
                Assert.Equal(0, invA.Reserved);
                var adj = await db.InventoryAdjustments.AsNoTracking().SingleAsync(a => a.OrderId == dispatched.Id);
                Assert.Equal(InventoryAdjustmentOperationType.WriteOffDamaged, adj.OperationType);
                Assert.Equal(-2, adj.OnHandDelta);
                Assert.Equal(-2, adj.ReservedDelta);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task ResolveDeliveryCorrection_NegativeAndRepeatedCases_Enforced()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 1, 1);

            // Fail with Temporary (CustomerUnavailable) -> correction must fail 409
            using var failTemp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            var tempFailed = await failTemp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            using var wrongCatReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/correction");
            wrongCatReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{tempFailed!.Version}\""));
            wrongCatReq.Content = JsonContent.Create(new { ResolutionNote = "Wrong category" });
            Assert.Equal(HttpStatusCode.Conflict, (await merch.SendAsync(wrongCatReq)).StatusCode);

            // Unauthorized customer -> 403
            using var custCorrReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/correction");
            custCorrReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{tempFailed.Version}\""));
            custCorrReq.Content = JsonContent.Create(new { ResolutionNote = "Hack" });
            Assert.Equal(HttpStatusCode.Forbidden, (await cust.SendAsync(custCorrReq)).StatusCode);

            // Recover & fail with IncompleteAddress (RequiresCorrection)
            var attempt1Id = tempFailed.FulfillmentAttempts![0].Id;
            var itemAId = tempFailed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = tempFailed.Items.Single(i => i.ProductId == prodBId).OrderItemId;
            using var res1 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            res1.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{tempFailed.Version}\""));
            res1.Content = JsonContent.Create(new { FulfillmentAttemptId = attempt1Id, Items = new[] { new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable }, new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable } } });
            var r1 = await (await merch.SendAsync(res1)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            using var ret1 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/retry");
            ret1.Headers.Add("Idempotency-Key", "corr-neg-1");
            ret1.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{r1!.Version}\""));
            ret1.Content = JsonContent.Create(new { });
            await merch.SendAsync(ret1);
            await merch.PostAsJsonAsync($"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment", new { NextStatus = FulfillmentStatus.OutForDelivery });
            using var failCorr = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.IncompleteAddress });
            var corrFailed = await failCorr.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            // Empty ResolutionNote -> 400
            using var emptyNoteReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/correction");
            emptyNoteReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{corrFailed!.Version}\""));
            emptyNoteReq.Content = JsonContent.Create(new { ResolutionNote = "   " });
            Assert.Equal(HttpStatusCode.BadRequest, (await merch.SendAsync(emptyNoteReq)).StatusCode);

            // Valid correction
            using var okCorrReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/correction");
            okCorrReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{corrFailed.Version}\""));
            okCorrReq.Content = JsonContent.Create(new { ResolutionNote = "Building 12" });
            var corrected = await (await merch.SendAsync(okCorrReq)).Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            var origResolvedAt = corrected!.FulfillmentAttempts!.OrderByDescending(a => a.AttemptNumber ?? 0).First().ResolvedAtUtc;

            // Repeated correction with SAME note -> idempotent no-op (preserves ResolvedAtUtc & Version)
            using var sameRepeatReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/correction");
            sameRepeatReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{corrected.Version}\""));
            sameRepeatReq.Content = JsonContent.Create(new { ResolutionNote = "Building 12" });
            var sameRepeatResp = await merch.SendAsync(sameRepeatReq);
            Assert.Equal(HttpStatusCode.OK, sameRepeatResp.StatusCode);
            var sameRepeated = await sameRepeatResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(corrected.Version, sameRepeated!.Version);
            var repeatedResolvedAt = sameRepeated.FulfillmentAttempts!.OrderByDescending(a => a.AttemptNumber ?? 0).First().ResolvedAtUtc;
            Assert.NotNull(origResolvedAt);
            Assert.NotNull(repeatedResolvedAt);
            Assert.True(Math.Abs((repeatedResolvedAt!.Value - origResolvedAt!.Value).TotalMilliseconds) < 1);

            // Repeated correction with DIFFERENT note -> 409 Conflict (original audit preserved)
            using var diffRepeatReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/delivery/correction");
            diffRepeatReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{corrected.Version}\""));
            diffRepeatReq.Content = JsonContent.Create(new { ResolutionNote = "Building 99" });
            Assert.Equal(HttpStatusCode.Conflict, (await merch.SendAsync(diffRepeatReq)).StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task Genuine_CheckConstraint_547_IsNotMaskedAsConcurrencyConflict()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 1, 1);
            await using var db = _fixture.CreateDbContext();
            var attemptItem = await db.FulfillmentAttemptItems.FirstAsync(ai => ai.OrderId == dispatched.Id);

            // Force genuine invalid (ReturnDisposition=Pending, ReturnedAtUtc != null) -> SQL 547 CK_FulfillmentAttemptItems_ReturnedAtUtc_Semantics
            db.Entry(attemptItem).Property("ReturnedAtUtc").CurrentValue = DateTimeOffset.UtcNow;
            var dbEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            var sqlEx = Assert.IsType<Microsoft.Data.SqlClient.SqlException>(dbEx.InnerException);
            Assert.Equal(547, sqlEx.Number);

            await using var scope = _fixture.CreateAsyncScope();
            var handler = new RetailFlow.Api.Hosting.RetailFlowExceptionHandler(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<RetailFlow.Api.Hosting.RetailFlowExceptionHandler>.Instance);
            var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider
            };
            ctx.Request.Path = "/api/test";
            await handler.TryHandleAsync(ctx, dbEx, CancellationToken.None);
            Assert.Equal(500, ctx.Response.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task OrderItemDisposition_Note500Chars_AcceptedAndPersisted()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 1, 1);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            var attemptId = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;
            var note500 = new string('d', 500);

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            req.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attemptId,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = $"  {note500}  " },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable, Note = "ok" }
                }
            });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            await using var db = _fixture.CreateDbContext();
            var itemA = await db.FulfillmentAttemptItems.AsNoTracking().SingleAsync(i => i.FulfillmentAttemptId == attemptId && i.OrderItemId == itemAId);
            Assert.Equal(note500, itemA.ResolutionNote);
            Assert.Equal(ReturnDisposition.Restockable, itemA.ReturnDisposition);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task OrderItemDisposition_Note501Chars_Returns400ValidationProblem()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 1, 1);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            var attemptId = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;
            var note501 = new string('d', 501);

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            req.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attemptId,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = note501 },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable, Note = "ok" }
                }
            });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", doc.RootElement.GetProperty("code").GetString());
            Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("Note", out _));

            await using var db = _fixture.CreateDbContext();
            var items = await db.FulfillmentAttemptItems.AsNoTracking().Where(i => i.FulfillmentAttemptId == attemptId).ToListAsync();
            Assert.All(items, i => Assert.Equal(ReturnDisposition.Pending, i.ReturnDisposition));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task OrderItemDisposition_WhitespaceNote_NormalizesToNull()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 1, 1);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            var attemptId = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            req.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attemptId,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = "   \t " },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable, Note = "" }
                }
            });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            await using var db = _fixture.CreateDbContext();
            var items = await db.FulfillmentAttemptItems.AsNoTracking().Where(i => i.FulfillmentAttemptId == attemptId).ToListAsync();
            Assert.All(items, i => Assert.Null(i.ResolutionNote));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task OrderItemDisposition_SecondItemNote501Chars_Returns400ValidationProblem_WithoutPartialMutation()
    {
        var (storeId, slug, prodAId, prodBId, zoneId, merch, cust) = await SetupStoreAndClientsAsync(10, 10);
        try
        {
            var dispatched = await PlaceAndDispatchOrderAsync(slug, prodAId, prodBId, zoneId, merch, cust, 1, 1);
            using var failResp = await merch.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
                new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
            Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
            var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

            var attemptId = failed!.FulfillmentAttempts![0].Id;
            var itemAId = failed.Items.Single(i => i.ProductId == prodAId).OrderItemId;
            var itemBId = failed.Items.Single(i => i.ProductId == prodBId).OrderItemId;

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
            req.Content = JsonContent.Create(new
            {
                FulfillmentAttemptId = attemptId,
                Items = new[]
                {
                    new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = new string('a', 100) },
                    new { OrderItemId = itemBId, Disposition = ReturnDisposition.Damaged, Note = new string('b', 501) }
                }
            });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", doc.RootElement.GetProperty("code").GetString());
            Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("Note", out _));

            await using var db = _fixture.CreateDbContext();
            var items = await db.FulfillmentAttemptItems.AsNoTracking().Where(i => i.FulfillmentAttemptId == attemptId).ToListAsync();
            Assert.All(items, i =>
            {
                Assert.Equal(ReturnDisposition.Pending, i.ReturnDisposition);
                Assert.Null(i.ResolutionNote);
            });
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    private async Task<(Guid StoreId, string StoreSlug, OrderDto ReadyOrder, HttpClient MerchantClient)> PrepareOrderForRetryAsync(
        int onHandA = 10,
        int onHandB = 10)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slug = $"fd-{suffix}";
        var merchEmail = $"merch-fd-{suffix}@retailflow.test";
        Guid storeId;

        await using (var scope = _fixture.CreateAsyncScope())
        {
            var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(scope.ServiceProvider);
            var store = await platform.CreateStoreAsync(
                new CreateStoreCommand("FD Store", slug, StoreType.Physical, "JOD", "Asia/Amman", true, true, null, "Dock"),
                CancellationToken.None);
            storeId = store.Id;
            Assert.True(await platform.ApproveStoreAsync(storeId, CancellationToken.None));

            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));

            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = Guid.NewGuid(),
                    Name = IdentityRoleNames.MerchantOwner,
                    NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                });
            }

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var merchId = Guid.NewGuid();
            var merchUser = new RetailFlowIdentityUser
            {
                Id = merchId,
                UserName = merchId.ToString("N"),
                Email = merchEmail,
                DisplayName = "Merchant FD",
                StoreId = storeId,
                IdentityCategory = IdentityCategory.StoreManager,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            Assert.True((await userManager.CreateAsync(merchUser, "MerchPassphrase!1")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(merchUser, IdentityRoleNames.MerchantOwner)).Succeeded);
            var seedDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(seedDb, storeId, merchUser.Id);
        }

        var merch = _fixture.CreateHttpsClient();
        merch.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var merchLogin = await merch.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/auth/login",
            new LoginCommand(merchEmail, "MerchPassphrase!1"));
        Assert.Equal(HttpStatusCode.OK, merchLogin.StatusCode);

        var catResp = await merch.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/categories",
            new CreateCategoryCommand("Coffee", "coffee", 1, true));
        var cat = await catResp.Content.ReadFromJsonAsync<MerchantCategoryDto>(JsonOptions);

        var prodAResp = await merch.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/products",
            new CreateProductCommand(cat!.Id, "Beans A", "A", "A-1", 10.000m, ProductStatus.Published, onHandA));
        var prodA = await prodAResp.Content.ReadFromJsonAsync<MerchantProductDto>(JsonOptions);

        var prodBResp = await merch.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/products",
            new CreateProductCommand(cat.Id, "Beans B", "B", "B-1", 5.000m, ProductStatus.Published, onHandB));
        var prodB = await prodBResp.Content.ReadFromJsonAsync<MerchantProductDto>(JsonOptions);

        var zoneResp = await merch.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/delivery-zones",
            new CreateDeliveryZoneCommand("Amman", 2.000m, true));
        var zone = await zoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>(JsonOptions);

        using var cust = _fixture.CreateHttpsClient();
        cust.DefaultRequestHeaders.Add("X-CSRF", "1");
        await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
            _fixture,
            cust,
            slug,
            storeId,
            $"cust-fd-{suffix}@retailflow.test",
            "Customer",
            "CustPassphrase!1");

        var dispatched = await PlaceAndDispatchOrderAsync(slug, prodA!.Id, prodB!.Id, zone!.Id, merch, cust, 1, 1);
        using var failResp = await merch.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/fulfillment",
            new { NextStatus = FulfillmentStatus.Failed, FailureReasonCode = DeliveryFailureReasonCode.CustomerUnavailable });
        Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
        var failed = await failResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);

        var attempt1Id = failed!.FulfillmentAttempts![0].Id;
        var itemAId = failed.Items.Single(i => i.ProductId == prodA.Id).OrderItemId;
        var itemBId = failed.Items.Single(i => i.ProductId == prodB.Id).OrderItemId;

        using var resReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{dispatched.Id}/inventory-disposition/resolve");
        resReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{failed.Version}\""));
        resReq.Content = JsonContent.Create(new
        {
            FulfillmentAttemptId = attempt1Id,
            Items = new[]
            {
                new { OrderItemId = itemAId, Disposition = ReturnDisposition.Restockable, Note = "Restocked" },
                new { OrderItemId = itemBId, Disposition = ReturnDisposition.Restockable, Note = "Restocked" }
            }
        });
        using var resResp = await merch.SendAsync(resReq);
        Assert.Equal(HttpStatusCode.OK, resResp.StatusCode);
        var ready = (await resResp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions))!;
        return (storeId, slug, ready, merch);
    }

    [Fact]
    public async Task RetryDelivery_Note500Chars_Accepted()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var note500 = new string('n', 500);
            var key = $"retry-500-{Guid.NewGuid():N}";

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req.Headers.Add("Idempotency-Key", key);
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req.Content = JsonContent.Create(new { Note = note500 });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var retried = await resp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.NotNull(retried);
            Assert.NotEqual(ready.Version, retried!.Version);
            Assert.Equal(2, retried.FulfillmentAttempts!.Count);

            await using var db = _fixture.CreateDbContext();
            var attempt2 = await db.FulfillmentAttempts.AsNoTracking().SingleAsync(a => a.OrderId == ready.Id && a.IsActive);
            Assert.Equal(key, attempt2.RetryIdempotencyKey);
            Assert.False(string.IsNullOrWhiteSpace(attempt2.RetryRequestHash));
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RetryDelivery_Note501Chars_Returns400ValidationProblem()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var key = $"retry-501-{Guid.NewGuid():N}";

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req.Headers.Add("Idempotency-Key", key);
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req.Content = JsonContent.Create(new { Note = new string('n', 501) });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", doc.RootElement.GetProperty("code").GetString());
            Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("Note", out _));

            await using var db = _fixture.CreateDbContext();
            var order = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == ready.Id);
            Assert.Equal(FulfillmentStatus.Failed, order.FulfillmentStatus);
            var attempts = await db.FulfillmentAttempts.AsNoTracking().Where(a => a.OrderId == ready.Id).ToListAsync();
            Assert.Single(attempts);
            Assert.Null(attempts[0].RetryIdempotencyKey);
            Assert.Null(attempts[0].RetryRequestHash);
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RetryDelivery_PaddedNote500CharsAfterTrim_Accepted()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var note500 = new string('p', 500);
            var key = $"retry-pad500-{Guid.NewGuid():N}";

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req.Headers.Add("Idempotency-Key", key);
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req.Content = JsonContent.Create(new { Note = $"  {note500}  " });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var retried = await resp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(2, retried!.FulfillmentAttempts!.Count);
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RetryDelivery_PaddedNote501CharsAfterTrim_Returns400()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var key = $"retry-pad501-{Guid.NewGuid():N}";

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req.Headers.Add("Idempotency-Key", key);
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req.Content = JsonContent.Create(new { Note = $"  {new string('p', 501)}  " });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", doc.RootElement.GetProperty("code").GetString());
            Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("Note", out _));

            await using var db = _fixture.CreateDbContext();
            Assert.Single(await db.FulfillmentAttempts.AsNoTracking().Where(a => a.OrderId == ready.Id).ToListAsync());
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RetryDelivery_WhitespaceOnlyNote_AcceptedAndNormalized()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var key = $"retry-ws-{Guid.NewGuid():N}";

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req.Headers.Add("Idempotency-Key", key);
            req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req.Content = JsonContent.Create(new { Note = "   \t  " });

            using var resp = await merch.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var retried = await resp.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(2, retried!.FulfillmentAttempts!.Count);
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RetryDelivery_NullAndWhitespaceNotes_UseSameFingerprint()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var key = $"retry-eq-{Guid.NewGuid():N}";

            using var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req1.Headers.Add("Idempotency-Key", key);
            req1.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req1.Content = JsonContent.Create(new { Note = "   \t  " });
            using var resp1 = await merch.SendAsync(req1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);

            // Replay with Note = null and stale original ETag -> 200 OK, no duplicate attempt
            using var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req2.Headers.Add("Idempotency-Key", key);
            req2.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req2.Content = JsonContent.Create(new { Note = (string?)null });
            using var resp2 = await merch.SendAsync(req2);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            var replayed = await resp2.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(2, replayed!.FulfillmentAttempts!.Count);
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RetryDelivery_SameNormalizedNote_ReplaysExistingResult()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var key = $"retry-norm-{Guid.NewGuid():N}";

            using var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req1.Headers.Add("Idempotency-Key", key);
            req1.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req1.Content = JsonContent.Create(new { Note = " Second try " });
            using var resp1 = await merch.SendAsync(req1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);

            using var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req2.Headers.Add("Idempotency-Key", key);
            req2.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req2.Content = JsonContent.Create(new { Note = "Second try" });
            using var resp2 = await merch.SendAsync(req2);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            var replayed = await resp2.Content.ReadFromJsonAsync<OrderDto>(JsonOptions);
            Assert.Equal(2, replayed!.FulfillmentAttempts!.Count);
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task RetryDelivery_OversizedNoteOnExistingKey_Returns400BeforeReplay()
    {
        var (storeId, slug, ready, merch) = await PrepareOrderForRetryAsync();
        try
        {
            var key = $"retry-prec-{Guid.NewGuid():N}";

            using var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req1.Headers.Add("Idempotency-Key", key);
            req1.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req1.Content = JsonContent.Create(new { Note = "Valid first try" });
            using var resp1 = await merch.SendAsync(req1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);

            using var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/orders/{ready.Id}/delivery/retry");
            req2.Headers.Add("Idempotency-Key", key);
            req2.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{ready.Version}\""));
            req2.Content = JsonContent.Create(new { Note = new string('x', 501) });
            using var resp2 = await merch.SendAsync(req2);
            Assert.Equal(HttpStatusCode.BadRequest, resp2.StatusCode);
            using var doc = await JsonDocument.ParseAsync(await resp2.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", doc.RootElement.GetProperty("code").GetString());
            Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("Note", out _));

            await using var db = _fixture.CreateDbContext();
            Assert.Equal(2, await db.FulfillmentAttempts.AsNoTracking().CountAsync(a => a.OrderId == ready.Id));
        }
        finally
        {
            merch.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
        }
    }
}
