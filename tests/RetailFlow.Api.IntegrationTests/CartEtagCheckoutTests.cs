using RetailFlow.Api.IntegrationTests.Helpers;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class CartEtagCheckoutTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public CartEtagCheckoutTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateInstanceFactory()
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["PlatformSecurity:RequireAdminMfa"] = "false"
                    });
                });
            });
    }

    private async Task<(Guid StoreId, string StoreSlug, Guid ProductId)> SetupStoreAndProductAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Cart ETag Store", $"cartetag-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "General", $"gen-{suffix}", true, 1);
        var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Espresso", 12m, settings, Jod, ProductStatus.Published, now);
        var inv = InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, onHand: 10, reserved: 0);

        await using var db = _fixture.CreateDbContext();
        if (!await db.Currencies.AnyAsync(c => c.Code == "JOD"))
        {
            db.Currencies.Add(Jod);
        }
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        db.Categories.Add(cat);
        db.Products.Add(prod);
        db.InventoryItems.Add(inv);
        await db.SaveChangesAsync();

        return (store.Id, store.Slug, prod.Id);
    }

    private async Task<Guid> RegisterCustomerAsync(HttpClient client, string slug, string email)
    {
        var dto = await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
            _fixture,
            client,
            slug,
            email,
            "Cart ETag Tester",
            "CartPassphrase!2026");
        return dto.UserId;
    }

    private sealed class FailOnCartItemDeleteInterceptor : DbCommandInterceptor
    {
        public bool Triggered { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrow(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrow(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void MaybeThrow(DbCommand command)
        {
            if (!Triggered && command.CommandText.Contains("DELETE FROM [CartItems]", StringComparison.OrdinalIgnoreCase))
            {
                Triggered = true;
                throw new InvalidOperationException("Simulated failure on CartItems DELETE before commit.");
            }
        }
    }

    private sealed class FailOnCartItemDeleteAfterCartUpdateInterceptor : DbCommandInterceptor
    {
        private int _sequence;

        public bool CartUpdateObserved { get; private set; }
        public bool CartItemDeleteFailureTriggered { get; private set; }
        public int CartUpdateSequence { get; private set; }
        public int CartItemDeleteSequence { get; private set; }
        public Guid CartUpdateCommandId { get; private set; }
        public Guid CartItemDeleteCommandId { get; private set; }
        public Guid? CartUpdateTransactionId { get; private set; }
        public Guid? CartItemDeleteTransactionId { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            RecordCartUpdateIfMatched(command, eventData);
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            RecordCartUpdateIfMatched(command, eventData);
            return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrowOnCartItemDelete(command, eventData);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrowOnCartItemDelete(command, eventData);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void RecordCartUpdateIfMatched(DbCommand command, CommandExecutedEventData eventData)
        {
            if (!CartUpdateObserved &&
                command.CommandText.Contains("UPDATE [Carts]", StringComparison.OrdinalIgnoreCase) &&
                !command.CommandText.Contains("DELETE FROM [CartItems]", StringComparison.OrdinalIgnoreCase))
            {
                CartUpdateObserved = true;
                CartUpdateSequence = Interlocked.Increment(ref _sequence);
                CartUpdateCommandId = eventData.CommandId;
                CartUpdateTransactionId = eventData.Context?.Database.CurrentTransaction?.TransactionId;
            }
        }

        private void MaybeThrowOnCartItemDelete(DbCommand command, CommandEventData eventData)
        {
            if (!CartItemDeleteFailureTriggered &&
                command.CommandText.Contains("DELETE FROM [CartItems]", StringComparison.OrdinalIgnoreCase))
            {
                CartItemDeleteFailureTriggered = true;
                CartItemDeleteSequence = Interlocked.Increment(ref _sequence);
                CartItemDeleteCommandId = eventData.CommandId;
                CartItemDeleteTransactionId = eventData.Context?.Database.CurrentTransaction?.TransactionId;
                throw new InvalidOperationException("Simulated failure on CartItems DELETE after Cart UPDATE before commit.");
            }
        }
    }

    // Scenario A — Successful Checkout advances Cart.RowVersion (Expected RED on baseline)
    [Fact]
    public async Task ScenarioA_SuccessfulCheckout_AdvancesCartRowVersion()
    {
        var (storeId, slug, productId) = await SetupStoreAndProductAsync();

        try
        {
            using var client = _fixture.CreateHttpsClient();
            client.DefaultRequestHeaders.Add("X-CSRF", "1");
            await RegisterCustomerAsync(client, slug, $"etag-a-{slug}@test.local");

            using var putResp = await client.PutAsJsonAsync($"/api/stores/{slug}/cart/items", new UpsertCartItemCommand(productId, 2));
            Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);

            using var getBefore = await client.GetAsync($"/api/stores/{slug}/cart");
            Assert.Equal(HttpStatusCode.OK, getBefore.StatusCode);
            var etagBefore = getBefore.Headers.ETag?.Tag;
            Assert.False(string.IsNullOrWhiteSpace(etagBefore));

            byte[] rowVersionBefore;
            await using (var dbBefore = _fixture.CreateDbContext())
            {
                rowVersionBefore = (await dbBefore.Carts.AsNoTracking().SingleAsync(c => c.StoreId == storeId)).RowVersion;
            }

            using var checkoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/checkout")
            {
                Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Pickup, null, null))
            };
            checkoutReq.Headers.TryAddWithoutValidation("Idempotency-Key", $"etag-a-{Guid.NewGuid():N}");
            using var checkoutResp = await client.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);

            await using (var dbAfter = _fixture.CreateDbContext())
            {
                Assert.Equal(0, await dbAfter.CartItems.AsNoTracking().CountAsync(ci => ci.StoreId == storeId));
                var rowVersionAfter = (await dbAfter.Carts.AsNoTracking().SingleAsync(c => c.StoreId == storeId)).RowVersion;
                Assert.False(rowVersionAfter.SequenceEqual(rowVersionBefore),
                    "Expected Cart.RowVersion to advance after Checkout emptied CartItems.");
            }

            using var getAfter = await client.GetAsync($"/api/stores/{slug}/cart");
            Assert.Equal(HttpStatusCode.OK, getAfter.StatusCode);
            var etagAfter = getAfter.Headers.ETag?.Tag;
            Assert.NotEqual(etagBefore, etagAfter);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    // Scenario B — Stale pre-Checkout ETag returns 412 Precondition Failed (Expected RED on baseline)
    [Fact]
    public async Task ScenarioB_PostCheckout_StalePreCheckoutETag_Returns412PreconditionFailed()
    {
        var (storeId, slug, productId) = await SetupStoreAndProductAsync();

        try
        {
            using var client = _fixture.CreateHttpsClient();
            client.DefaultRequestHeaders.Add("X-CSRF", "1");
            await RegisterCustomerAsync(client, slug, $"etag-b-{slug}@test.local");

            using var putResp = await client.PutAsJsonAsync($"/api/stores/{slug}/cart/items", new UpsertCartItemCommand(productId, 2));
            Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
            var etagBefore = putResp.Headers.ETag?.Tag;
            Assert.False(string.IsNullOrWhiteSpace(etagBefore));

            using var checkoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/checkout")
            {
                Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Pickup, null, null))
            };
            checkoutReq.Headers.TryAddWithoutValidation("Idempotency-Key", $"etag-b-{Guid.NewGuid():N}");
            using var checkoutResp = await client.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);

            using var stalePut = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/cart/items")
            {
                Content = JsonContent.Create(new UpsertCartItemCommand(productId, 1))
            };
            stalePut.Headers.TryAddWithoutValidation("If-Match", etagBefore);
            using var staleResp = await client.SendAsync(stalePut);
            Assert.Equal(HttpStatusCode.PreconditionFailed, staleResp.StatusCode);

            var problemJson = await staleResp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(problemJson);
            Assert.Equal("cart_concurrency_conflict", doc.RootElement.GetProperty("code").GetString());

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(0, await verifyDb.CartItems.AsNoTracking().CountAsync(ci => ci.StoreId == storeId));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    // Scenario C — Idempotent Replay does not advance Cart.RowVersion again (Regression Guard — Expected Pass)
    [Fact]
    public async Task ScenarioC_IdempotentCheckoutReplay_DoesNotAdvanceCartRowVersionAgain()
    {
        var (storeId, slug, productId) = await SetupStoreAndProductAsync();

        try
        {
            using var client = _fixture.CreateHttpsClient();
            client.DefaultRequestHeaders.Add("X-CSRF", "1");
            await RegisterCustomerAsync(client, slug, $"etag-c-{slug}@test.local");

            using var putResp = await client.PutAsJsonAsync($"/api/stores/{slug}/cart/items", new UpsertCartItemCommand(productId, 2));
            Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);

            var idempotencyKey = $"etag-c-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            using var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/checkout") { Content = JsonContent.Create(cmd) };
            req1.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
            using var resp1 = await client.SendAsync(req1);
            Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);

            byte[] rowVersionAfterCheckout;
            await using (var db1 = _fixture.CreateDbContext())
            {
                rowVersionAfterCheckout = (await db1.Carts.AsNoTracking().SingleAsync(c => c.StoreId == storeId)).RowVersion;
            }

            using var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/checkout") { Content = JsonContent.Create(cmd) };
            req2.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
            using var resp2 = await client.SendAsync(req2);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);

            await using (var db2 = _fixture.CreateDbContext())
            {
                Assert.Equal(1, await db2.Orders.AsNoTracking().CountAsync(o => o.StoreId == storeId));
                var rowVersionAfterReplay = (await db2.Carts.AsNoTracking().SingleAsync(c => c.StoreId == storeId)).RowVersion;
                Assert.True(rowVersionAfterReplay.SequenceEqual(rowVersionAfterCheckout),
                    "Idempotent replay must not advance Cart.RowVersion again.");
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    // Scenario D — Rollback on CartItems DELETE failure preserves Cart.RowVersion, CartItems, Orders, and Inventory (Regression Guard — Expected Pass)
    [Fact]
    public async Task ScenarioD_CheckoutRollbackOnCartItemDeleteFailure_PreservesCartRowVersionAndItems()
    {
        await using var tempDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var connStr = tempDb.TargetConnectionString;
        var baseOptions = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connStr).Options;

        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            await db.Database.MigrateAsync();
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Rollback ETag Shop", $"rb-etag-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Beans", 12.000m, settings, Jod, ProductStatus.Published, now);
        var inv = InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, onHand: 10, reserved: 0);
        var customerId = Guid.NewGuid();
        var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
        var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, prod.Id, 2);

        byte[] rowVersionBefore;
        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            if (!await db.Currencies.AnyAsync(c => c.Code == "JOD"))
            {
                db.Currencies.Add(Jod);
            }
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.Add(prod);
            db.InventoryItems.Add(inv);
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();

            rowVersionBefore = (await db.Carts.AsNoTracking().SingleAsync(c => c.Id == cart.Id)).RowVersion;
        }

        var interceptor = new FailOnCartItemDeleteInterceptor();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(connStr).AddInterceptors(interceptor));
        await using var sp = services.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();

        var svc = new CheckoutService(
            scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>(),
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CheckoutService>.Instance,
            TimeProvider.System);

        var key = $"rb-etag-{Guid.NewGuid():N}";
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            svc.CheckoutAsync(store.Id, customerId, key, new CheckoutCommand(FulfillmentMode.Pickup, null, null), CancellationToken.None));
        Assert.IsType<InvalidOperationException>(ex.InnerException);

        Assert.True(interceptor.Triggered, "Expected failure to be injected at DELETE FROM [CartItems] before commit.");

        await using var verifyDb = new RetailFlowDbContext(baseOptions);
        Assert.Equal(0, await verifyDb.Orders.AsNoTracking().CountAsync(o => o.StoreId == store.Id));
        var reloadedInv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
        Assert.Equal(0, reloadedInv.Reserved);
        Assert.Equal(1, await verifyDb.CartItems.AsNoTracking().CountAsync(ci => ci.StoreId == store.Id));
        var rowVersionAfter = (await verifyDb.Carts.AsNoTracking().SingleAsync(c => c.Id == cart.Id)).RowVersion;
        Assert.True(rowVersionAfter.SequenceEqual(rowVersionBefore),
            "Rolled-back Checkout must preserve original Cart.RowVersion.");
    }

    // Scenario E — Rollback after UPDATE [Carts] and before DELETE FROM [CartItems] preserves original state (RED on baseline: CartUpdateObserved = false)
    [Fact]
    public async Task ScenarioE_CheckoutRollbackAfterCartRowVersionUpdate_PreservesOriginalState()
    {
        await using var tempDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var connStr = tempDb.TargetConnectionString;
        var baseOptions = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connStr).Options;

        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            await db.Database.MigrateAsync();
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Rollback After Cart Update Shop", $"rb-cart-upd-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Beans", 12.000m, settings, Jod, ProductStatus.Published, now);
        var inv = InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, onHand: 10, reserved: 0);
        var customerId = Guid.NewGuid();
        var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
        var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, prod.Id, 2);

        byte[] rowVersionBefore;
        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            if (!await db.Currencies.AnyAsync(c => c.Code == "JOD"))
            {
                db.Currencies.Add(Jod);
            }
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.Add(prod);
            db.InventoryItems.Add(inv);
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();

            rowVersionBefore = (await db.Carts.AsNoTracking().SingleAsync(c => c.Id == cart.Id)).RowVersion;
        }

        var interceptor = new FailOnCartItemDeleteAfterCartUpdateInterceptor();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(connStr).AddInterceptors(interceptor));
        await using var sp = services.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();

        var svc = new CheckoutService(
            scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>(),
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CheckoutService>.Instance,
            TimeProvider.System);

        var key = $"rb-upd-etag-{Guid.NewGuid():N}";
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            svc.CheckoutAsync(store.Id, customerId, key, new CheckoutCommand(FulfillmentMode.Pickup, null, null), CancellationToken.None));
        Assert.IsType<InvalidOperationException>(ex.InnerException);

        Assert.True(interceptor.CartItemDeleteFailureTriggered,
            "Expected failure to be injected at DELETE FROM [CartItems] before commit.");

        await using var verifyDb = new RetailFlowDbContext(baseOptions);
        Assert.Equal(0, await verifyDb.Orders.AsNoTracking().CountAsync(o => o.StoreId == store.Id));
        var reloadedInv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
        Assert.Equal(0, reloadedInv.Reserved);
        Assert.Equal(1, await verifyDb.CartItems.AsNoTracking().CountAsync(ci => ci.StoreId == store.Id));
        var rowVersionAfter = (await verifyDb.Carts.AsNoTracking().SingleAsync(c => c.Id == cart.Id)).RowVersion;
        Assert.True(rowVersionAfter.SequenceEqual(rowVersionBefore),
            "Rolled-back Checkout must preserve original Cart.RowVersion.");

        Assert.True(interceptor.CartUpdateObserved,
            "Expected UPDATE [Carts] to execute before DELETE FROM [CartItems] failure.");
        Assert.True(interceptor.CartUpdateSequence > 0 && interceptor.CartUpdateSequence < interceptor.CartItemDeleteSequence,
            $"Expected UPDATE [Carts] sequence ({interceptor.CartUpdateSequence}) < DELETE FROM [CartItems] sequence ({interceptor.CartItemDeleteSequence}).");
        Assert.NotEqual(Guid.Empty, interceptor.CartUpdateCommandId);
        Assert.NotEqual(Guid.Empty, interceptor.CartItemDeleteCommandId);
        Assert.NotEqual(interceptor.CartUpdateCommandId, interceptor.CartItemDeleteCommandId);
        Assert.NotNull(interceptor.CartUpdateTransactionId);
        Assert.Equal(interceptor.CartUpdateTransactionId, interceptor.CartItemDeleteTransactionId);
    }

    // Scenario F — Concurrent Cart modification during Checkout triggers ConcurrencyConflict on Cart.RowVersion and preserves competing Cart state
    [Fact]
    public async Task ScenarioF_ConcurrentCartModificationDuringCheckout_ReturnsConcurrencyConflictAndPreservesState()
    {
        await using var tempDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var connStr = tempDb.TargetConnectionString;
        var baseOptions = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connStr).Options;

        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            await db.Database.MigrateAsync();
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Concurrent Cart Mod Shop", $"conc-cart-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Beans", 12.000m, settings, Jod, ProductStatus.Published, now);
        var inv = InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, onHand: 10, reserved: 0);
        var customerId = Guid.NewGuid();
        var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
        var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, prod.Id, 2);

        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            if (!await db.Currencies.AnyAsync(c => c.Code == "JOD"))
            {
                db.Currencies.Add(Jod);
            }
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.Add(prod);
            db.InventoryItems.Add(inv);
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();
        }

        var hook = new BarrierFinalizationHook();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(connStr));
        await using var sp = services.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();

        var svc = new CheckoutService(
            scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>(),
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CheckoutService>.Instance,
            TimeProvider.System,
            hook);

        var key = $"conc-cart-{Guid.NewGuid():N}";
        var checkoutTask = svc.CheckoutAsync(store.Id, customerId, key, new CheckoutCommand(FulfillmentMode.Pickup, null, null), CancellationToken.None);
        await hook.Entered.WaitAsync(TimeSpan.FromSeconds(10));

        byte[] competingRowVersion;
        await using (var competingDb = new RetailFlowDbContext(baseOptions))
        {
            var competingCart = await competingDb.Carts.SingleAsync(c => c.Id == cart.Id);
            competingCart.Touch(DateTimeOffset.UtcNow.AddSeconds(1));
            competingDb.Entry(competingCart).Property(c => c.UpdatedAtUtc).IsModified = true;
            await competingDb.SaveChangesAsync();
            competingRowVersion = competingCart.RowVersion;
        }

        hook.Release();
        var result = await checkoutTask;
        Assert.Equal(CheckoutOutcomeStatus.ConcurrencyConflict, result.Status);

        await using var verifyDb = new RetailFlowDbContext(baseOptions);
        Assert.Equal(0, await verifyDb.Orders.AsNoTracking().CountAsync(o => o.StoreId == store.Id));
        var reloadedInv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
        Assert.Equal(0, reloadedInv.Reserved);
        Assert.Equal(1, await verifyDb.CartItems.AsNoTracking().CountAsync(ci => ci.StoreId == store.Id));
        var reloadedCart = await verifyDb.Carts.AsNoTracking().SingleAsync(c => c.Id == cart.Id);
        Assert.True(reloadedCart.RowVersion.SequenceEqual(competingRowVersion),
            "Concurrent Cart modification must be preserved when Checkout fails with ConcurrencyConflict.");
        var claim = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
        Assert.Equal(CheckoutRequestStatus.Failed, claim.Status);
    }

    // Scenario G — Direct CartItem.RowVersion conflict in SaveChanges #2 (without touching Cart.RowVersion) rolls back SaveChanges #1 under MARS off/on
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScenarioG_ConcurrentCartItemModificationDuringCheckout_ReturnsConcurrencyConflictAndPreservesState(bool enableMars)
    {
        await using var tempDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var connBuilder = new SqlConnectionStringBuilder(tempDb.TargetConnectionString)
        {
            MultipleActiveResultSets = enableMars
        };
        var connStr = connBuilder.ConnectionString;
        var baseOptions = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connStr).Options;

        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            await db.Database.MigrateAsync();
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Concurrent CartItem Shop", $"conc-ci-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Beans", 12.000m, settings, Jod, ProductStatus.Published, now);
        var inv = InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, onHand: 10, reserved: 0);
        var customerId = Guid.NewGuid();
        var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
        var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, prod.Id, 2);

        byte[] cartRowVersionBefore;
        await using (var db = new RetailFlowDbContext(baseOptions))
        {
            if (!await db.Currencies.AnyAsync(c => c.Code == "JOD"))
            {
                db.Currencies.Add(Jod);
            }
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.Add(prod);
            db.InventoryItems.Add(inv);
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();

            cartRowVersionBefore = (await db.Carts.AsNoTracking().SingleAsync(c => c.Id == cart.Id)).RowVersion;
        }

        var hook = new BarrierFinalizationHook();
        var concurrencyInterceptor = new CartItemConcurrencyCaptureInterceptor();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(connStr).AddInterceptors(concurrencyInterceptor));
        await using var sp = services.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();

        var svc = new CheckoutService(
            scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>(),
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CheckoutService>.Instance,
            TimeProvider.System,
            hook);

        var key = $"conc-ci-{enableMars}-{Guid.NewGuid():N}";
        var checkoutTask = svc.CheckoutAsync(store.Id, customerId, key, new CheckoutCommand(FulfillmentMode.Pickup, null, null), CancellationToken.None);
        await hook.Entered.WaitAsync(TimeSpan.FromSeconds(10));

        byte[] competingCartItemRowVersion;
        await using (var competingDb = new RetailFlowDbContext(baseOptions))
        {
            var updatedRows = await competingDb.CartItems
                .Where(ci => ci.Id == cartItem.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(ci => ci.Quantity, 3));
            Assert.Equal(1, updatedRows);

            competingCartItemRowVersion = (await competingDb.CartItems.AsNoTracking().SingleAsync(ci => ci.Id == cartItem.Id)).RowVersion;
        }

        hook.Release();
        var result = await checkoutTask;
        Assert.Equal(CheckoutOutcomeStatus.ConcurrencyConflict, result.Status);
        Assert.True(concurrencyInterceptor.ObservedCartItemConflict, "Expected DbUpdateConcurrencyException on CartItem during SaveChanges #2.");

        await using var verifyDb = new RetailFlowDbContext(baseOptions);
        Assert.Equal(0, await verifyDb.Orders.AsNoTracking().CountAsync(o => o.StoreId == store.Id));
        Assert.Equal(0, await verifyDb.OrderItems.AsNoTracking().CountAsync(oi => oi.StoreId == store.Id));
        var reloadedInv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
        Assert.Equal(0, reloadedInv.Reserved);
        var reloadedItems = await verifyDb.CartItems.AsNoTracking().Where(ci => ci.StoreId == store.Id).ToListAsync();
        var reloadedItem = Assert.Single(reloadedItems);
        Assert.Equal(3, reloadedItem.Quantity);
        Assert.True(reloadedItem.RowVersion.SequenceEqual(competingCartItemRowVersion),
            "Competing CartItem modification must be preserved when Checkout fails with ConcurrencyConflict.");
        var reloadedCart = await verifyDb.Carts.AsNoTracking().SingleAsync(c => c.Id == cart.Id);
        Assert.True(reloadedCart.RowVersion.SequenceEqual(cartRowVersionBefore),
            "Failed Checkout must roll back Cart.RowVersion to its pre-checkout value.");
        var claim = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
        Assert.Equal(CheckoutRequestStatus.Failed, claim.Status);
        Assert.Equal(409, claim.ResponseStatusCode);
    }

    private sealed class CartItemConcurrencyCaptureInterceptor : SaveChangesInterceptor
    {
        public bool ObservedCartItemConflict { get; private set; }

        public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(
            ConcurrencyExceptionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Exception is DbUpdateConcurrencyException dbEx &&
                dbEx.Entries.Any(e => e.Entity is CartItem))
            {
                ObservedCartItemConflict = true;
            }

            return base.ThrowingConcurrencyExceptionAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class BarrierFinalizationHook : ICheckoutFinalizationHook
    {
        private readonly SemaphoreSlim _entered = new(0, 1);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public SemaphoreSlim Entered => _entered;

        public Task OnBeforeFinalizationAsync(Guid claimId, Guid claimToken, CancellationToken cancellationToken)
        {
            _entered.Release();
            return _release.Task.WaitAsync(cancellationToken);
        }

        public void Release() => _release.TrySetResult();
    }
}
