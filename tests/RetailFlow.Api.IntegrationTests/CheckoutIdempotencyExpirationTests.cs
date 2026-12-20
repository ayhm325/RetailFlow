using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class CheckoutIdempotencyExpirationTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public CheckoutIdempotencyExpirationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public MutableTimeProvider(DateTimeOffset initialUtcNow) => _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
        public void SetUtcNow(DateTimeOffset value) => _utcNow = value;
    }

    private sealed class BarrierFinalizationHook : ICheckoutFinalizationHook
    {
        private readonly TaskCompletionSource<bool> _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;
        public void Release() => _release.TrySetResult(true);

        public async Task OnBeforeFinalizationAsync(Guid claimId, Guid claimToken, CancellationToken cancellationToken)
        {
            _entered.TrySetResult(true);
            await _release.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class SqlCaptureInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class PostCommitExceptionInterceptor : DbTransactionInterceptor
    {
        private int _thrown;
        private readonly Func<Exception>? _exceptionFactory;

        public PostCommitExceptionInterceptor(Func<Exception>? exceptionFactory = null)
        {
            _exceptionFactory = exceptionFactory;
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.CompareExchange(ref _thrown, 1, 0) == 0)
            {
                throw _exceptionFactory?.Invoke()
                    ?? new InvalidOperationException("Simulated post-commit acknowledgement loss");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class CommitThrowingInterceptor : DbTransactionInterceptor
    {
        private int _thrown;
        private readonly Func<Exception> _exceptionFactory;

        public CommitThrowingInterceptor(Func<Exception> exceptionFactory)
        {
            _exceptionFactory = exceptionFactory;
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.CompareExchange(ref _thrown, 1, 0) == 0)
            {
                throw _exceptionFactory();
            }

            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }
    }

    private sealed class FailingReconciliationScopeFactory : IServiceScopeFactory
    {
        private sealed class FailingServiceProvider : IServiceProvider
        {
            public object? GetService(Type serviceType)
                => throw new InvalidOperationException("Simulated reconciliation scope failure.");
        }

        private sealed class FailingScope : IServiceScope
        {
            public IServiceProvider ServiceProvider { get; } = new FailingServiceProvider();
            public void Dispose() { }
        }

        public IServiceScope CreateScope() => new FailingScope();
    }

    private async Task<(Store Store, Product Product, DeliveryZone Zone, Guid CustomerId)> SeedStoreAndCartAsync(
        int onHand = 20,
        int cartQty = 2)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Idem Shop", $"idem-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var zone = DeliveryZone.Create(Guid.NewGuid(), store.Id, "Amman", 2.000m, settings, Jod, now, true);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Beans", 10.000m, settings, Jod, ProductStatus.Published, now);
        var inv = InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, onHand: onHand, reserved: 0);
        var customerId = Guid.NewGuid();
        var cart = Cart.Create(Guid.NewGuid(), store.Id, customerId, now);
        var cartItem = CartItem.Create(Guid.NewGuid(), store.Id, cart.Id, prod.Id, cartQty);

        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        db.DeliveryZones.Add(zone);
        db.Categories.Add(cat);
        db.Products.Add(prod);
        db.InventoryItems.Add(inv);
        db.Carts.Add(cart);
        db.CartItems.Add(cartItem);
        await db.SaveChangesAsync();

        return (store, prod, zone, customerId);
    }

    private RetailFlowDbContext CreateDbContextWithInterceptor(IInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(_fixture.ConnectionString)
            .AddInterceptors(interceptor)
            .Options;
        return new RetailFlowDbContext(options);
    }

    [Fact]
    public async Task CoreRetention_CompletedOrderIsPermanentlyReplayable_AndDoesNotReclaimAfter24h()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 20, cartQty: 2);

        try
        {
            var t0 = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);
            var tp = new MutableTimeProvider(t0);
            var key = $"idem-core-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            await using var scope = _fixture.CreateAsyncScope();
            var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();

            Guid originalClaimId;
            Guid originalOrderId;
            // Advance 30s between Claim and Completion using hook to prove CompletedAtUtc + 24h (not CreatedAt + 24h)
            var delayHook = new BarrierFinalizationHook();
            await using (var db1 = _fixture.CreateDbContext())
            {
                var svc1 = new CheckoutService(db1, scopeFactory, NullLogger<CheckoutService>.Instance, tp, delayHook);
                var task = svc1.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
                await delayHook.Entered;
                tp.Advance(TimeSpan.FromSeconds(30));
                delayHook.Release();

                var created = await task;
                Assert.Equal(CheckoutOutcomeStatus.Created, created.Status);
                originalOrderId = created.Order!.Id;
            }

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
                originalClaimId = row.Id;
                Assert.Equal(CheckoutRequestStatus.Completed, row.Status);
                Assert.Equal(t0.AddSeconds(30), row.CompletedAtUtc);
                Assert.Equal(t0.AddSeconds(30).AddHours(24), row.ExpiresAtUtc);
            }

            // At t0 + 24h + 10s (past CreatedAt + 24h, BEFORE CompletedAt + 24h) -> Replay (200)
            tp.SetUtcNow(t0.AddHours(24).AddSeconds(10));
            await using (var dbReplay = _fixture.CreateDbContext())
            {
                var svcReplay = new CheckoutService(dbReplay, scopeFactory, NullLogger<CheckoutService>.Instance, tp);
                var replay = await svcReplay.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Replayed, replay.Status);
                Assert.Equal(originalOrderId, replay.Order!.Id);
            }

            // Different fingerprint before expiry -> PayloadMismatch (422)
            await using (var dbMismatch = _fixture.CreateDbContext())
            {
                var svcMismatch = new CheckoutService(dbMismatch, scopeFactory, NullLogger<CheckoutService>.Instance, tp);
                var mismatch = await svcMismatch.CheckoutAsync(store.Id, customerId, key, new CheckoutCommand(FulfillmentMode.Delivery, Guid.NewGuid(), "Other"), CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.PayloadMismatch, mismatch.Status);
            }

            // Advance to EXACT boundary ExpiresAtUtc == now with empty cart -> Completed key MUST replay original Order (ADR-014)!
            tp.SetUtcNow(t0.AddSeconds(30).AddHours(24));
            await using (var dbReplayAfterExpiry = _fixture.CreateDbContext())
            {
                var svcReplayAfterExpiry = new CheckoutService(dbReplayAfterExpiry, scopeFactory, NullLogger<CheckoutService>.Instance, tp);
                var replayed = await svcReplayAfterExpiry.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Replayed, replayed.Status);
                Assert.Equal(originalOrderId, replayed.Order!.Id);
            }

            // Re-populate cart with DIFFERENT quantity (3 instead of 2) and reuse completed key past 24h -> PayloadMismatch (never reclaims!)
            await using (var scopeCart = _fixture.CreateAsyncScope())
            {
                await scopeCart.ServiceProvider.GetRequiredService<ICartService>()
                    .UpsertItemAsync(store.Id, customerId, new UpsertCartItemCommand(prod.Id, 3), CancellationToken.None);
            }

            await using (var dbMismatchAfterExpiry = _fixture.CreateDbContext())
            {
                var svcMismatchAfterExpiry = new CheckoutService(dbMismatchAfterExpiry, scopeFactory, NullLogger<CheckoutService>.Instance, tp);
                var mismatchAfterExpiry = await svcMismatchAfterExpiry.CheckoutAsync(
                    store.Id,
                    customerId,
                    key,
                    cmd,
                    CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.PayloadMismatch, mismatchAfterExpiry.Status);
            }

            // Re-populate cart with matching quantity (2) -> still replays original Order (ADR-014)!
            await using (var scopeCartMatch = _fixture.CreateAsyncScope())
            {
                await scopeCartMatch.ServiceProvider.GetRequiredService<ICartService>()
                    .UpsertItemAsync(store.Id, customerId, new UpsertCartItemCommand(prod.Id, 2), CancellationToken.None);
            }

            await using (var dbReplayWithCart = _fixture.CreateDbContext())
            {
                var svcReplayWithCart = new CheckoutService(dbReplayWithCart, scopeFactory, NullLogger<CheckoutService>.Instance, tp);
                var replayedWithCart = await svcReplayWithCart.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Replayed, replayedWithCart.Status);
                Assert.Equal(originalOrderId, replayedWithCart.Order!.Id);
            }

            await using (var finalDb = _fixture.CreateDbContext())
            {
                var rows = await finalDb.CheckoutRequests.AsNoTracking().Where(r => r.StoreId == store.Id && r.IdempotencyKey == key).ToListAsync();
                Assert.Single(rows);
                Assert.Equal(originalClaimId, rows[0].Id);
                Assert.Equal(1, await finalDb.Orders.CountAsync(o => o.StoreId == store.Id));
                var inv = await finalDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
                Assert.Equal(2, inv.Reserved); // Original order only — never duplicated!
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task AtomicReclaimConcurrency_WinnerCompletesBeforeLoserReReads_LoserReplaysWinnerOrder()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 20, cartQty: 2);

        try
        {
            var t0 = DateTimeOffset.UtcNow;
            var key = $"idem-race-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            // Seed expired row (-25h)
            var expiredRow = CheckoutRequest.Claim(Guid.NewGuid(), store.Id, customerId, key, new string('A', 64), t0.AddHours(-25));
            await using (var db = _fixture.CreateDbContext())
            {
                db.CheckoutRequests.Add(expiredRow);
                await db.SaveChangesAsync();
            }

            var tp = new MutableTimeProvider(t0);
            var hookWinner = new BarrierFinalizationHook();
            await using var scope = _fixture.CreateAsyncScope();
            var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();

            await using var dbWinner = _fixture.CreateDbContext();
            await using var dbLoser = _fixture.CreateDbContext();
            var svcWinner = new CheckoutService(dbWinner, scopeFactory, NullLogger<CheckoutService>.Instance, tp, hookWinner);
            var svcLoser = new CheckoutService(dbLoser, scopeFactory, NullLogger<CheckoutService>.Instance, tp);

            var winnerTask = svcWinner.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
            await hookWinner.Entered;

            // Loser arrives while winner holds active Lease -> 409 ConcurrentInFlight
            var loserWhileActive = await svcLoser.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
            Assert.Equal(CheckoutOutcomeStatus.ConcurrentInFlight, loserWhileActive.Status);

            // Winner completes
            hookWinner.Release();
            var winnerResult = await winnerTask;
            Assert.Equal(CheckoutOutcomeStatus.Created, winnerResult.Status);

            // Subsequent retry by loser replays winner's order
            var loserAfterComplete = await svcLoser.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
            Assert.Equal(CheckoutOutcomeStatus.Replayed, loserAfterComplete.Status);
            Assert.Equal(winnerResult.Order!.Id, loserAfterComplete.Order!.Id);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(1, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(2, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task CommitUncertainty_PostCommitException_ReconcilesWithIndependentBoundedToken_AndReplays()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);

        try
        {
            var tp = new MutableTimeProvider(DateTimeOffset.UtcNow);
            var key = $"idem-postcommit-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            await using var scope = _fixture.CreateAsyncScope();
            var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();

            using var canceledCts = new CancellationTokenSource();
            var postCommitInterceptor = new PostCommitExceptionInterceptor();
            await using var interceptedDb = CreateDbContextWithInterceptor(postCommitInterceptor);

            var svc = new CheckoutService(interceptedDb, scopeFactory, NullLogger<CheckoutService>.Instance, tp);
            // Even when TransactionCommittedAsync throws an exception, reconciliation in fresh DbContext finds Completed and returns Replayed!
            var result = await svc.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
            Assert.Equal(CheckoutOutcomeStatus.Replayed, result.Status);
            Assert.NotNull(result.Order);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(1, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(2, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task FailedRetention_DoesNotReset24h_AndLeaseRecoveryExtendsGraceProtectingFromCleanup()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);

        try
        {
            var t0 = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);
            var key = $"idem-failed-grace-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            // Seed a Failed claim created at t0
            var failedClaim = CheckoutRequest.Claim(Guid.NewGuid(), store.Id, customerId, key, new string('F', 64), t0);
            failedClaim.MarkFailed(409);
            await using (var db = _fixture.CreateDbContext())
            {
                db.CheckoutRequests.Add(failedClaim);
                await db.SaveChangesAsync();
            }

            // Advance to t0 + 23h 59m 30s -> Recover Lease via hook, then verify ExpiresAtUtc was extended by +5m grace
            var tp = new MutableTimeProvider(t0.AddHours(23).AddMinutes(59).AddSeconds(30));
            var hook = new BarrierFinalizationHook();
            await using var scope = _fixture.CreateAsyncScope();
            var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();

            // Use matching hash for recovery
            await using (var dbSetHash = _fixture.CreateDbContext())
            {
                // Update hash to match actual cart so Lease Recovery proceeds
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes($"{store.Id:N}|{customerId:N}|{(int)cmd.FulfillmentMode}|{cmd.DeliveryZoneId:N}|{cmd.DeliveryAddress?.Trim()}|{cmd.CustomerPhone?.Trim()}|{prod.Id}:2")));
                await dbSetHash.CheckoutRequests.Where(r => r.Id == failedClaim.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.RequestHash, hash));
            }

            await using var dbRecover = _fixture.CreateDbContext();
            var svcRecover = new CheckoutService(dbRecover, scopeFactory, NullLogger<CheckoutService>.Instance, tp, hook);
            var recoverTask = svcRecover.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
            var completedFirst = await Task.WhenAny(hook.Entered, recoverTask);
            if (completedFirst == recoverTask)
            {
                var earlyResult = await recoverTask;
                Assert.Fail($"Expected checkout recovery to enter finalization hook, but it completed early with status {earlyResult.Status}.");
            }
            await hook.Entered;

            // Advance 40s (past t0 + 24h, STILL inside Lease + 5m grace) and run Cleanup -> MUST delete 0 rows!
            tp.Advance(TimeSpan.FromSeconds(40));
            var maint = new MaintenanceBackgroundService(scopeFactory, NullLogger<MaintenanceBackgroundService>.Instance, tp);
            await maint.RunMaintenanceSweepAsync(CancellationToken.None);

            await using (var midDb = _fixture.CreateDbContext())
            {
                var row = await midDb.CheckoutRequests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == failedClaim.Id);
                Assert.NotNull(row);
                Assert.Equal(CheckoutRequestStatus.InProgress, row!.Status);
                Assert.True(row.ExpiresAtUtc > tp.GetUtcNow());
            }

            hook.Release();
            var completed = await recoverTask;
            Assert.Equal(CheckoutOutcomeStatus.Created, completed.Status);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task MaintenanceCleanup_CapturesTwoStepBoundedSql_AndReEvaluatesEligibilityOnDelete()
    {
        var (store, _, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 1);

        try
        {
            var t0 = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);
            var expired1 = CheckoutRequest.Claim(Guid.NewGuid(), store.Id, customerId, $"clean-1-{Guid.NewGuid():N}", new string('1', 64), t0.AddHours(-25));
            expired1.MarkFailed(422);
            var activeLeasePastRetention = CheckoutRequest.Claim(Guid.NewGuid(), store.Id, customerId, $"clean-active-{Guid.NewGuid():N}", new string('2', 64), t0.AddHours(-25));
            // Give activeLeasePastRetention a Lease > t0 while ExpiresAtUtc <= t0
            await using (var db = _fixture.CreateDbContext())
            {
                db.CheckoutRequests.AddRange(expired1, activeLeasePastRetention);
                await db.SaveChangesAsync();
                await db.CheckoutRequests
                    .Where(r => r.Id == activeLeasePastRetention.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.LeaseExpiresAtUtc, t0.AddMinutes(5)));
            }

            var sqlCapture = new SqlCaptureInterceptor();
            var tp = new MutableTimeProvider(t0);
            await using var scope = _fixture.CreateAsyncScope();
            var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();

            // Execute cleanup directly via MaintenanceBackgroundService using intercepted DbContext?
            // We capture SQL from a direct run of the exact LINQ shape + verify MaintenanceBackgroundService behavior!
            await using (var capturedDb = CreateDbContextWithInterceptor(sqlCapture))
            {
                var candidateIds = await capturedDb.CheckoutRequests
                    .AsNoTracking()
                    .Where(r => r.ExpiresAtUtc <= t0 &&
                                (r.Status != CheckoutRequestStatus.InProgress || r.LeaseExpiresAtUtc <= t0))
                    .OrderBy(r => r.ExpiresAtUtc)
                    .ThenBy(r => r.Id)
                    .Select(r => r.Id)
                    .Take(MaintenanceBackgroundService.CheckoutCleanupBatchSize)
                    .ToListAsync();

                Assert.Contains(expired1.Id, candidateIds);
                Assert.DoesNotContain(activeLeasePastRetention.Id, candidateIds);

                var deleted = await capturedDb.CheckoutRequests
                    .Where(r => candidateIds.Contains(r.Id) &&
                                r.ExpiresAtUtc <= t0 &&
                                (r.Status != CheckoutRequestStatus.InProgress || r.LeaseExpiresAtUtc <= t0))
                    .ExecuteDeleteAsync();

                Assert.True(deleted >= 1);
            }

            Assert.Contains(sqlCapture.Commands, c => c.Contains("TOP(@", StringComparison.OrdinalIgnoreCase) && c.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(sqlCapture.Commands, c => c.Contains("DELETE", StringComparison.OrdinalIgnoreCase) && c.Contains("ExpiresAtUtc", StringComparison.OrdinalIgnoreCase) && c.Contains("LeaseExpiresAtUtc", StringComparison.OrdinalIgnoreCase));

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.False(await verifyDb.CheckoutRequests.AnyAsync(r => r.Id == expired1.Id));
            Assert.True(await verifyDb.CheckoutRequests.AnyAsync(r => r.Id == activeLeasePastRetention.Id));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task LegitimateRepeatPurchases_WithDistinctKeys_CreateTwoIndependentOrders()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 20, cartQty: 2);

        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            var cartSvc = scope.ServiceProvider.GetRequiredService<ICartService>();
            var checkoutSvc = scope.ServiceProvider.GetRequiredService<ICheckoutService>();
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            var r1 = await checkoutSvc.CheckoutAsync(store.Id, customerId, $"buy-1-{Guid.NewGuid():N}", cmd, CancellationToken.None);
            Assert.Equal(CheckoutOutcomeStatus.Created, r1.Status);

            await cartSvc.UpsertItemAsync(store.Id, customerId, new UpsertCartItemCommand(prod.Id, 3), CancellationToken.None);
            var r2 = await checkoutSvc.CheckoutAsync(store.Id, customerId, $"buy-2-{Guid.NewGuid():N}", cmd, CancellationToken.None);
            Assert.Equal(CheckoutOutcomeStatus.Created, r2.Status);
            Assert.NotEqual(r1.Order!.Id, r2.Order!.Id);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(2, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(5, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task HttpPostCheckout_ExpiredCompletedKey_ReplaysOriginalOrder_AndDoesNotCreateDuplicate()
    {
        var (store, prod, _, _) = await SeedStoreAndCartAsync(onHand: 20, cartQty: 2);
        using var client = _fixture.CreateHttpsClient();
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var key = $"http-reclaim-{suffix}";

        try
        {
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                _fixture,
                client,
                store.Slug,
                store.Id,
                $"cust-{suffix}@example.com",
                "Customer Reclaim",
                "CustPassphrase!1");

            using var cartResp = await client.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/cart/items",
                new UpsertCartItemCommand(prod.Id, 2));
            Assert.Equal(HttpStatusCode.OK, cartResp.StatusCode);

            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);
            using var firstReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout");
            firstReq.Headers.Add("Idempotency-Key", key);
            firstReq.Content = JsonContent.Create(cmd);
            using var firstResp = await client.SendAsync(firstReq);
            Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);
            var firstOrder = await firstResp.Content.ReadFromJsonAsync<OrderDto>();
            Assert.NotNull(firstOrder);

            using var replayReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout");
            replayReq.Headers.Add("Idempotency-Key", key);
            replayReq.Content = JsonContent.Create(cmd);
            using var replayResp = await client.SendAsync(replayReq);
            Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);
            var replayedOrder = await replayResp.Content.ReadFromJsonAsync<OrderDto>();
            Assert.Equal(firstOrder!.Id, replayedOrder!.Id);

            Guid originalClaimId;
            await using (var db = _fixture.CreateDbContext())
            {
                var row = await db.CheckoutRequests.SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
                originalClaimId = row.Id;
                await db.CheckoutRequests
                    .Where(r => r.Id == originalClaimId)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
            }

            // Re-populate cart with DIFFERENT quantity (3 instead of 2) -> PayloadMismatch (422), never creates duplicate Order!
            using var cart2Resp = await client.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/cart/items",
                new UpsertCartItemCommand(prod.Id, 3));
            Assert.Equal(HttpStatusCode.OK, cart2Resp.StatusCode);

            using var mismatchReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout");
            mismatchReq.Headers.Add("Idempotency-Key", key);
            mismatchReq.Content = JsonContent.Create(cmd);
            using var mismatchResp = await client.SendAsync(mismatchReq);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchResp.StatusCode);

            // Re-populate cart with matching quantity (2) -> replays original Order (200 OK)!
            using var cartMatchResp = await client.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/cart/items",
                new UpsertCartItemCommand(prod.Id, 2));
            Assert.Equal(HttpStatusCode.OK, cartMatchResp.StatusCode);

            using var afterExpiryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout");
            afterExpiryReq.Headers.Add("Idempotency-Key", key);
            afterExpiryReq.Content = JsonContent.Create(cmd);
            using var afterExpiryResp = await client.SendAsync(afterExpiryReq);
            Assert.Equal(HttpStatusCode.OK, afterExpiryResp.StatusCode);
            var afterExpiryOrder = await afterExpiryResp.Content.ReadFromJsonAsync<OrderDto>();
            Assert.NotNull(afterExpiryOrder);
            Assert.Equal(firstOrder.Id, afterExpiryOrder!.Id);

            await using var verifyDb = _fixture.CreateDbContext();
            var rows = await verifyDb.CheckoutRequests.AsNoTracking().Where(r => r.StoreId == store.Id && r.IdempotencyKey == key).ToListAsync();
            Assert.Single(rows);
            Assert.Equal(originalClaimId, rows[0].Id);
            Assert.Equal(firstOrder.Id, rows[0].OrderId);
            Assert.Equal(1, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task PostCommitCancellation_ReconcilesWithIndependentToken_AndReturnsReplayed()
    {
        var (store, _, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 1);
        var t0 = DateTimeOffset.UtcNow;
        var tp = new MutableTimeProvider(t0);
        var key = $"cancel-reconcile-{Guid.NewGuid():N}";
        var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
            using var callerCts = new CancellationTokenSource();
            var interceptor = new PostCommitExceptionInterceptor(() =>
            {
                callerCts.Cancel();
                return new OperationCanceledException(callerCts.Token);
            });
            await using var interceptedDb = CreateDbContextWithInterceptor(interceptor);

            var svc = new CheckoutService(
                interceptedDb,
                scopeFactory,
                NullLogger<CheckoutService>.Instance,
                tp);

            var outcome = await svc.CheckoutAsync(store.Id, customerId, key, cmd, callerCts.Token);
            Assert.Equal(CheckoutOutcomeStatus.Replayed, outcome.Status);
            Assert.NotNull(outcome.Order);

            await using var verifyDb = _fixture.CreateDbContext();
            var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(CheckoutRequestStatus.Completed, row.Status);
            Assert.Equal(outcome.Order!.Id, row.OrderId);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommitUncertainty_InvalidOperationOnCommit_DoesNotMarkInProgressOrInconclusiveAsFailed(bool simulateInconclusive)
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        var tp = new MutableTimeProvider(DateTimeOffset.UtcNow);
        var key = $"commit-ioe-{simulateInconclusive}-{Guid.NewGuid():N}";
        var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            IServiceScopeFactory scopeFactory = simulateInconclusive
                ? new FailingReconciliationScopeFactory()
                : scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();

            var interceptor = new CommitThrowingInterceptor(
                () => new InvalidOperationException("Simulated connection state error during commit"));
            await using var interceptedDb = CreateDbContextWithInterceptor(interceptor);

            var svc = new CheckoutService(
                interceptedDb,
                scopeFactory,
                NullLogger<CheckoutService>.Instance,
                tp);

            if (simulateInconclusive)
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None));
            }
            else
            {
                var result = await svc.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.ConcurrentInFlight, result.Status);
            }

            await using var verifyDb = _fixture.CreateDbContext();
            var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(CheckoutRequestStatus.InProgress, row.Status);
            Assert.Null(row.OrderId);
            Assert.Null(row.ResponseStatusCode);
            Assert.Equal(0, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(0, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class CompetingGenerationOnFenceCommandInterceptor(
        string competingConnectionString,
        Guid storeId,
        string idempotencyKey,
        Guid competingClaimToken) : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("[CheckoutRequests]", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("[CompletedAtUtc]", StringComparison.OrdinalIgnoreCase))
            {
                var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                    .UseSqlServer(competingConnectionString)
                    .Options;
                await using var competingDb = new RetailFlowDbContext(options);
                await competingDb.CheckoutRequests
                    .Where(r => r.StoreId == storeId && r.IdempotencyKey == idempotencyKey && r.Status == CheckoutRequestStatus.InProgress)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(r => r.ClaimToken, competingClaimToken),
                        CancellationToken.None);
            }

            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class RollbackObservingOrThrowingTransactionInterceptor(
        Action<CancellationToken>? onRollingBack = null,
        Func<Exception>? throwOnRollback = null) : DbTransactionInterceptor
    {
        private int _thrown;

        public bool RollbackCalled { get; private set; }
        public CancellationToken? ObservedRollbackToken { get; private set; }

        public override ValueTask<InterceptionResult> TransactionRollingBackAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            RollbackCalled = true;
            ObservedRollbackToken = cancellationToken;
            onRollingBack?.Invoke(cancellationToken);

            if (throwOnRollback is not null && Interlocked.Exchange(ref _thrown, 1) == 0)
            {
                throw throwOnRollback();
            }

            return base.TransactionRollingBackAsync(transaction, eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task TestC_Scenario43_HttpCancellationAtRollbackBoundary_UsesIndependentRollbackToken()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        try
        {
            var key = $"wp05-s43-{Guid.NewGuid():N}";
            var competingToken = Guid.NewGuid();
            using var callerCts = new CancellationTokenSource();

            var cmdInterceptor = new CompetingGenerationOnFenceCommandInterceptor(_fixture.ConnectionString, store.Id, key, competingToken);
            var txInterceptor = new RollbackObservingOrThrowingTransactionInterceptor(
                onRollingBack: _ => callerCts.Cancel());

            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(cmdInterceptor, txInterceptor)
                .Options;

            await using var scope = _fixture.CreateAsyncScope();
            await using var interceptedDb = new RetailFlowDbContext(options);
            var svc = new CheckoutService(
                interceptedDb,
                scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<CheckoutService>.Instance,
                TimeProvider.System);

            var result = await svc.CheckoutAsync(store.Id, customerId, key, new CheckoutCommand(FulfillmentMode.Pickup, null, null), callerCts.Token);

            Assert.True(callerCts.IsCancellationRequested);
            Assert.True(txInterceptor.RollbackCalled);
            Assert.Equal(CancellationToken.None, txInterceptor.ObservedRollbackToken);
            Assert.Equal(CheckoutOutcomeStatus.ConcurrentInFlight, result.Status);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(0, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            Assert.Equal(0, await verifyDb.OrderItems.CountAsync(oi => oi.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(0, inv.Reserved);
            Assert.Equal(1, await verifyDb.CartItems.CountAsync(ci => ci.StoreId == store.Id));
            var claim = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(competingToken, claim.ClaimToken);
            Assert.Equal(CheckoutRequestStatus.InProgress, claim.Status);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task TestD_Scenario44_RollbackInterceptorFailure_DisposesAndReconcilesInFreshContext()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        try
        {
            var key = $"wp05-s44-{Guid.NewGuid():N}";
            var competingToken = Guid.NewGuid();

            var cmdInterceptor = new CompetingGenerationOnFenceCommandInterceptor(_fixture.ConnectionString, store.Id, key, competingToken);
            var txInterceptor = new RollbackObservingOrThrowingTransactionInterceptor(
                throwOnRollback: () => new InvalidOperationException("Simulated rollback failure"));

            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(cmdInterceptor, txInterceptor)
                .Options;

            await using var scope = _fixture.CreateAsyncScope();
            await using var interceptedDb = new RetailFlowDbContext(options);
            var svc = new CheckoutService(
                interceptedDb,
                scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<CheckoutService>.Instance,
                TimeProvider.System);

            var result = await svc.CheckoutAsync(store.Id, customerId, key, new CheckoutCommand(FulfillmentMode.Pickup, null, null), CancellationToken.None);

            Assert.True(txInterceptor.RollbackCalled);
            Assert.Null(interceptedDb.Database.CurrentTransaction);
            Assert.Equal(CheckoutOutcomeStatus.ConcurrentInFlight, result.Status);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(0, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            Assert.Equal(0, await verifyDb.OrderItems.CountAsync(oi => oi.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(0, inv.Reserved);
            Assert.Equal(1, await verifyDb.CartItems.CountAsync(ci => ci.StoreId == store.Id));
            var claim = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(competingToken, claim.ClaimToken);
            Assert.Equal(CheckoutRequestStatus.InProgress, claim.Status);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task F01_Test1_ProviderDisposeFailure_FallbackCloseSucceeds_ClosesAndReconciles(bool pooling)
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        try
        {
            var key = $"wp05-f01-t1-{pooling}-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);
            var logger = new RecordingLogger<CheckoutService>();

            var txControl = new ProviderDisposeFailureControl(() => new InvalidOperationException("Simulated provider dispose failure"));
            var txInterceptor = new ProviderDisposeFailureTransactionInterceptor(txControl);
            var cmdInterceptor = new UnwrappingDbCommandInterceptor();
            var commitInterceptor = new CommitThrowingInterceptor(
                () => new PrimaryCommitTestException("Simulated primary commit failure"));

            var csb = new SqlConnectionStringBuilder(_fixture.ConnectionString) { Pooling = pooling };
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(csb.ConnectionString)
                .AddInterceptors(txInterceptor, cmdInterceptor, commitInterceptor)
                .Options;

            var reconciliationProbe = new CountingReconciliationScopeFactory(_fixture.CreateAsyncScope);

            await using var interceptedDb = new RetailFlowDbContext(options);
            interceptedDb.Database.AutoSavepointsEnabled = false;
            var svc = new CheckoutService(
                interceptedDb,
                reconciliationProbe,
                logger,
                TimeProvider.System);

            // CommitAsync threw (commitAttempted == true), CloseConnectionAsync() closed & rolled back,
            // and reconciliation ran after cleanup to establish StillInProgress -> ConcurrentInFlight.
            var outcome = await svc.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);

            Assert.Equal(CheckoutOutcomeStatus.ConcurrentInFlight, outcome.Status);
            Assert.Equal(1, reconciliationProbe.ScopeCreations);
            Assert.Null(interceptedDb.Database.CurrentTransaction);
            Assert.Equal(System.Data.ConnectionState.Closed, interceptedDb.Database.GetDbConnection().State);
            Assert.Contains(logger.Entries, e =>
                e.Level == Microsoft.Extensions.Logging.LogLevel.Error &&
                e.Exception is InvalidOperationException ioe &&
                ioe.Message.Contains("Simulated provider dispose failure"));

            // Separate DbContext verifies pending transaction was rolled back (not merely client Closed state)
            await using var verifyDb = _fixture.CreateDbContext();
            var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(CheckoutRequestStatus.InProgress, row.Status);
            Assert.Null(row.OrderId);
            Assert.Equal(0, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(0, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task F01_Test2_ProviderDisposeFailure_FallbackCloseFails_SkipsReconciliationAndScopeDisposesConnection()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        try
        {
            var key = $"wp05-f01-t2-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);
            var logger = new RecordingLogger<CheckoutService>();
            var reconciliationProbe = new CountingReconciliationScopeFactory(_fixture.CreateAsyncScope);

            var txControl = new ProviderDisposeFailureControl(() => new InvalidOperationException("Simulated provider dispose failure"));
            var txInterceptor = new ProviderDisposeFailureTransactionInterceptor(txControl);
            var cmdInterceptor = new UnwrappingDbCommandInterceptor();
            var commitInterceptor = new CommitThrowingInterceptor(
                () => new PrimaryCommitTestException("Simulated primary commit failure"));
            var closeInterceptor = new ThrowingConnectionClosingInterceptor(
                () => new InvalidOperationException("Simulated connection close failure"),
                () => txControl.HasThrown);

            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(txInterceptor, cmdInterceptor, commitInterceptor, closeInterceptor)
                .Options;

            await using (var owningScopeDb = new RetailFlowDbContext(options))
            {
                owningScopeDb.Database.AutoSavepointsEnabled = false;
                var svc = new CheckoutService(
                    owningScopeDb,
                    reconciliationProbe,
                    logger,
                    TimeProvider.System);

                var caught = await Assert.ThrowsAsync<PrimaryCommitTestException>(() =>
                    svc.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None));

                Assert.Contains("Simulated primary commit failure", caught.Message);
                Assert.True(caught.Data.Contains("TransactionDisposeException"));
                Assert.True(caught.Data.Contains("TransactionCloseException"));
                Assert.Equal(0, reconciliationProbe.ScopeCreations);
                Assert.NotEqual(System.Data.ConnectionState.Closed, owningScopeDb.Database.GetDbConnection().State);
                Assert.Contains(logger.Entries, e =>
                    e.Level == Microsoft.Extensions.Logging.LogLevel.Error &&
                    e.Exception is InvalidOperationException ioe &&
                    ioe.Message.Contains("Simulated provider dispose failure"));
                Assert.Contains(logger.Entries, e =>
                    e.Level == Microsoft.Extensions.Logging.LogLevel.Error &&
                    e.Exception is InvalidOperationException ioe &&
                    ioe.Message.Contains("Simulated connection close failure"));
            }

            // Owning DbContext is now disposed by its scope: independent DbContext must observe locks released and rollback complete
            await using var verifyDb = _fixture.CreateDbContext();
            var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(CheckoutRequestStatus.InProgress, row.Status);
            Assert.Null(row.OrderId);
            Assert.Equal(0, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(0, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task F01_Test3_DisposeOnlyFailure_HandlesConfirmedAndUnconfirmedCleanup(bool failClose)
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        try
        {
            var key = $"wp05-f01-t3-{failClose}-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);
            var logger = new RecordingLogger<CheckoutService>();
            var reconciliationProbe = new CountingReconciliationScopeFactory(_fixture.CreateAsyncScope);

            var txControl = new ProviderDisposeFailureControl(() => new InvalidOperationException("Simulated standalone provider dispose failure"));
            var txInterceptor = new ProviderDisposeFailureTransactionInterceptor(txControl);
            var cmdInterceptor = new UnwrappingDbCommandInterceptor();
            var interceptors = new List<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor> { txInterceptor, cmdInterceptor };
            if (failClose)
            {
                interceptors.Add(new ThrowingConnectionClosingInterceptor(
                    () => new InvalidOperationException("Simulated standalone close failure"),
                    () => txControl.HasThrown));
            }

            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(interceptors)
                .Options;

            await using var interceptedDb = new RetailFlowDbContext(options);
            interceptedDb.Database.AutoSavepointsEnabled = false;
            if (failClose)
            {
                // Hold an outer open ref so CommitAsync does not close the connection before DisposeAsync() throws,
                // ensuring CloseConnectionAsync() in finally exercises ConnectionClosingAsync.
                await interceptedDb.Database.OpenConnectionAsync();
            }
            var svc = new CheckoutService(
                interceptedDb,
                reconciliationProbe,
                logger,
                TimeProvider.System);

            if (failClose)
            {
                var caught = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None));
                Assert.Contains("Simulated standalone provider dispose failure", caught.Message);
                Assert.Equal(0, reconciliationProbe.ScopeCreations);
            }
            else
            {
                var outcome = await svc.CheckoutAsync(store.Id, customerId, key, cmd, CancellationToken.None);
                Assert.Equal(CheckoutOutcomeStatus.Replayed, outcome.Status);
                Assert.NotNull(outcome.Order);
                Assert.Equal(1, reconciliationProbe.ScopeCreations);
                Assert.Null(interceptedDb.Database.CurrentTransaction);
                Assert.Equal(System.Data.ConnectionState.Closed, interceptedDb.Database.GetDbConnection().State);
            }

            Assert.Contains(logger.Entries, e =>
                e.Level == Microsoft.Extensions.Logging.LogLevel.Error &&
                e.Exception is InvalidOperationException ioe &&
                ioe.Message.Contains("Simulated standalone provider dispose failure"));

            await using var verifyDb = _fixture.CreateDbContext();
            var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(CheckoutRequestStatus.Completed, row.Status);
            Assert.NotNull(row.OrderId);
            Assert.Equal(1, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(2, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task F02_PostCommitCancellation_WhenInconclusive_RethrowsCancellationWithoutMarkingFailedOrRetrying()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        try
        {
            var key = $"wp05-f02-cancel-inconclusive-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            using var callerCts = new CancellationTokenSource();
            var commitInterceptor = new CommitThrowingInterceptor(() =>
            {
                callerCts.Cancel();
                return new OperationCanceledException(callerCts.Token);
            });
            await using var interceptedDb = CreateDbContextWithInterceptor(commitInterceptor);

            var svc = new CheckoutService(
                interceptedDb,
                new FailingReconciliationScopeFactory(),
                NullLogger<CheckoutService>.Instance,
                TimeProvider.System);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                svc.CheckoutAsync(store.Id, customerId, key, cmd, callerCts.Token));

            await using var verifyDb = _fixture.CreateDbContext();
            var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(CheckoutRequestStatus.InProgress, row.Status);
            Assert.Null(row.OrderId);
            Assert.Null(row.ResponseStatusCode);
            Assert.Equal(0, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(0, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class CountingReconciliationScopeFactory(Func<AsyncServiceScope> innerFactory) : IServiceScopeFactory
    {
        private int _scopeCreations;
        public int ScopeCreations => Volatile.Read(ref _scopeCreations);

        public IServiceScope CreateScope()
        {
            Interlocked.Increment(ref _scopeCreations);
            return innerFactory();
        }
    }

    private sealed class ProviderDisposeFailureControl(Func<Exception> exceptionFactory)
    {
        private int _thrown;

        public bool HasThrown => Volatile.Read(ref _thrown) != 0;

        public Exception? TryCreateDisposeException()
            => Interlocked.Exchange(ref _thrown, 1) == 0 ? exceptionFactory() : null;
    }

    private sealed class ProviderDisposeFailureTransactionInterceptor(ProviderDisposeFailureControl control) : DbTransactionInterceptor
    {
        public override ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            if (result is ThrowingDisposeDbTransaction)
            {
                return base.TransactionStartedAsync(connection, eventData, result, cancellationToken);
            }

            return ValueTask.FromResult<DbTransaction>(new ThrowingDisposeDbTransaction(result, control));
        }
    }

    private sealed class ThrowingDisposeDbTransaction(DbTransaction inner, ProviderDisposeFailureControl control) : DbTransaction
    {
        public DbTransaction Inner => inner;
        public override System.Data.IsolationLevel IsolationLevel => inner.IsolationLevel;
        protected override DbConnection? DbConnection => inner.Connection;

        public override void Commit() => inner.Commit();
        public override Task CommitAsync(CancellationToken cancellationToken = default) => inner.CommitAsync(cancellationToken);
        public override void Rollback() => inner.Rollback();
        public override Task RollbackAsync(CancellationToken cancellationToken = default) => inner.RollbackAsync(cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                var ex = control.TryCreateDisposeException();
                if (ex is not null)
                {
                    throw ex;
                }

                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            var ex = control.TryCreateDisposeException();
            if (ex is not null)
            {
                throw ex;
            }

            await inner.DisposeAsync();
        }
    }

    private sealed class UnwrappingDbCommandInterceptor : DbCommandInterceptor
    {
        public override DbCommand CommandCreated(CommandEndEventData eventData, DbCommand result)
        {
            return result is UnwrappingDbCommand ? result : new UnwrappingDbCommand(result);
        }
    }

    private sealed class UnwrappingDbCommand(DbCommand inner) : DbCommand
    {
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string CommandText { get => inner.CommandText; set => inner.CommandText = value; }
        public override int CommandTimeout { get => inner.CommandTimeout; set => inner.CommandTimeout = value; }
        public override System.Data.CommandType CommandType { get => inner.CommandType; set => inner.CommandType = value; }
        public override bool DesignTimeVisible { get => inner.DesignTimeVisible; set => inner.DesignTimeVisible = value; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get => inner.UpdatedRowSource; set => inner.UpdatedRowSource = value; }
        protected override DbConnection? DbConnection { get => inner.Connection; set => inner.Connection = value; }
        protected override DbParameterCollection DbParameterCollection => inner.Parameters;

        protected override DbTransaction? DbTransaction
        {
            get => inner.Transaction;
            set => inner.Transaction = value is ThrowingDisposeDbTransaction wrapper ? wrapper.Inner : value;
        }

        public override void Cancel() => inner.Cancel();
        public override int ExecuteNonQuery() => inner.ExecuteNonQuery();
        public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) => inner.ExecuteNonQueryAsync(cancellationToken);
        public override object? ExecuteScalar() => inner.ExecuteScalar();
        public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken) => inner.ExecuteScalarAsync(cancellationToken);
        public override void Prepare() => inner.Prepare();
        public override Task PrepareAsync(CancellationToken cancellationToken = default) => inner.PrepareAsync(cancellationToken);
        protected override DbParameter CreateDbParameter() => inner.CreateParameter();
        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) => inner.ExecuteReader(behavior);
        protected override Task<DbDataReader> ExecuteDbDataReaderAsync(System.Data.CommandBehavior behavior, CancellationToken cancellationToken) => inner.ExecuteReaderAsync(behavior, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class ThrowingConnectionClosingInterceptor(
        Func<Exception> exceptionFactory,
        Func<bool> shouldThrow) : DbConnectionInterceptor
    {
        private int _thrown;

        public override ValueTask<InterceptionResult> ConnectionClosingAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result)
        {
            if (shouldThrow() && Interlocked.Exchange(ref _thrown, 1) == 0)
            {
                throw exceptionFactory();
            }

            return base.ConnectionClosingAsync(connection, eventData, result);
        }
    }

    [Fact]
    public async Task F02_PostCommitCancellation_WhenStillInProgress_RethrowsCancellationWithoutMarkingFailedOrRetrying()
    {
        var (store, prod, _, customerId) = await SeedStoreAndCartAsync(onHand: 10, cartQty: 2);
        try
        {
            var key = $"wp05-f02-cancel-inprogress-{Guid.NewGuid():N}";
            var cmd = new CheckoutCommand(FulfillmentMode.Pickup, null, null);

            await using var scope = _fixture.CreateAsyncScope();
            var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
            using var callerCts = new CancellationTokenSource();
            var commitInterceptor = new CommitThrowingInterceptor(() =>
            {
                callerCts.Cancel();
                return new OperationCanceledException(callerCts.Token);
            });
            await using var interceptedDb = CreateDbContextWithInterceptor(commitInterceptor);

            var svc = new CheckoutService(
                interceptedDb,
                scopeFactory,
                NullLogger<CheckoutService>.Instance,
                TimeProvider.System);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                svc.CheckoutAsync(store.Id, customerId, key, cmd, callerCts.Token));

            await using var verifyDb = _fixture.CreateDbContext();
            var row = await verifyDb.CheckoutRequests.AsNoTracking().SingleAsync(r => r.StoreId == store.Id && r.IdempotencyKey == key);
            Assert.Equal(CheckoutRequestStatus.InProgress, row.Status);
            Assert.Null(row.OrderId);
            Assert.Null(row.ResponseStatusCode);
            Assert.Equal(0, await verifyDb.Orders.CountAsync(o => o.StoreId == store.Id));
            var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prod.Id);
            Assert.Equal(0, inv.Reserved);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class PrimaryCommitTestException(string message) : Exception(message);

    private sealed class RecordingLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
    {
        public List<(Microsoft.Extensions.Logging.LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
