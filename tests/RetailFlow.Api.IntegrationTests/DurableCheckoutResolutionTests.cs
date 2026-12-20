using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class DurableCheckoutResolutionTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public DurableCheckoutResolutionTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task DurableCheckoutIdentity_SurvivesCheckoutRequestCleanup_AndEnforcesPayloadMismatchAndTenantIsolation()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Durable A", $"dura-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Durable B", $"dura-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var customerA = Guid.NewGuid();
        var customerB = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
            var category = Category.Create(Guid.NewGuid(), storeA.Id, "Cat", $"dura-cat-{suffix}", true, 1);
            var product = Product.Create(productId, storeA.Id, category.Id, "Durable Bean", 12m, settingsA, Jod, ProductStatus.Published, now, sku: $"DUR-{suffix}");
            var zone = DeliveryZone.Create(zoneId, storeA.Id, "Abdoun", 2m, settingsA, Jod, now, true);
            var cart = Cart.Create(Guid.NewGuid(), storeA.Id, customerA, now);
            var cartItem = CartItem.Create(Guid.NewGuid(), storeA.Id, cart.Id, productId, 2);

            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), storeA.Id, productId, 10, 0));
            db.DeliveryZones.Add(zone);
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();
        }

        var scopeFactory = CreateScopeFactory();
        var idempotencyKey = $"durable-key-{suffix}";
        var cmd = new CheckoutCommand(FulfillmentMode.Delivery, zoneId, "Rainbow St 50", "0791234567");

        try
        {
            Guid orderId;
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now));
                var result = await svc.CheckoutAsync(storeA.Id, customerA, idempotencyKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Created, result.Status);
                Assert.NotNull(result.Order);
                orderId = result.Order!.Id;

                // Verify durable identity was persisted atomically on Orders
                var persistedOrder = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);
                Assert.Equal(idempotencyKey, persistedOrder.CheckoutIdempotencyKey);
                Assert.NotNull(persistedOrder.CheckoutRequestHash);
                Assert.Equal(64, persistedOrder.CheckoutRequestHash!.Length);
            }

            // Simulate transient CheckoutRequests row expiry and deletion (cleanup job)
            await using (var db = _fixture.CreateDbContext())
            {
                var deleted = await db.CheckoutRequests
                    .Where(r => r.StoreId == storeA.Id && r.CustomerId == customerA && r.IdempotencyKey == idempotencyKey)
                    .ExecuteDeleteAsync();
                Assert.Equal(1, deleted);
            }

            // 1. ResolveCheckoutAsync still returns Completed with original OrderId!
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now.AddHours(48)));
                var resolved = await svc.ResolveCheckoutAsync(storeA.Id, customerA, idempotencyKey, CancellationToken.None);
                Assert.Equal(CheckoutResolutionStatus.Completed, resolved.Status);
                Assert.Equal(orderId, resolved.Order!.Id);

                // 2. Cross-customer and cross-store isolation: MUST return Unresolved (never leak existence!)
                var otherCustomer = await svc.ResolveCheckoutAsync(storeA.Id, customerB, idempotencyKey, CancellationToken.None);
                Assert.Equal(CheckoutResolutionStatus.Unresolved, otherCustomer.Status);
                Assert.Null(otherCustomer.Order);

                var otherStore = await svc.ResolveCheckoutAsync(storeB.Id, customerA, idempotencyKey, CancellationToken.None);
                Assert.Equal(CheckoutResolutionStatus.Unresolved, otherStore.Status);
                Assert.Null(otherStore.Order);

                // 3. Unknown/legacy missing key returns Unresolved (NEVER DefinitivelyNotCommitted)
                var unknown = await svc.ResolveCheckoutAsync(storeA.Id, customerA, $"unknown-{suffix}", CancellationToken.None);
                Assert.Equal(CheckoutResolutionStatus.Unresolved, unknown.Status);
                Assert.Null(unknown.Order);
            }

            // 4. Replay CheckoutAsync AFTER cleanup with empty cart -> returns Replayed (same OrderId)
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now.AddHours(48)));
                var replayed = await svc.CheckoutAsync(storeA.Id, customerA, idempotencyKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Replayed, replayed.Status);
                Assert.Equal(orderId, replayed.Order!.Id);

                // 5. Same key with DIFFERENT payload AFTER cleanup -> PayloadMismatch (no second order!)
                var mismatched = await svc.CheckoutAsync(
                    storeA.Id,
                    customerA,
                    idempotencyKey,
                    cmd with { DeliveryAddress = "DIFFERENT ADDRESS" },
                    CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.PayloadMismatch, mismatched.Status);

                // 6. Exactly 1 Order and 1 inventory reservation (Reserved == 2)
                Assert.Equal(1, await db.Orders.CountAsync(o => o.StoreId == storeA.Id && o.CustomerId == customerA));
                var inv = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeA.Id && i.ProductId == productId);
                Assert.Equal(2, inv.Reserved);
            }

            // 7. Concurrent replays after cleanup return same OrderId with 1 persisted Order
            async Task<CheckoutResult> ConcurrentReplayAsync()
            {
                await using var db = _fixture.CreateDbContext();
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now.AddHours(48)));
                return await svc.CheckoutAsync(storeA.Id, customerA, idempotencyKey, cmd, CancellationToken.None);
            }

            var concurrentResults = await Task.WhenAll(ConcurrentReplayAsync(), ConcurrentReplayAsync());
            Assert.All(concurrentResults, r =>
            {
                Assert.Equal(CheckoutOutcomeStatus.Replayed, r.Status);
                Assert.Equal(orderId, r.Order!.Id);
            });

            // 8. Filtered unique index rejects duplicate (StoreId, CustomerId, CheckoutIdempotencyKey) at SQL level
            await using (var db = _fixture.CreateDbContext())
            {
                var dupEx = await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone, CheckoutIdempotencyKey, CheckoutRequestHash)
                        VALUES ({Guid.NewGuid()}, {storeA.Id}, {customerA}, {$"RF-DUP-{suffix}"}, {1}, {(int)OrderStatus.Pending}, {(int)FulfillmentStatus.Unfulfilled}, {(int)PaymentStatus.Pending}, {"JOD"}, {10m}, {0m}, {10m}, {now}, {now.AddHours(1)}, {"0791234567"}, {idempotencyKey}, {new string('a', 64)});
                        """));
                Assert.True(dupEx.Number is 2601 or 2627, $"Expected unique index violation 2601/2627, got {dupEx.Number}");
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync([storeA.Id, storeB.Id]);
        }
    }

    [Fact]
    public async Task ResolveCheckoutAsync_DistinguishesExpiredInProgressLease_AndNeverReclaimsLegacyCompletedRow()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Resolve Shop", $"res-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var customerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var staleKey = $"stale-{suffix}";
        var legacyCompletedKey = $"legacy-{suffix}";

        await using (var db = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", false, true);
            var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"res-cat-{suffix}", true, 1);
            var product = Product.Create(productId, store.Id, category.Id, "Resolve Item", 10m, settings, Jod, ProductStatus.Published, now, sku: $"RES-{suffix}");
            var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
            var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, productId, 1);

            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, productId, 10, 0));
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();
        }

        var scopeFactory = CreateScopeFactory();
        try
        {
            // Seed an expired InProgress claim (no Order committed)
            var staleClaim = CheckoutRequest.Claim(Guid.NewGuid(), store.Id, customerId, staleKey, new string('B', 64), now.AddMinutes(-5));
            await using (var db = _fixture.CreateDbContext())
            {
                db.CheckoutRequests.Add(staleClaim);
                await db.SaveChangesAsync();
            }

            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now));
                var resolved = await svc.ResolveCheckoutAsync(store.Id, customerId, staleKey, CancellationToken.None);
                Assert.Equal(CheckoutResolutionStatus.SafeToRetrySameOperation, resolved.Status);
                Assert.Null(resolved.Order);
            }

            // Create a real Order, then simulate a legacy row where Order.CheckoutIdempotencyKey is NULL
            // and CheckoutRequest is Completed + expired -> must NEVER be reclaimed!
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null, "0791234567");
            Guid legacyOrderId;
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now));
                var created = await svc.CheckoutAsync(store.Id, customerId, legacyCompletedKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Created, created.Status);
                legacyOrderId = created.Order!.Id;

                // Clear Order.CheckoutIdempotencyKey to simulate an un-backfilled legacy row, and expire CheckoutRequest
                await db.Orders
                    .Where(o => o.Id == legacyOrderId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(o => o.CheckoutIdempotencyKey, (string?)null)
                        .SetProperty(o => o.CheckoutRequestHash, (string?)null));
                await db.CheckoutRequests
                    .Where(r => r.StoreId == store.Id && r.IdempotencyKey == legacyCompletedKey)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.ExpiresAtUtc, now.AddMinutes(-1)));
            }

            // Even after expiry, CheckoutAsync must NOT reclaim the completed CheckoutRequest!
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now.AddHours(25)));
                var replayed = await svc.CheckoutAsync(store.Id, customerId, legacyCompletedKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Replayed, replayed.Status);
                Assert.Equal(legacyOrderId, replayed.Order!.Id);
                Assert.Equal(1, await db.Orders.CountAsync(o => o.StoreId == store.Id));
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync([store.Id]);
        }
    }

    [Fact]
    public async Task MaintenanceCleanup_DeletesBackfilledCompletedAndExpiredFailed_ButPreservesUnbackfilledLegacyCompleted()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Cleanup Shop", $"cln-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var customerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var durableKey = $"cln-durable-{suffix}";
        var legacyKey = $"cln-legacy-{suffix}";
        var mismatchedHashKey = $"cln-mismatch-{suffix}";
        var failedKey = $"cln-failed-{suffix}";

        await using (var db = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", false, true);
            var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"cln-cat-{suffix}", true, 1);
            var product = Product.Create(productId, store.Id, category.Id, "Cleanup Item", 10m, settings, Jod, ProductStatus.Published, now, sku: $"CLN-{suffix}");
            var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
            var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, productId, 1);

            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, productId, 10, 0));
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();
        }

        var scopeFactory = CreateScopeFactory();
        var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null, "0791234567");

        try
        {
            // 1. Completed + durable Order mapping (eligible for cleanup after expiry)
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now));
                var created = await svc.CheckoutAsync(store.Id, customerId, durableKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Created, created.Status);
            }

            // 2. Legacy Completed + NULL Order.CheckoutIdempotencyKey (MUST be preserved as last proof!)
            Guid legacyOrderId;
            await using (var db = _fixture.CreateDbContext())
            {
                var cart = Cart.Create(Guid.NewGuid(), store.Id, Guid.NewGuid(), now);
                var otherCustomerId = cart.CustomerId;
                var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, productId, 1);
                db.Carts.Add(cart);
                db.CartItems.Add(cartItem);
                await db.SaveChangesAsync();

                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now));
                var created = await svc.CheckoutAsync(store.Id, otherCustomerId, legacyKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Created, created.Status);
                legacyOrderId = created.Order!.Id;

                await db.Orders
                    .Where(o => o.Id == legacyOrderId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(o => o.CheckoutIdempotencyKey, (string?)null)
                        .SetProperty(o => o.CheckoutRequestHash, (string?)null));

                // 2b. Completed with NON-NULL but MISMATCHED Order.CheckoutRequestHash (MUST be preserved!)
                var mismatchCustomerId = Guid.NewGuid();
                var mismatchCart = Cart.Create(Guid.NewGuid(), store.Id, mismatchCustomerId, now);
                var mismatchCartItem = CartItem.Create(Guid.NewGuid(), store.Id, mismatchCart.Id, productId, 1);
                db.Carts.Add(mismatchCart);
                db.CartItems.Add(mismatchCartItem);
                await db.SaveChangesAsync();

                var mismatchCreated = await svc.CheckoutAsync(store.Id, mismatchCustomerId, mismatchedHashKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Created, mismatchCreated.Status);
                await db.Orders
                    .Where(o => o.Id == mismatchCreated.Order!.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.CheckoutRequestHash, new string('F', 64)));

                // 3. Expired Failed non-completed claim (eligible for cleanup)
                var failed = CheckoutRequest.Claim(Guid.NewGuid(), store.Id, customerId, failedKey, new string('C', 64), now);
                failed.MarkFailed(422);
                db.CheckoutRequests.Add(failed);
                await db.SaveChangesAsync();

                // Expire all 3 CheckoutRequest rows
                await db.CheckoutRequests
                    .Where(r => r.StoreId == store.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.ExpiresAtUtc, now.AddMinutes(-1)));
            }

            // Execute real MaintenanceBackgroundService sweep
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddScoped<RetailFlowDbContext>(_ => _fixture.CreateDbContext());
            var sp = services.BuildServiceProvider();
            var worker = new RetailFlow.Api.Hosting.MaintenanceBackgroundService(
                sp.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<RetailFlow.Api.Hosting.MaintenanceBackgroundService>.Instance,
                new FixedTimeProvider(now.AddHours(25)));
            await worker.RunMaintenanceSweepAsync(CancellationToken.None);

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                var remainingKeys = await verifyDb.CheckoutRequests
                    .AsNoTracking()
                    .Where(r => r.StoreId == store.Id)
                    .Select(r => r.IdempotencyKey)
                    .ToListAsync();

                Assert.DoesNotContain(durableKey, remainingKeys);     // Safe to delete — durable identity & hash match Order
                Assert.DoesNotContain(failedKey, remainingKeys);      // Safe to delete — non-completed failed claim
                Assert.Contains(legacyKey, remainingKeys);            // MUST be preserved — NULL durable identity
                Assert.Contains(mismatchedHashKey, remainingKeys);    // MUST be preserved — hash mismatch!
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync([store.Id]);
        }
    }

    [Fact]
    public async Task IdempotencyKey_BinaryCollation_TreatsCaseDifferentKeysAsDistinct_AndReplaysExactMatch()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Case Shop", $"case-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var customerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var upperKey = $"Order-Key-ABC-{suffix}";
        var lowerKey = $"order-key-abc-{suffix}";

        await using (var db = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", false, true);
            var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"case-cat-{suffix}", true, 1);
            var product = Product.Create(productId, store.Id, category.Id, "Case Item", 10m, settings, Jod, ProductStatus.Published, now, sku: $"CAS-{suffix}");
            var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
            var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, productId, 1);

            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, productId, 10, 0));
            db.Carts.Add(cart);
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();
        }

        var scopeFactory = CreateScopeFactory();
        var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null, "0791234567");

        try
        {
            // 1. First request with uppercase key creates Order 1
            Guid order1Id;
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now));
                var r1 = await svc.CheckoutAsync(store.Id, customerId, upperKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Created, r1.Status);
                order1Id = r1.Order!.Id;

                // 2. Exact match replays Order 1
                var r1Replay = await svc.CheckoutAsync(store.Id, customerId, upperKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Replayed, r1Replay.Status);
                Assert.Equal(order1Id, r1Replay.Order!.Id);
            }

            // Re-populate cart for the second, case-distinct key
            await using (var db = _fixture.CreateDbContext())
            {
                var cart = await db.Carts.Include(c => c.Items).SingleAsync(c => c.StoreId == store.Id && c.CustomerId == customerId);
                db.CartItems.Add(CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, productId, 1));
                await db.SaveChangesAsync();
            }

            // 3. Different-casing key MUST be treated as a distinct operation (no collision!)
            Guid order2Id;
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CheckoutService(db, scopeFactory, NullLogger<CheckoutService>.Instance, new FixedTimeProvider(now));
                var r2 = await svc.CheckoutAsync(store.Id, customerId, lowerKey, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Created, r2.Status);
                order2Id = r2.Order!.Id;
                Assert.NotEqual(order1Id, order2Id);

                // Both keys exist independently in SQL Server
                var persistedKeys = await db.Orders
                    .AsNoTracking()
                    .Where(o => o.StoreId == store.Id && o.CustomerId == customerId)
                    .Select(o => o.CheckoutIdempotencyKey)
                    .ToListAsync();
                Assert.Contains(upperKey, persistedKeys);
                Assert.Contains(lowerKey, persistedKeys);
                Assert.Equal(2, persistedKeys.Count);

                var inv = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == store.Id && i.ProductId == productId);
                Assert.Equal(2, inv.Reserved);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync([store.Id]);
        }
    }

    private IServiceScopeFactory CreateScopeFactory()
    {
        var services = new ServiceCollection();
        services.AddScoped<RetailFlowDbContext>(_ => _fixture.CreateDbContext());
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private sealed class FixedTimeProvider(DateTimeOffset fixedUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fixedUtc;
    }
}
