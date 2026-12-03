using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class WP05MMigrationAndLifecycleTests
{
    private const string PreviousMigration = "20261202081232_WP03_AddSessionAndUserForeignKeys";
    private const string TargetMigration = "20261203122500_WP05M_AddCheckoutRequestOrderForeignKey";
    private const string ExpectedFkName = "FK_CheckoutRequests_Orders_StoreId_OrderId";
    private const string ExpectedIndexName = "IX_CheckoutRequests_StoreId_OrderId";

    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task<DisposableSqlTestDatabase> CreateDatabaseAtM2Async()
    {
        var database = await DisposableSqlTestDatabase.CreateAsync();
        try
        {
            await using var db = CreateDbContext(database.TargetConnectionString);
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    private static async Task SeedStoreAsync(SqlConnection conn, Guid storeId, string suffix)
    {
        var t0 = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc)
            VALUES (@Id, @Name, @Slug, 1, 2, @T0);
            """;
        cmd.Parameters.AddWithValue("@Id", storeId);
        cmd.Parameters.AddWithValue("@Name", $"M3 Store {suffix}");
        cmd.Parameters.AddWithValue("@Slug", $"m3-store-{suffix}");
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<Guid> SeedOrderAsync(SqlConnection conn, Guid storeId)
    {
        var orderId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var orderNumber = $"M3-{Guid.NewGuid():N}";
        var createdAt = new DateTimeOffset(2026, 12, 3, 9, 5, 0, TimeSpan.Zero);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.Orders (
                Id, StoreId, CustomerId, OrderNumber, FulfillmentMode,
                OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode,
                Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, Version)
            VALUES (
                @Id, @StoreId, @CustomerId, @OrderNumber, 1,
                1, 1, 1, 'JOD',
                10.0000, 0.0000, 10.0000, @CreatedAtUtc, @ReservationExpiresAtUtc, 0);
            """;
        cmd.Parameters.AddWithValue("@Id", orderId);
        cmd.Parameters.AddWithValue("@StoreId", storeId);
        cmd.Parameters.AddWithValue("@CustomerId", customerId);
        cmd.Parameters.AddWithValue("@OrderNumber", orderNumber);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", createdAt);
        cmd.Parameters.AddWithValue("@ReservationExpiresAtUtc", createdAt.AddMinutes(15));
        await cmd.ExecuteNonQueryAsync();
        return orderId;
    }

    private static async Task<Guid> InsertCheckoutRequestAsync(
        SqlConnection conn,
        Guid storeId,
        Guid? orderId,
        CheckoutRequestStatus status,
        string idempotencyKey)
    {
        var id = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 3, 9, 10, 0, TimeSpan.Zero);
        int? responseCode = status switch
        {
            CheckoutRequestStatus.Completed => 201,
            CheckoutRequestStatus.Failed => 409,
            _ => null
        };
        DateTimeOffset? completedAt = status == CheckoutRequestStatus.Completed ? now : null;

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.CheckoutRequests (
                Id, StoreId, CustomerId, IdempotencyKey, RequestHash, Status,
                ClaimToken, OrderId, ResponseStatusCode, CreatedAtUtc, LastAttemptAtUtc,
                LeaseExpiresAtUtc, CompletedAtUtc, ExpiresAtUtc)
            VALUES (
                @Id, @StoreId, @CustomerId, @IdempotencyKey, @RequestHash, @Status,
                @ClaimToken, @OrderId, @ResponseStatusCode, @CreatedAtUtc, @LastAttemptAtUtc,
                @LeaseExpiresAtUtc, @CompletedAtUtc, @ExpiresAtUtc);
            """;
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@StoreId", storeId);
        cmd.Parameters.AddWithValue("@CustomerId", customerId);
        cmd.Parameters.AddWithValue("@IdempotencyKey", idempotencyKey);
        cmd.Parameters.AddWithValue("@RequestHash", new string('A', 64));
        cmd.Parameters.AddWithValue("@Status", (int)status);
        cmd.Parameters.AddWithValue("@ClaimToken", Guid.NewGuid());
        cmd.Parameters.AddWithValue("@OrderId", (object?)orderId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ResponseStatusCode", (object?)responseCode ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", now);
        cmd.Parameters.AddWithValue("@LastAttemptAtUtc", now);
        cmd.Parameters.AddWithValue("@LeaseExpiresAtUtc", now.AddSeconds(60));
        cmd.Parameters.AddWithValue("@CompletedAtUtc", (object?)completedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ExpiresAtUtc", now.AddHours(24));
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task ApplyM3Async(string connectionString)
    {
        await using var db = CreateDbContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
    }

    private static SqlException? FindSqlException(Exception? exception)
    {
        while (exception is not null)
        {
            if (exception is SqlException sqlException)
            {
                return sqlException;
            }

            if (exception is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    var found = FindSqlException(inner);
                    if (found is not null)
                    {
                        return found;
                    }
                }
            }

            exception = exception.InnerException;
        }

        return null;
    }

    private static async Task AssertM3MetadataAsync(SqlConnection conn)
    {
        await using (var fkCmd = conn.CreateCommand())
        {
            fkCmd.CommandText = """
                SELECT fk.is_disabled, fk.is_not_trusted, fk.delete_referential_action_desc,
                       OBJECT_NAME(fk.parent_object_id), OBJECT_NAME(fk.referenced_object_id)
                FROM sys.foreign_keys AS fk
                WHERE fk.name = @Name;
                """;
            fkCmd.Parameters.AddWithValue("@Name", ExpectedFkName);
            await using var reader = await fkCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), $"Missing FK {ExpectedFkName}");
            Assert.False(reader.GetBoolean(0));
            Assert.False(reader.GetBoolean(1));
            Assert.Equal("NO_ACTION", reader.GetString(2));
            Assert.Equal("CheckoutRequests", reader.GetString(3));
            Assert.Equal("Orders", reader.GetString(4));
        }

        var fkColumns = new List<(string Child, string Parent)>();
        await using (var columnsCmd = conn.CreateCommand())
        {
            columnsCmd.CommandText = """
                SELECT childColumn.name, parentColumn.name
                FROM sys.foreign_key_columns AS fkc
                JOIN sys.foreign_keys AS fk ON fk.object_id = fkc.constraint_object_id
                JOIN sys.columns AS childColumn
                  ON childColumn.object_id = fkc.parent_object_id
                 AND childColumn.column_id = fkc.parent_column_id
                JOIN sys.columns AS parentColumn
                  ON parentColumn.object_id = fkc.referenced_object_id
                 AND parentColumn.column_id = fkc.referenced_column_id
                WHERE fk.name = @Name
                ORDER BY fkc.constraint_column_id;
                """;
            columnsCmd.Parameters.AddWithValue("@Name", ExpectedFkName);
            await using var reader = await columnsCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                fkColumns.Add((reader.GetString(0), reader.GetString(1)));
            }
        }
        Assert.Equal([("StoreId", "StoreId"), ("OrderId", "Id")], fkColumns);

        var indexColumns = new List<string>();
        await using (var indexCmd = conn.CreateCommand())
        {
            indexCmd.CommandText = """
                SELECT c.name
                FROM sys.indexes AS i
                JOIN sys.index_columns AS ic
                  ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                JOIN sys.columns AS c
                  ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'dbo.CheckoutRequests')
                  AND i.name = @Name
                  AND ic.is_included_column = 0
                ORDER BY ic.key_ordinal;
                """;
            indexCmd.Parameters.AddWithValue("@Name", ExpectedIndexName);
            await using var reader = await indexCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                indexColumns.Add(reader.GetString(0));
            }
        }
        Assert.Equal(["StoreId", "OrderId"], indexColumns);

        await using (var indexMetaCmd = conn.CreateCommand())
        {
            indexMetaCmd.CommandText = """
                SELECT is_unique, has_filter
                FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.CheckoutRequests') AND name = @Name;
                """;
            indexMetaCmd.Parameters.AddWithValue("@Name", ExpectedIndexName);
            await using var reader = await indexMetaCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), $"Missing index {ExpectedIndexName}");
            Assert.False(reader.GetBoolean(0));
            Assert.False(reader.GetBoolean(1));
        }
    }

    private static async Task AssertNoM3ArtifactsAsync(SqlConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM sys.foreign_keys WHERE name = @FkName),
                (SELECT COUNT(*) FROM sys.indexes
                 WHERE object_id = OBJECT_ID(N'dbo.CheckoutRequests') AND name = @IndexName);
            """;
        cmd.Parameters.AddWithValue("@FkName", ExpectedFkName);
        cmd.Parameters.AddWithValue("@IndexName", ExpectedIndexName);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(0, reader.GetInt32(0));
        Assert.Equal(0, reader.GetInt32(1));
    }

    private static async Task AssertM3NotRecordedAsync(string connectionString)
    {
        await using var db = CreateDbContext(connectionString);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.Contains(PreviousMigration, applied);
        Assert.DoesNotContain(TargetMigration, applied);
    }

    private static async Task AssertM3AppliedAsync(string connectionString)
    {
        await using var db = CreateDbContext(connectionString);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.Contains(PreviousMigration, applied);
        Assert.Contains(TargetMigration, applied);
    }

    [Fact]
    public void RuntimeModel_CheckoutRequest_HasOptionalCompositeOrderForeignKeyAndConventionIndex()
    {
        using var db = CreateDbContext(
            "Server=localhost;Database=RetailFlowModelOnly;Integrated Security=True;TrustServerCertificate=True");
        var entity = db.Model.FindEntityType(typeof(CheckoutRequest));
        Assert.NotNull(entity);

        var fk = entity.GetForeignKeys().SingleOrDefault(x => x.GetConstraintName() == ExpectedFkName);
        Assert.NotNull(fk);
        Assert.Equal(typeof(Order), fk.PrincipalEntityType.ClrType);
        Assert.Equal(["StoreId", "OrderId"], fk.Properties.Select(x => x.Name).ToArray());
        Assert.Equal(["StoreId", "Id"], fk.PrincipalKey.Properties.Select(x => x.Name).ToArray());
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.False(fk.IsRequired);

        var index = entity.GetIndexes().SingleOrDefault(x => x.GetDatabaseName() == ExpectedIndexName);
        Assert.NotNull(index);
        Assert.False(index.IsUnique);
        Assert.Equal(["StoreId", "OrderId"], index.Properties.Select(x => x.Name).ToArray());
    }

    [Fact]
    public async Task Migration_M3_UpgradeFromPreviousMigration_Succeeds()
    {
        await using var database = await CreateDatabaseAtM2Async();
        await ApplyM3Async(database.TargetConnectionString);
        await AssertM3AppliedAsync(database.TargetConnectionString);
    }

    [Fact]
    public async Task Migration_M3_WithCompletedCheckoutAndSameStoreOrder_Succeeds()
    {
        await using var database = await CreateDatabaseAtM2Async();
        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();

        var storeId = Guid.NewGuid();
        await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
        var orderId = await SeedOrderAsync(conn, storeId);
        var checkoutId = await InsertCheckoutRequestAsync(
            conn, storeId, orderId, CheckoutRequestStatus.Completed, "m3-completed-valid");

        await ApplyM3Async(database.TargetConnectionString);

        await using var verify = new SqlConnection(database.TargetConnectionString);
        await verify.OpenAsync();
        await AssertM3MetadataAsync(verify);
        await using var cmd = verify.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM dbo.CheckoutRequests WHERE Id = @Id AND OrderId = @OrderId;";
        cmd.Parameters.AddWithValue("@Id", checkoutId);
        cmd.Parameters.AddWithValue("@OrderId", orderId);
        Assert.Equal(1, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migration_M3_WithNullOrderIdForInProgressOrFailedCheckout_Succeeds()
    {
        await using var database = await CreateDatabaseAtM2Async();
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var storeId = Guid.NewGuid();
            await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
            await InsertCheckoutRequestAsync(conn, storeId, null, CheckoutRequestStatus.InProgress, "m3-in-progress-null");
            await InsertCheckoutRequestAsync(conn, storeId, null, CheckoutRequestStatus.Failed, "m3-failed-null");
        }

        await ApplyM3Async(database.TargetConnectionString);

        await using var verify = new SqlConnection(database.TargetConnectionString);
        await verify.OpenAsync();
        await AssertM3MetadataAsync(verify);
        await using var cmd = verify.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*)
            FROM dbo.CheckoutRequests
            WHERE OrderId IS NULL AND Status IN (@InProgress, @Failed);
            """;
        cmd.Parameters.AddWithValue("@InProgress", (int)CheckoutRequestStatus.InProgress);
        cmd.Parameters.AddWithValue("@Failed", (int)CheckoutRequestStatus.Failed);
        Assert.Equal(2, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migration_M3_AddConstraint_WithExistingOrphanOrderId_FailsWithSql547_AndLeavesNoArtifacts()
    {
        await using var database = await CreateDatabaseAtM2Async();
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var storeId = Guid.NewGuid();
            await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
            await InsertCheckoutRequestAsync(
                conn, storeId, Guid.NewGuid(), CheckoutRequestStatus.Completed, "m3-existing-orphan");
        }

        Exception exception;
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            exception = await Assert.ThrowsAnyAsync<Exception>(
                () => db.GetService<IMigrator>().MigrateAsync(TargetMigration));
        }
        Assert.Equal(547, FindSqlException(exception)?.Number);

        await AssertM3NotRecordedAsync(database.TargetConnectionString);
        await using var verify = new SqlConnection(database.TargetConnectionString);
        await verify.OpenAsync();
        await AssertNoM3ArtifactsAsync(verify);
    }

    [Fact]
    public async Task Migration_M3_AddConstraint_WithCrossStoreOrderIdMismatch_FailsWithSql547_AndLeavesNoArtifacts()
    {
        await using var database = await CreateDatabaseAtM2Async();
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var storeA = Guid.NewGuid();
            var storeB = Guid.NewGuid();
            await SeedStoreAsync(conn, storeA, Guid.NewGuid().ToString("N")[..8]);
            await SeedStoreAsync(conn, storeB, Guid.NewGuid().ToString("N")[..8]);
            var orderB = await SeedOrderAsync(conn, storeB);
            await InsertCheckoutRequestAsync(
                conn, storeA, orderB, CheckoutRequestStatus.Completed, "m3-cross-store-existing");
        }

        Exception exception;
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            exception = await Assert.ThrowsAnyAsync<Exception>(
                () => db.GetService<IMigrator>().MigrateAsync(TargetMigration));
        }
        Assert.Equal(547, FindSqlException(exception)?.Number);

        await AssertM3NotRecordedAsync(database.TargetConnectionString);
        await using var verify = new SqlConnection(database.TargetConnectionString);
        await verify.OpenAsync();
        await AssertNoM3ArtifactsAsync(verify);
    }

    [Fact]
    public async Task Migration_M3_ForeignKeyAndConventionIndex_AreEnabledTrustedAndExact()
    {
        await using var database = await CreateDatabaseAtM2Async();
        await ApplyM3Async(database.TargetConnectionString);

        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();
        await AssertM3MetadataAsync(conn);
    }

    [Fact]
    public async Task Migration_M3_DownAndReUpgrade_Succeeds_AndPreservesRows()
    {
        await using var database = await CreateDatabaseAtM2Async();
        Guid checkoutId;
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var storeId = Guid.NewGuid();
            await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
            var orderId = await SeedOrderAsync(conn, storeId);
            checkoutId = await InsertCheckoutRequestAsync(
                conn, storeId, orderId, CheckoutRequestStatus.Completed, "m3-down-up-preserve");
        }

        await ApplyM3Async(database.TargetConnectionString);

        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }
        await AssertM3NotRecordedAsync(database.TargetConnectionString);

        await using (var afterDown = new SqlConnection(database.TargetConnectionString))
        {
            await afterDown.OpenAsync();
            await AssertNoM3ArtifactsAsync(afterDown);
            await using var countCmd = afterDown.CreateCommand();
            countCmd.CommandText = "SELECT COUNT(*) FROM dbo.CheckoutRequests WHERE Id = @Id;";
            countCmd.Parameters.AddWithValue("@Id", checkoutId);
            Assert.Equal(1, Convert.ToInt32(await countCmd.ExecuteScalarAsync()));
        }

        await ApplyM3Async(database.TargetConnectionString);
        await using var afterReUpgrade = new SqlConnection(database.TargetConnectionString);
        await afterReUpgrade.OpenAsync();
        await AssertM3MetadataAsync(afterReUpgrade);
    }

    [Fact]
    public async Task Migration_M3_RuntimeCrossStoreOrderReference_IsRejectedByForeignKey()
    {
        await using var database = await CreateDatabaseAtM2Async();
        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();

        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();
        await SeedStoreAsync(conn, storeA, Guid.NewGuid().ToString("N")[..8]);
        await SeedStoreAsync(conn, storeB, Guid.NewGuid().ToString("N")[..8]);
        var orderB = await SeedOrderAsync(conn, storeB);

        await ApplyM3Async(database.TargetConnectionString);

        var exception = await Assert.ThrowsAsync<SqlException>(
            () => InsertCheckoutRequestAsync(
                conn, storeA, orderB, CheckoutRequestStatus.Completed, "m3-runtime-cross-store"));
        Assert.Equal(547, exception.Number);
    }

    [Fact]
    public async Task Migration_M1_M2_M3_EndToEndChainSmokeTest_Succeeds()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains("20261201092545_WP04_AddCartItemProductForeignKey", applied);
            Assert.Contains(PreviousMigration, applied);
            Assert.Contains(TargetMigration, applied);
        }

        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();
        await AssertM3MetadataAsync(conn);
    }
}
