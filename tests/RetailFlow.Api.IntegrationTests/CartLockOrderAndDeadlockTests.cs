using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class CartLockOrderAndDeadlockTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public CartLockOrderAndDeadlockTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private sealed class DmlOrderRecordingInterceptor : DbCommandInterceptor
    {
        public List<string> DmlStatements { get; } = new();

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            RecordIfCartDml(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            RecordIfCartDml(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            RecordIfCartDml(command.CommandText);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            RecordIfCartDml(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void RecordIfCartDml(string sql)
        {
            if (string.IsNullOrWhiteSpace(sql))
            {
                return;
            }

            if (sql.Contains("INSERT INTO [Carts]", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("UPDATE [Carts]", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("INSERT INTO [CartItems]", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("UPDATE [CartItems]", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("DELETE FROM [CartItems]", StringComparison.OrdinalIgnoreCase))
            {
                DmlStatements.Add(sql);
            }
        }
    }

    private sealed class FailReadbackAfterCommitInterceptor : DbCommandInterceptor
    {
        private int _mutationExecuted;
        private int _readbackFailed;
        private int _cartUpdateCount;
        private int _cartItemUpdateCount;

        public int CartUpdateCount => Volatile.Read(ref _cartUpdateCount);
        public int CartItemUpdateCount => Volatile.Read(ref _cartItemUpdateCount);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE [Carts]", StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Increment(ref _cartUpdateCount);
                Interlocked.Exchange(ref _mutationExecuted, 1);
            }

            if (command.CommandText.Contains("UPDATE [CartItems]", StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Increment(ref _cartItemUpdateCount);
                Interlocked.Exchange(ref _mutationExecuted, 1);
            }

            if (Volatile.Read(ref _mutationExecuted) == 1 &&
                !command.CommandText.Contains("UPDATE [", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("FROM [Carts]", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.CompareExchange(ref _readbackFailed, 1, 0) == 0)
            {
                throw new DbUpdateConcurrencyException("Simulated post-commit readback failure.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class RealDeadlockTriggerInterceptor : DbCommandInterceptor
    {
        private readonly string _connectionString;
        private readonly Guid _cartId;
        private readonly int _deadlocksToTrigger;
        private readonly ConcurrentBag<Task> _backgroundTasks = new();
        private int _triggeredCount;

        public RealDeadlockTriggerInterceptor(string connectionString, Guid cartId, int deadlocksToTrigger)
        {
            _connectionString = connectionString;
            _cartId = cartId;
            _deadlocksToTrigger = deadlocksToTrigger;
        }

        public async Task WaitForBackgroundTasksAsync()
        {
            await Task.WhenAll(_backgroundTasks);
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("LEFT JOIN [CartItems]", StringComparison.OrdinalIgnoreCase))
            {
                var current = Interlocked.Increment(ref _triggeredCount);
                if (current <= _deadlocksToTrigger)
                {
                    var lockerConn = new SqlConnection(_connectionString);
                    await lockerConn.OpenAsync(cancellationToken);
                    var tx = (SqlTransaction)await lockerConn.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

                    // 1. Ensure the background blocker wins deadlock selection so CartService receives SQL 1205.
                    await using (var lockItemsCmd = lockerConn.CreateCommand())
                    {
                        lockItemsCmd.Transaction = tx;
                        lockItemsCmd.CommandText =
                            "SET DEADLOCK_PRIORITY HIGH; UPDATE [CartItems] SET [Quantity] = [Quantity] WHERE [CartId] = @cartId;";
                        lockItemsCmd.Parameters.AddWithValue("@cartId", _cartId);
                        await lockItemsCmd.ExecuteNonQueryAsync(cancellationToken);
                    }

                    // 2. Once this SELECT blocks waiting for S on CartItems (holding S on Carts),
                    //    request X on Carts on the background connection to create a deterministic AB-BA deadlock (1205).
                    var blockerTask = Task.Run(async () =>
                    {
                        try
                        {
                            var sw = Stopwatch.StartNew();
                            while (sw.ElapsedMilliseconds < 2000)
                            {
                                await using var checkConn = new SqlConnection(_connectionString);
                                await checkConn.OpenAsync(CancellationToken.None);
                                await using var checkCmd = checkConn.CreateCommand();
                                checkCmd.CommandText =
                                    "SELECT COUNT(*) FROM sys.dm_exec_requests WHERE command = 'SELECT' AND wait_type LIKE 'LCK_M_%' AND database_id = DB_ID();";
                                var waiting = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(CancellationToken.None));
                                if (waiting > 0)
                                {
                                    break;
                                }

                                await Task.Delay(5, CancellationToken.None);
                            }

                            await using var lockCartCmd = lockerConn.CreateCommand();
                            lockCartCmd.Transaction = tx;
                            lockCartCmd.CommandText = "UPDATE [Carts] SET [UpdatedAtUtc] = [UpdatedAtUtc] WHERE [Id] = @cartId;";
                            lockCartCmd.Parameters.AddWithValue("@cartId", _cartId);
                            await lockCartCmd.ExecuteNonQueryAsync(CancellationToken.None);
                            await tx.CommitAsync(CancellationToken.None);
                        }
                        catch (SqlException)
                        {
                            // Expected if cleanup or deadlock state terminates the blocker connection.
                        }
                        finally
                        {
                            await lockerConn.DisposeAsync();
                        }
                    }, CancellationToken.None);

                    _backgroundTasks.Add(blockerTask);
                }
            }

            return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class SqlCommandGateInterceptor : DbCommandInterceptor
    {
        private readonly string _sqlToken;
        private readonly Barrier _barrier;
        private int _signaled;

        public SqlCommandGateInterceptor(string sqlToken, Barrier barrier)
        {
            _sqlToken = sqlToken;
            _barrier = barrier;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            TrySignal(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            TrySignal(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void TrySignal(string sql)
        {
            if (sql.Contains(_sqlToken, StringComparison.OrdinalIgnoreCase) &&
                Interlocked.CompareExchange(ref _signaled, 1, 0) == 0)
            {
                if (!_barrier.SignalAndWait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException($"Timed out waiting at SQL command gate '{_sqlToken}'.");
                }
            }
        }
    }

    private RetailFlowDbContext CreateInterceptedDbContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(_fixture.ConnectionString)
            .AddInterceptors(interceptors)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private async Task<(Guid StoreId, Guid ProductAId, Guid ProductBId, Guid CustomerId)> SetupStoreProductsAndCustomerAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slug = $"cartfix-{suffix}";

        await using var scope = _fixture.CreateAsyncScope();
        var platform = scope.ServiceProvider.GetRequiredService<IPlatformStoreService>();
        var catalog = scope.ServiceProvider.GetRequiredService<IMerchantCatalogService>();

        var store = await platform.CreateStoreAsync(
            new CreateStoreCommand("Cart Fix Store", slug, StoreType.Physical, "JOD", "Asia/Amman", true, true),
            CancellationToken.None);
        Assert.True(await platform.ApproveStoreAsync(store.Id, CancellationToken.None));

        var cat = await catalog.CreateCategoryAsync(store.Id, new CreateCategoryCommand("General", $"gen-{suffix}", 1, true), CancellationToken.None);
        var pA = await catalog.CreateProductAsync(store.Id, new CreateProductCommand(cat.Id, "Item A", null, $"SKU-A-{suffix}", 10m, ProductStatus.Published, 50), CancellationToken.None);
        var pB = await catalog.CreateProductAsync(store.Id, new CreateProductCommand(cat.Id, "Item B", null, $"SKU-B-{suffix}", 15m, ProductStatus.Published, 50), CancellationToken.None);

        return (store.Id, pA.Id, pB.Id, Guid.NewGuid());
    }

    private async Task CleanupAsync(Guid storeId)
    {
        await using var db = _fixture.CreateDbContext();
        await db.CartItems.Where(ci => ci.StoreId == storeId).ExecuteDeleteAsync();
        await db.Carts.Where(c => c.StoreId == storeId).ExecuteDeleteAsync();
        await _fixture.DeleteStoresAsync(storeId);
    }

    [Fact]
    public async Task ParentFirstDmlOrdering_UpsertRemoveClear_UpdatesCartsBeforeCartItems()
    {
        var (storeId, productAId, productBId, customerId) = await SetupStoreProductsAndCustomerAsync();

        try
        {
            var recorder = new DmlOrderRecordingInterceptor();
            var logger = new ListLogger<CartService>();
            await using var db = CreateInterceptedDbContext(recorder);
            var svc = new CartService(db, logger);

            // 1. Create cart + add item A: INSERT Carts must precede INSERT CartItems
            await svc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 1), CancellationToken.None);
            AssertOrder(recorder.DmlStatements, "INSERT INTO [Carts]", "INSERT INTO [CartItems]");
            recorder.DmlStatements.Clear();

            // 2. Existing cart + add item B: UPDATE Carts must precede INSERT CartItems
            await svc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productBId, 2), CancellationToken.None);
            AssertOrder(recorder.DmlStatements, "UPDATE [Carts]", "INSERT INTO [CartItems]");
            recorder.DmlStatements.Clear();

            // 3. Existing cart + update item A: UPDATE Carts must precede UPDATE CartItems
            await svc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 3), CancellationToken.None);
            AssertOrder(recorder.DmlStatements, "UPDATE [Carts]", "UPDATE [CartItems]");
            recorder.DmlStatements.Clear();

            // 4. Remove item A: UPDATE Carts must precede DELETE CartItems
            await svc.RemoveItemAsync(storeId, customerId, productAId, CancellationToken.None);
            AssertOrder(recorder.DmlStatements, "UPDATE [Carts]", "DELETE FROM [CartItems]");
            recorder.DmlStatements.Clear();

            // 5. Clear cart: UPDATE Carts must precede DELETE CartItems
            await svc.ClearCartAsync(storeId, customerId, CancellationToken.None);
            AssertOrder(recorder.DmlStatements, "UPDATE [Carts]", "DELETE FROM [CartItems]");
        }
        finally
        {
            await CleanupAsync(storeId);
        }
    }

    [Fact]
    public async Task ReadbackFailureAfterCommit_DoesNotReExecuteMutation()
    {
        var (storeId, productAId, _, customerId) = await SetupStoreProductsAndCustomerAsync();

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                var seedSvc = new CartService(seedDb, new ListLogger<CartService>());
                await seedSvc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 1), CancellationToken.None);
            }

            byte[] rowVersionBefore;
            await using (var checkDb = _fixture.CreateDbContext())
            {
                rowVersionBefore = await checkDb.Carts
                    .Where(c => c.StoreId == storeId && c.CustomerId == customerId)
                    .Select(c => c.RowVersion)
                    .SingleAsync();
            }

            var expectedVersion = Convert.ToBase64String(rowVersionBefore);
            var interceptor = new FailReadbackAfterCommitInterceptor();
            await using var db = CreateInterceptedDbContext(interceptor);
            var svc = new CartService(db, new ListLogger<CartService>());

            // Mutation commits (advances RowVersion once), then post-commit GetCartAsync fails.
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
                svc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 5), CancellationToken.None, IfMatchPrecondition.FromVersion(expectedVersion)));

            Assert.Equal(1, interceptor.CartUpdateCount);
            Assert.Equal(1, interceptor.CartItemUpdateCount);

            await using var verifyDb = _fixture.CreateDbContext();
            var cartAfter = await verifyDb.Carts.SingleAsync(c => c.StoreId == storeId && c.CustomerId == customerId);
            var item = await verifyDb.CartItems.SingleAsync(ci => ci.StoreId == storeId && ci.ProductId == productAId);
            Assert.NotEqual(rowVersionBefore, cartAfter.RowVersion);
            Assert.Equal(5, item.Quantity);
        }
        finally
        {
            await CleanupAsync(storeId);
        }
    }

    [Fact]
    public async Task RealSqlDeadlock1205_OnCartRead_RetriesAndSucceeds_WithoutDuplicatingEffect()
    {
        var (storeId, productAId, _, customerId) = await SetupStoreProductsAndCustomerAsync();

        try
        {
            Guid cartId;
            await using (var seedDb = _fixture.CreateDbContext())
            {
                var seedSvc = new CartService(seedDb, new ListLogger<CartService>());
                await seedSvc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 1), CancellationToken.None);
                cartId = await seedDb.Carts
                    .Where(c => c.StoreId == storeId && c.CustomerId == customerId)
                    .Select(c => c.Id)
                    .SingleAsync();
            }

            var deadlockInterceptor = new RealDeadlockTriggerInterceptor(_fixture.ConnectionString, cartId, deadlocksToTrigger: 1);
            try
            {
                var logger = new ListLogger<CartService>();
                await using var db = CreateInterceptedDbContext(deadlockInterceptor);
                var svc = new CartService(db, logger);

                var result = await svc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 7), CancellationToken.None);

                Assert.Single(result.Items);
                Assert.Equal(7, result.Items[0].Quantity);
                Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("SqlError=1205", StringComparison.Ordinal));
            }
            finally
            {
                await deadlockInterceptor.WaitForBackgroundTasksAsync();
            }
        }
        finally
        {
            await CleanupAsync(storeId);
        }
    }

    [Fact]
    public async Task Deadlock1205_RetryExhaustion_ThrowsControlledConflictAndLogsError()
    {
        var (storeId, productAId, _, customerId) = await SetupStoreProductsAndCustomerAsync();

        try
        {
            Guid cartId;
            await using (var seedDb = _fixture.CreateDbContext())
            {
                var seedSvc = new CartService(seedDb, new ListLogger<CartService>());
                await seedSvc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 1), CancellationToken.None);
                cartId = await seedDb.Carts
                    .Where(c => c.StoreId == storeId && c.CustomerId == customerId)
                    .Select(c => c.Id)
                    .SingleAsync();
            }

            // Trigger real 1205 on all 6 attempts
            var deadlockInterceptor = new RealDeadlockTriggerInterceptor(_fixture.ConnectionString, cartId, deadlocksToTrigger: 10);
            try
            {
                var logger = new ListLogger<CartService>();
                await using var db = CreateInterceptedDbContext(deadlockInterceptor);
                var svc = new CartService(db, logger);

                var ex = await Assert.ThrowsAsync<CartConcurrencyConflictException>(() =>
                    svc.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 9), CancellationToken.None));

                Assert.False(ex.IsPreconditionFailed);
                Assert.Contains(logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("CartRetryExhausted", StringComparison.Ordinal));
            }
            finally
            {
                await deadlockInterceptor.WaitForBackgroundTasksAsync();
            }
        }
        finally
        {
            await CleanupAsync(storeId);
        }
    }

    [Fact]
    public async Task ConcurrentCartMutationAndCheckout_RemainsConsistentWithoutDeadlockOrOrphans()
    {
        var (storeId, productAId, productBId, customerId) = await SetupStoreProductsAndCustomerAsync();

        try
        {
            byte[] initialCartRowVersion;
            await using (var seedScope = _fixture.CreateAsyncScope())
            {
                var seedCart = seedScope.ServiceProvider.GetRequiredService<ICartService>();
                await seedCart.UpsertItemAsync(storeId, customerId, new UpsertCartItemCommand(productAId, 2), CancellationToken.None);
            }

            await using (var inspectDb = _fixture.CreateDbContext())
            {
                initialCartRowVersion = await inspectDb.Carts
                    .Where(c => c.StoreId == storeId && c.CustomerId == customerId)
                    .Select(c => c.RowVersion)
                    .SingleAsync();
            }

            using var sqlGate = new Barrier(2);
            var cartSqlGate = new SqlCommandGateInterceptor("UPDATE [Carts]", sqlGate);
            var checkoutSqlGate = new SqlCommandGateInterceptor("DELETE FROM [CartItems]", sqlGate);
            var cartLogger = new ListLogger<CartService>();

            var cartTask = Task.Run(async () =>
            {
                await using var cartDb = CreateInterceptedDbContext(cartSqlGate);
                var cartSvc = new CartService(cartDb, cartLogger);
                return await cartSvc.UpsertItemAsync(
                    storeId,
                    customerId,
                    new UpsertCartItemCommand(productBId, 3),
                    CancellationToken.None);
            });

            var checkoutTask = Task.Run(async () =>
            {
                await using var checkoutScope = _fixture.CreateAsyncScope();
                await using var checkoutDb = CreateInterceptedDbContext(checkoutSqlGate);
                var scopeFactory = checkoutScope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
                var checkoutSvc = new CheckoutService(
                    checkoutDb,
                    scopeFactory,
                    new ListLogger<CheckoutService>(),
                    TimeProvider.System);
                return await checkoutSvc.CheckoutAsync(
                    storeId,
                    customerId,
                    $"ck-{Guid.NewGuid():N}",
                    new CheckoutCommand(FulfillmentMode.Pickup, null, null),
                    CancellationToken.None);
            });

            await Task.WhenAll(cartTask, checkoutTask);

            Assert.DoesNotContain(
                cartLogger.Entries,
                e => e.Message.Contains("CartDeadlockRetry", StringComparison.Ordinal));

            var checkoutResult = await checkoutTask;
            Assert.Equal(CheckoutOutcomeStatus.Created, checkoutResult.Status);
            Assert.NotNull(checkoutResult.Order);

            await using var verifyDb = _fixture.CreateDbContext();

            // 1. No duplicate orders
            var orders = await verifyDb.Orders
                .Include(o => o.Items)
                .Where(o => o.StoreId == storeId && o.CustomerId == customerId)
                .ToListAsync();
            Assert.Single(orders);
            var order = orders[0];
            Assert.Single(order.Items);
            Assert.Equal(2, order.Items.Single(i => i.ProductId == productAId).Quantity);
            Assert.DoesNotContain(order.Items, i => i.ProductId == productBId);

            // 2. Inventory reservations match exact active OrderItems quantities
            var reservedByProduct = await verifyDb.InventoryItems
                .Where(ii => ii.StoreId == storeId && (ii.ProductId == productAId || ii.ProductId == productBId))
                .ToDictionaryAsync(ii => ii.ProductId, ii => ii.Reserved);

            foreach (var productId in new[] { productAId, productBId })
            {
                var expectedReserved = order.Items
                    .Where(oi => oi.ProductId == productId && oi.ReservationStatus == InventoryReservationStatus.Active)
                    .Sum(oi => oi.Quantity);
                Assert.Equal(expectedReserved, reservedByProduct[productId]);
            }

            // 3. No orphan CartItems, Cart.RowVersion advanced, and Product B remains in Cart
            var cart = await verifyDb.Carts
                .Include(c => c.Items)
                .SingleOrDefaultAsync(c => c.StoreId == storeId && c.CustomerId == customerId);
            Assert.NotNull(cart);
            Assert.NotEqual(initialCartRowVersion, cart!.RowVersion);
            Assert.Single(cart.Items);
            Assert.Equal(productBId, cart.Items.Single().ProductId);
            Assert.Equal(3, cart.Items.Single().Quantity);

            var orphanItems = await verifyDb.CartItems
                .Where(ci => ci.StoreId == storeId &&
                             !verifyDb.Carts.Any(c => c.StoreId == ci.StoreId && c.Id == ci.CartId))
                .CountAsync();
            Assert.Equal(0, orphanItems);
        }
        finally
        {
            await CleanupAsync(storeId);
        }
    }

    [Fact]
    public async Task ConcurrentCrossCustomerCheckout_WithSharedInventoryInOppositeOrder_RemainsConsistentAndCapturesDeadlockIfAny()
    {
        var (storeId, productAId, productBId, customer1Id) = await SetupStoreProductsAndCustomerAsync();
        var customer2Id = Guid.NewGuid();

        try
        {
            await using (var seedScope1 = _fixture.CreateAsyncScope())
            {
                var cartSvc1 = seedScope1.ServiceProvider.GetRequiredService<ICartService>();
                await cartSvc1.UpsertItemAsync(storeId, customer1Id, new UpsertCartItemCommand(productAId, 2), CancellationToken.None);
                await cartSvc1.UpsertItemAsync(storeId, customer1Id, new UpsertCartItemCommand(productBId, 1), CancellationToken.None);
            }

            await using (var seedScope2 = _fixture.CreateAsyncScope())
            {
                var cartSvc2 = seedScope2.ServiceProvider.GetRequiredService<ICartService>();
                await cartSvc2.UpsertItemAsync(storeId, customer2Id, new UpsertCartItemCommand(productBId, 2), CancellationToken.None);
                await cartSvc2.UpsertItemAsync(storeId, customer2Id, new UpsertCartItemCommand(productAId, 1), CancellationToken.None);
            }

            using var sqlGate = new Barrier(2);
            var gate1 = new SqlCommandGateInterceptor("UPDATE [InventoryItems]", sqlGate);
            var gate2 = new SqlCommandGateInterceptor("UPDATE [InventoryItems]", sqlGate);
            var key1 = $"cross-c1-{Guid.NewGuid():N}";
            var key2 = $"cross-c2-{Guid.NewGuid():N}";

            async Task<(Guid CustomerId, string Key, CheckoutResult? Result, Exception? Error)> RunCheckoutAsync(
                Guid customerId,
                string key,
                SqlCommandGateInterceptor gate)
            {
                await using var scope = _fixture.CreateAsyncScope();
                await using var db = CreateInterceptedDbContext(gate);
                var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
                var svc = new CheckoutService(
                    db,
                    scopeFactory,
                    new ListLogger<CheckoutService>(),
                    TimeProvider.System);

                try
                {
                    var result = await svc.CheckoutAsync(
                        storeId,
                        customerId,
                        key,
                        new CheckoutCommand(FulfillmentMode.Pickup, null, null),
                        CancellationToken.None);
                    return (customerId, key, result, null);
                }
                catch (Exception ex)
                {
                    return (customerId, key, null, ex);
                }
            }

            var outcomes = await Task.WhenAll(
                RunCheckoutAsync(customer1Id, key1, gate1),
                RunCheckoutAsync(customer2Id, key2, gate2));

            var deadlockVictims = 0;
            var conflictCount = 0;
            var createdCount = 0;
            foreach (var outcome in outcomes)
            {
                if (outcome.Error is not null)
                {
                    var sqlEx = outcome.Error as SqlException ?? outcome.Error.InnerException as SqlException;
                    Assert.NotNull(sqlEx);
                    Assert.Equal(1205, sqlEx!.Number);
                    deadlockVictims++;
                }
                else
                {
                    Assert.NotNull(outcome.Result);
                    if (outcome.Result!.Status == CheckoutOutcomeStatus.Created)
                    {
                        createdCount++;
                    }
                    else if (outcome.Result.Status == CheckoutOutcomeStatus.ConcurrencyConflict)
                    {
                        conflictCount++;
                    }
                    else
                    {
                        Assert.Fail($"Unexpected CheckoutOutcomeStatus: {outcome.Result.Status}");
                    }
                }
            }

            Assert.Equal(2, createdCount + conflictCount + deadlockVictims);
            Assert.True(createdCount >= 1, "At least one concurrent checkout must succeed.");

            await using var verifyDb = _fixture.CreateDbContext();
            var orders = await verifyDb.Orders
                .Include(o => o.Items)
                .Where(o => o.StoreId == storeId)
                .ToListAsync();
            Assert.Equal(createdCount, orders.Count);

            var reservedByProduct = await verifyDb.InventoryItems
                .AsNoTracking()
                .Where(ii => ii.StoreId == storeId && (ii.ProductId == productAId || ii.ProductId == productBId))
                .ToDictionaryAsync(ii => ii.ProductId, ii => ii.Reserved);

            foreach (var productId in new[] { productAId, productBId })
            {
                var expectedReserved = orders
                    .SelectMany(o => o.Items)
                    .Where(oi => oi.ProductId == productId && oi.ReservationStatus == InventoryReservationStatus.Active)
                    .Sum(oi => oi.Quantity);
                Assert.Equal(expectedReserved, reservedByProduct[productId]);
            }

            foreach (var outcome in outcomes)
            {
                var claim = await verifyDb.CheckoutRequests
                    .AsNoTracking()
                    .SingleAsync(r => r.StoreId == storeId && r.IdempotencyKey == outcome.Key);
                var remainingCartItems = await verifyDb.CartItems
                    .AsNoTracking()
                    .CountAsync(ci => ci.StoreId == storeId &&
                                      verifyDb.Carts.Any(c => c.Id == ci.CartId && c.CustomerId == outcome.CustomerId));

                if (outcome.Error is not null || outcome.Result?.Status == CheckoutOutcomeStatus.ConcurrencyConflict)
                {
                    Assert.Equal(CheckoutRequestStatus.Failed, claim.Status);
                    Assert.Null(claim.OrderId);
                    Assert.Equal(2, remainingCartItems);
                }
                else
                {
                    Assert.Equal(CheckoutRequestStatus.Completed, claim.Status);
                    Assert.NotNull(claim.OrderId);
                    Assert.Equal(0, remainingCartItems);
                }
            }
        }
        finally
        {
            await CleanupAsync(storeId);
        }
    }

    private static void AssertOrder(List<string> statements, string expectedParentToken, string expectedChildToken)
    {
        var parentIdx = statements.FindIndex(s => s.Contains(expectedParentToken, StringComparison.OrdinalIgnoreCase));
        var childIdx = statements.FindIndex(s => s.Contains(expectedChildToken, StringComparison.OrdinalIgnoreCase));

        Assert.True(parentIdx >= 0, $"Expected parent DML '{expectedParentToken}' was not executed.");
        Assert.True(childIdx >= 0, $"Expected child DML '{expectedChildToken}' was not executed.");
        Assert.True(parentIdx < childIdx, $"Parent DML '{expectedParentToken}' (index {parentIdx}) must execute BEFORE child DML '{expectedChildToken}' (index {childIdx}).");
    }
}
