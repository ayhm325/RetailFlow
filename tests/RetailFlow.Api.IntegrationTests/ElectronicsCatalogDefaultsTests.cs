using System.Data;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Stores;

using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ElectronicsCatalogDefaultsTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public ElectronicsCatalogDefaultsTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CreateStoreAsync_CreatesBlankStore_And_AddMissing_DoesNotOverwriteMerchantCustomizations()
    {
        await using var db = _fixture.CreateDbContext();
        var dataProtection = DataProtectionProvider.Create("RetailFlow.Tests");
        var adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var platformService = new PlatformStoreService(db, dataProtection, new PlatformAuditLogService(db, TimeProvider.System), TestCurrentActorAccessor.ForPlatformAdmin(adminId));

        var slug = $"blank-{Guid.NewGuid():N}"[..20];
        var created = await platformService.CreateStoreAsync(
            new CreateStoreCommand(
                Name: "General Retail Store",
                Slug: slug,
                StoreType: StoreType.OnlineOnly,
                CurrencyCode: "JOD",
                TimeZoneId: "Asia/Amman",
                DeliveryEnabled: true,
                PickupEnabled: false),
            CancellationToken.None);

        try
        {
            Assert.Equal(0, await db.Categories.CountAsync(c => c.StoreId == created.Id));
            Assert.Equal(0, await db.Brands.CountAsync(b => b.StoreId == created.Id));
            Assert.Equal(0, await db.Products.CountAsync(p => p.StoreId == created.Id));

#pragma warning disable CS0618
            var (cats1, brands1) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
#pragma warning restore CS0618
            await db.SaveChangesAsync();
            Assert.True(cats1 > 0);
            Assert.True(brands1 > 0);

            var monitors = await db.Categories.SingleAsync(c => c.StoreId == created.Id && c.Slug == "monitors");
            monitors.Update(
                name: "Merchant Custom Displays",
                slug: "monitors",
                isActive: true,
                sortOrder: 999,
                parentCategoryId: null,
                description: "Custom description",
                imageUrl: null,
                nameAr: "شاشات مخصصة",
                iconKey: "tv");
            await db.SaveChangesAsync();

#pragma warning disable CS0618
            var (cats2, brands2) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
#pragma warning restore CS0618
            await db.SaveChangesAsync();
            Assert.Equal(0, cats2);
            Assert.Equal(0, brands2);

            await db.Entry(monitors).ReloadAsync();
            Assert.Equal("Merchant Custom Displays", monitors.Name);
            Assert.Equal("شاشات مخصصة", monitors.NameAr);
            Assert.Equal(999, monitors.SortOrder);
            Assert.Equal("tv", monitors.IconKey);
            Assert.Equal("Custom description", monitors.Description);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }

    [Fact]
    public async Task AddMissing_FirstRunOnPartiallyPopulatedStore_PreservesPreExistingMerchantCustomizations()
    {
        await using var db = _fixture.CreateDbContext();
        var dataProtection = DataProtectionProvider.Create("RetailFlow.Tests");
        var adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var platformService = new PlatformStoreService(db, dataProtection, new PlatformAuditLogService(db, TimeProvider.System), TestCurrentActorAccessor.ForPlatformAdmin(adminId));

        var slug = $"partial-{Guid.NewGuid():N}"[..20];
        var created = await platformService.CreateStoreAsync(
            new CreateStoreCommand(
                Name: "Partial Retail Store",
                Slug: slug,
                StoreType: StoreType.OnlineOnly,
                CurrencyCode: "JOD",
                TimeZoneId: "Asia/Amman",
                DeliveryEnabled: true,
                PickupEnabled: false),
            CancellationToken.None);

        try
        {
            var customMonitors = RetailFlow.Domain.Catalog.Category.Create(
                Guid.NewGuid(),
                created.Id,
                name: "Merchant Displays Before Seed",
                slug: "monitors",
                isActive: true,
                sortOrder: 555,
                parentCategoryId: null,
                description: "Pre-existing description",
                imageUrl: null,
                nameAr: "شاشات التاجر",
                iconKey: "monitor-custom");
            var customAsus = RetailFlow.Domain.Catalog.Brand.Create(
                Guid.NewGuid(),
                created.Id,
                name: "ASUS Merchant Custom",
                slug: "asus",
                sortOrder: 777);

            db.Categories.Add(customMonitors);
            db.Brands.Add(customAsus);
            await db.SaveChangesAsync();

#pragma warning disable CS0618
            var (cats1, brands1) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
#pragma warning restore CS0618
            await db.SaveChangesAsync();
            Assert.Equal(19, cats1);
            Assert.Equal(59, brands1);

            await db.Entry(customMonitors).ReloadAsync();
            Assert.Equal("Merchant Displays Before Seed", customMonitors.Name);
            Assert.Equal("شاشات التاجر", customMonitors.NameAr);
            Assert.Equal(555, customMonitors.SortOrder);
            Assert.Equal("monitor-custom", customMonitors.IconKey);
            Assert.Equal("Pre-existing description", customMonitors.Description);

            await db.Entry(customAsus).ReloadAsync();
            Assert.Equal("ASUS Merchant Custom", customAsus.Name);
            Assert.Equal(777, customAsus.SortOrder);

#pragma warning disable CS0618
            var (cats2, brands2) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
#pragma warning restore CS0618
            await db.SaveChangesAsync();
            Assert.Equal(0, cats2);
            Assert.Equal(0, brands2);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }

    [Fact]
    public async Task AddMissing_ConcurrentCalls_ThrowsUniqueKeyViolation()
    {
        await using var setupDb = _fixture.CreateDbContext();
        var created = await CreateBlankStoreAsync(setupDb, "d4red");

        try
        {
            using var barrier = new Barrier(2);

            async Task<Exception?> RunLegacySeedAsync()
            {
                await using var db = _fixture.CreateDbContext();
#pragma warning disable CS0618
                ElectronicsCatalogDefaults.AddMissing(db, created.Id);
#pragma warning restore CS0618
                barrier.SignalAndWait(TimeSpan.FromSeconds(10));
                try
                {
                    await db.SaveChangesAsync();
                    return null;
                }
                catch (Exception ex)
                {
                    return ex;
                }
            }

            var results = await Task.WhenAll(Task.Run(RunLegacySeedAsync), Task.Run(RunLegacySeedAsync));
            Assert.Single(results, r => r is null);
            var failure = Assert.Single(results, r => r is not null);
            var dbUpdateEx = failure as DbUpdateException
                ?? failure?.InnerException as DbUpdateException;
            Assert.True(
                dbUpdateEx is not null,
                $"Expected DbUpdateException (or transient InvalidOperationException wrapping DbUpdateException), got {failure!.GetType().FullName}: {failure.Message}");
            var sqlEx = Assert.IsType<SqlException>(dbUpdateEx.InnerException);
            Assert.Contains(sqlEx.Number, new[] { 2601, 2627, 1205 });
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }

    [Fact]
    public async Task AddMissingAsync_ConcurrentCalls_BothSucceedWithExactCounts()
    {
        await using var setupDb = _fixture.CreateDbContext();
        var created = await CreateBlankStoreAsync(setupDb, "d4green");

        try
        {
            using var barrier = new Barrier(2);

            async Task<(int CategoriesCreated, int BrandsCreated)> RunSafeSeedAsync()
            {
                await using var db = _fixture.CreateDbContext();
                barrier.SignalAndWait(TimeSpan.FromSeconds(10));
                return await ElectronicsCatalogDefaults.AddMissingAsync(db, created.Id, CancellationToken.None);
            }

            var results = await Task.WhenAll(Task.Run(RunSafeSeedAsync), Task.Run(RunSafeSeedAsync));

            Assert.Equal(20, results.Sum(r => r.CategoriesCreated));
            Assert.Equal(60, results.Sum(r => r.BrandsCreated));
            Assert.Contains((20, 60), results);
            Assert.Contains((0, 0), results);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(20, await verifyDb.Categories.CountAsync(c => c.StoreId == created.Id));
            Assert.Equal(60, await verifyDb.Brands.CountAsync(b => b.StoreId == created.Id));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }

    [Fact]
    public async Task AddMissingAsync_SerializesViaAppLock_VerifiedInDmTranLocks()
    {
        await using var setupDb = _fixture.CreateDbContext();
        var created = await CreateBlankStoreAsync(setupDb, "d4lock");
        var connectionString = setupDb.Database.GetConnectionString()!;

        try
        {
            await using var barrier = await AcquireExternalCatalogLockAsync(connectionString, created.Id);

            await using var seedDb = _fixture.CreateDbContext();
            var seedTask = Task.Run(() => ElectronicsCatalogDefaults.AddMissingAsync(seedDb, created.Id, CancellationToken.None));

            await WaitForAppLockWaiterAsync(connectionString, created.Id);
            await barrier.ReleaseAsync();

            var (cats, brands) = await seedTask;
            Assert.Equal(20, cats);
            Assert.Equal(60, brands);

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(20, await verifyDb.Categories.CountAsync(c => c.StoreId == created.Id));
            Assert.Equal(60, await verifyDb.Brands.CountAsync(b => b.StoreId == created.Id));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }

    [Fact]
    public async Task AddMissingAsync_WhenAppLockTimesOut_FailsClosedWithZeroRowsCreated()
    {
        await using var setupDb = _fixture.CreateDbContext();
        var created = await CreateBlankStoreAsync(setupDb, "d4tout");
        var connectionString = setupDb.Database.GetConnectionString()!;

        try
        {
            await using var barrier = await AcquireExternalCatalogLockAsync(connectionString, created.Id);

            await using var seedDb = _fixture.CreateDbContext();
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => ElectronicsCatalogDefaults.AddMissingAsync(seedDb, created.Id, CancellationToken.None));
            Assert.Contains("ReturnCode=-1", ex.Message, StringComparison.Ordinal);

            await barrier.ReleaseAsync();

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(0, await verifyDb.Categories.CountAsync(c => c.StoreId == created.Id));
            Assert.Equal(0, await verifyDb.Brands.CountAsync(b => b.StoreId == created.Id));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }

    private static async Task<PlatformStoreDto> CreateBlankStoreAsync(RetailFlow.Infrastructure.Persistence.RetailFlowDbContext db, string prefix)
    {
        var dataProtection = DataProtectionProvider.Create("RetailFlow.Tests");
        var adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var platformService = new PlatformStoreService(db, dataProtection, new PlatformAuditLogService(db, TimeProvider.System), F01bTestActorHelper.ForPlatformAdmin(adminId));
        var slug = $"{prefix}-{Guid.NewGuid():N}"[..20];
        return await platformService.CreateStoreAsync(
            new CreateStoreCommand(
                Name: $"Test Store {prefix}",
                Slug: slug,
                StoreType: StoreType.OnlineOnly,
                CurrencyCode: "JOD",
                TimeZoneId: "Asia/Amman",
                DeliveryEnabled: true,
                PickupEnabled: false),
            CancellationToken.None);
    }

    private static async Task<ExternalCatalogLockBarrier> AcquireExternalCatalogLockAsync(string connectionString, Guid storeId)
    {
        var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        var tx = (SqlTransaction)await conn.BeginTransactionAsync();

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";

        cmd.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = $"RetailFlow:CatalogDefaults:{storeId:N}" });
        cmd.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.VarChar, 32) { Value = "Exclusive" });
        cmd.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.VarChar, 32) { Value = "Transaction" });
        cmd.Parameters.Add(new SqlParameter("@DbPrincipal", SqlDbType.NVarChar, 128) { Value = "public" });
        cmd.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = 5000 });
        var returnParam = cmd.Parameters.Add(new SqlParameter("@ReturnCode", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue });

        await cmd.ExecuteNonQueryAsync();
        var returnCode = returnParam.Value is int code ? code : -999;
        if (returnCode < 0)
        {
            await tx.DisposeAsync();
            await conn.DisposeAsync();
            throw new InvalidOperationException($"Failed to acquire external catalog lock for StoreId={storeId} (ReturnCode={returnCode}).");
        }

        return new ExternalCatalogLockBarrier(conn, tx);
    }

    private static async Task WaitForAppLockWaiterAsync(string connectionString, Guid storeId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(4);
        var prefix = $"RetailFlow:CatalogDefaults:{storeId:N}"[..32];
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(1)
                FROM sys.dm_tran_locks
                WHERE resource_database_id = DB_ID()
                  AND resource_type = N'APPLICATION'
                  AND request_status = N'WAIT';
                """;
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            if (count > 0)
            {
                return;
            }
            await Task.Yield();
        }

        throw new TimeoutException($"Timed out waiting for SQL Server app lock waiter on {prefix}...");
    }

    private sealed class ExternalCatalogLockBarrier(SqlConnection connection, SqlTransaction transaction) : IAsyncDisposable
    {
        private bool _released;

        public async Task ReleaseAsync()
        {
            if (_released)
            {
                return;
            }

            _released = true;
            await transaction.CommitAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (!_released)
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch
                {
                    // Ignore rollback errors during cleanup after connection loss.
                }
            }

            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
