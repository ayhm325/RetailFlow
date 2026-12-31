using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class WP03MigrationAndLifecycleTests
{
    private const string PreviousMigration = "20261201092545_WP04_AddCartItemProductForeignKey";
    private const string TargetMigration = "20261202081232_WP03_AddSessionAndUserForeignKeys";

    private const string ExpectedSessionUserFkName = "FK_SessionTickets_AspNetUsers_UserId";
    private const string ExpectedSessionStoreFkName = "FK_SessionTickets_Stores_StoreId";
    private const string ExpectedUserStoreFkName = "FK_AspNetUsers_Stores_StoreId";

    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task SeedStoreAsync(SqlConnection conn, Guid storeId, string slugSuffix)
    {
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc)
            VALUES (@Id, @Name, @Slug, 1, 2, @T0);
            """;
        cmd.Parameters.AddWithValue("@Id", storeId);
        cmd.Parameters.AddWithValue("@Name", $"Store {slugSuffix}");
        cmd.Parameters.AddWithValue("@Slug", $"store-{slugSuffix}");
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task InsertUserRawAsync(
        SqlConnection conn,
        Guid userId,
        Guid? storeId,
        string email)
    {
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var normalizedEmail = email.ToUpperInvariant();
        var userName = userId.ToString("N");
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.AspNetUsers (
                Id, StoreId, UserName, NormalizedUserName, Email, NormalizedEmail,
                EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp,
                PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount,
                DisplayName, IsActive, CreatedAtUtc, MfaEnrollmentStatus, MfaFailedAttempts)
            VALUES (
                @Id, @StoreId, @UserName, @NormalizedUserName, @Email, @NormalizedEmail,
                1, N'AQAAAAIAAYagAAAAEPlaceholderHash', @SecurityStamp, @ConcurrencyStamp,
                0, 0, 1, 0,
                N'Test User', 1, @T0, 0, 0);
            """;
        cmd.Parameters.AddWithValue("@Id", userId);
        cmd.Parameters.AddWithValue("@StoreId", (object?)storeId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@UserName", userName);
        cmd.Parameters.AddWithValue("@NormalizedUserName", userName.ToUpperInvariant());
        cmd.Parameters.AddWithValue("@Email", email);
        cmd.Parameters.AddWithValue("@NormalizedEmail", normalizedEmail);
        cmd.Parameters.AddWithValue("@SecurityStamp", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("@ConcurrencyStamp", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task InsertSessionTicketRawAsync(
        SqlConnection conn,
        string key,
        Guid userId,
        Guid? storeId)
    {
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var exp = t0.AddHours(4);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.SessionTickets (
                [Key], UserId, StoreId, Value, ExpiresAtUtc, LastSeenAtUtc, CreatedAtUtc, AbsoluteExpiresAtUtc)
            VALUES (
                @Key, @UserId, @StoreId, @Value, @ExpiresAtUtc, @LastSeenAtUtc, @CreatedAtUtc, @AbsoluteExpiresAtUtc);
            """;
        cmd.Parameters.AddWithValue("@Key", key);
        cmd.Parameters.AddWithValue("@UserId", userId);
        cmd.Parameters.AddWithValue("@StoreId", (object?)storeId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Value", new byte[] { 1, 2, 3, 4 });
        cmd.Parameters.AddWithValue("@ExpiresAtUtc", exp);
        cmd.Parameters.AddWithValue("@LastSeenAtUtc", t0);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", t0);
        cmd.Parameters.AddWithValue("@AbsoluteExpiresAtUtc", exp.AddHours(20));
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task AssignRoleByNameRawAsync(
        SqlConnection conn,
        Guid userId,
        string normalizedRoleName)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.AspNetUserRoles (UserId, RoleId)
            SELECT @UserId, r.Id
            FROM dbo.AspNetRoles r
            WHERE r.NormalizedName = @NormalizedRoleName;
            """;
        cmd.Parameters.AddWithValue("@UserId", userId);
        cmd.Parameters.AddWithValue("@NormalizedRoleName", normalizedRoleName);
        var inserted = await cmd.ExecuteNonQueryAsync();
        Assert.Equal(1, inserted);
    }

    private static async Task<int> CountOrphanSessionUserIdsAsync(SqlConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) AS OrphanSessionUserIds
            FROM SessionTickets AS st
            WHERE NOT EXISTS (
                SELECT 1
                FROM AspNetUsers AS u
                WHERE u.Id = st.UserId
            );
            """;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<int> CountInvalidSessionStoreIdsAsync(SqlConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) AS InvalidSessionStoreIds
            FROM SessionTickets AS st
            WHERE st.StoreId IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1
                  FROM Stores AS s
                  WHERE s.Id = st.StoreId
              );
            """;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<int> CountInvalidUserStoreIdsAsync(SqlConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) AS InvalidUserStoreIds
            FROM AspNetUsers AS u
            WHERE u.StoreId IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1
                  FROM Stores AS s
                  WHERE s.Id = u.StoreId
              );
            """;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task AssertNoM2ArtifactsAsync(SqlConnection conn, RetailFlowDbContext db)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.Contains(PreviousMigration, applied);
        Assert.DoesNotContain(TargetMigration, applied);

        await using (var fkCmd = conn.CreateCommand())
        {
            fkCmd.CommandText = """
                SELECT COUNT(*)
                FROM sys.foreign_keys
                WHERE name IN (@Fk1, @Fk2, @Fk3);
                """;
            fkCmd.Parameters.AddWithValue("@Fk1", ExpectedSessionUserFkName);
            fkCmd.Parameters.AddWithValue("@Fk2", ExpectedSessionStoreFkName);
            fkCmd.Parameters.AddWithValue("@Fk3", ExpectedUserStoreFkName);
            Assert.Equal(0, Convert.ToInt32(await fkCmd.ExecuteScalarAsync()));
        }

        await using (var idxCmd = conn.CreateCommand())
        {
            idxCmd.CommandText = """
                SELECT COUNT(*)
                FROM sys.indexes
                WHERE (object_id = OBJECT_ID(N'dbo.SessionTickets') AND name IN (N'IX_SessionTickets_UserId', N'IX_SessionTickets_StoreId'))
                   OR (object_id = OBJECT_ID(N'dbo.AspNetUsers') AND name = N'IX_AspNetUsers_StoreId');
                """;
            Assert.Equal(0, Convert.ToInt32(await idxCmd.ExecuteScalarAsync()));
        }

        await using (var usableCmd = conn.CreateCommand())
        {
            usableCmd.CommandText = "SELECT COUNT(*) FROM dbo.SessionTickets;";
            Assert.True(Convert.ToInt32(await usableCmd.ExecuteScalarAsync()) >= 0);
        }
    }

    private static async Task AssertM2CatalogMetadataAsync(SqlConnection conn)
    {
        var expectedFks = new[]
        {
            (Name: ExpectedSessionUserFkName, ChildTable: "SessionTickets", ParentTable: "AspNetUsers", ChildCol: "UserId", ParentCol: "Id", DeleteAction: "CASCADE"),
            (Name: ExpectedSessionStoreFkName, ChildTable: "SessionTickets", ParentTable: "Stores", ChildCol: "StoreId", ParentCol: "Id", DeleteAction: "NO_ACTION"),
            (Name: ExpectedUserStoreFkName, ChildTable: "AspNetUsers", ParentTable: "Stores", ChildCol: "StoreId", ParentCol: "Id", DeleteAction: "NO_ACTION")
        };

        await using (var countCmd = conn.CreateCommand())
        {
            countCmd.CommandText = """
                SELECT COUNT(*)
                FROM sys.foreign_keys
                WHERE name IN (@Fk1, @Fk2, @Fk3);
                """;
            countCmd.Parameters.AddWithValue("@Fk1", ExpectedSessionUserFkName);
            countCmd.Parameters.AddWithValue("@Fk2", ExpectedSessionStoreFkName);
            countCmd.Parameters.AddWithValue("@Fk3", ExpectedUserStoreFkName);
            Assert.Equal(3, Convert.ToInt32(await countCmd.ExecuteScalarAsync()));
        }

        foreach (var expected in expectedFks)
        {
            await using (var fkCmd = conn.CreateCommand())
            {
                fkCmd.CommandText = """
                    SELECT fk.is_disabled,
                           fk.is_not_trusted,
                           fk.delete_referential_action_desc,
                           OBJECT_NAME(fk.parent_object_id) AS child_table,
                           OBJECT_NAME(fk.referenced_object_id) AS parent_table
                    FROM sys.foreign_keys fk
                    WHERE fk.name = @FkName;
                    """;
                fkCmd.Parameters.AddWithValue("@FkName", expected.Name);
                await using var r = await fkCmd.ExecuteReaderAsync();
                Assert.True(await r.ReadAsync(), $"Missing FK {expected.Name}");
                Assert.False(r.GetBoolean(0));
                Assert.False(r.GetBoolean(1));
                Assert.Equal(expected.DeleteAction, r.GetString(2));
                Assert.Equal(expected.ChildTable, r.GetString(3));
                Assert.Equal(expected.ParentTable, r.GetString(4));
            }

            var pairs = new List<(string ChildCol, string ParentCol)>();
            await using (var colCmd = conn.CreateCommand())
            {
                colCmd.CommandText = """
                    SELECT pc.name, rc.name
                    FROM sys.foreign_key_columns fkc
                    JOIN sys.foreign_keys fk ON fk.object_id = fkc.constraint_object_id
                    JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
                    JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
                    WHERE fk.name = @FkName
                    ORDER BY fkc.constraint_column_id;
                    """;
                colCmd.Parameters.AddWithValue("@FkName", expected.Name);
                await using var cr = await colCmd.ExecuteReaderAsync();
                while (await cr.ReadAsync())
                {
                    pairs.Add((cr.GetString(0), cr.GetString(1)));
                }
            }
            Assert.Equal([(expected.ChildCol, expected.ParentCol)], pairs);
        }

        // Verify SessionTickets indexes
        foreach (var (idxName, colName) in new[] { ("IX_SessionTickets_UserId", "UserId"), ("IX_SessionTickets_StoreId", "StoreId") })
        {
            var idxCols = new List<string>();
            await using var idxCmd = conn.CreateCommand();
            idxCmd.CommandText = """
                SELECT c.name
                FROM sys.indexes i
                JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'dbo.SessionTickets')
                  AND i.name = @IdxName
                  AND i.is_unique = 0
                ORDER BY ic.key_ordinal;
                """;
            idxCmd.Parameters.AddWithValue("@IdxName", idxName);
            await using var r = await idxCmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                idxCols.Add(r.GetString(0));
            }
            Assert.Equal([colName], idxCols);
        }

        // Verify no redundant standalone AspNetUsers.StoreId index, and composite filtered index preserved
        await using (var userIdxCmd = conn.CreateCommand())
        {
            userIdxCmd.CommandText = """
                SELECT i.name
                FROM sys.indexes i
                WHERE i.object_id = OBJECT_ID(N'dbo.AspNetUsers')
                  AND i.name IN (N'UX_AspNetUsers_StoreId_NormalizedEmail', N'UX_AspNetUsers_Platform_NormalizedEmail', N'IX_AspNetUsers_StoreId');
                """;
            var userIndexes = new List<string>();
            await using var r = await userIdxCmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                userIndexes.Add(r.GetString(0));
            }
            Assert.Contains("UX_AspNetUsers_StoreId_NormalizedEmail", userIndexes);
            Assert.Contains("UX_AspNetUsers_Platform_NormalizedEmail", userIndexes);
            Assert.DoesNotContain("IX_AspNetUsers_StoreId", userIndexes);
        }
    }

    [Fact]
    public void RuntimeModel_SessionTicket_HasUserAndStoreForeignKeysAndExpectedIndexes()
    {
        using var db = CreateDbContext("Server=localhost;Database=RetailFlowModelCheck;Integrated Security=True;TrustServerCertificate=True");
        var sessionTicket = db.Model.FindEntityType(typeof(SessionTicket));
        Assert.NotNull(sessionTicket);

        var userFk = sessionTicket.GetForeignKeys().SingleOrDefault(x => x.GetConstraintName() == ExpectedSessionUserFkName);
        Assert.NotNull(userFk);
        Assert.Equal(typeof(RetailFlowIdentityUser), userFk.PrincipalEntityType.ClrType);
        Assert.Equal(["UserId"], userFk.Properties.Select(p => p.Name).ToArray());
        Assert.Equal(["Id"], userFk.PrincipalKey.Properties.Select(p => p.Name).ToArray());
        Assert.True(userFk.IsRequired);
        Assert.Equal(DeleteBehavior.Cascade, userFk.DeleteBehavior);

        var storeFk = sessionTicket.GetForeignKeys().SingleOrDefault(x => x.GetConstraintName() == ExpectedSessionStoreFkName);
        Assert.NotNull(storeFk);
        Assert.Equal(typeof(Store), storeFk.PrincipalEntityType.ClrType);
        Assert.Equal(["StoreId"], storeFk.Properties.Select(p => p.Name).ToArray());
        Assert.Equal(["Id"], storeFk.PrincipalKey.Properties.Select(p => p.Name).ToArray());
        Assert.False(storeFk.IsRequired);
        Assert.Equal(DeleteBehavior.NoAction, storeFk.DeleteBehavior);

        var indexes = sessionTicket.GetIndexes().ToList();
        var userIndex = indexes.SingleOrDefault(i => i.GetDatabaseName() == "IX_SessionTickets_UserId");
        Assert.NotNull(userIndex);
        Assert.False(userIndex.IsUnique);
        Assert.Equal(["UserId"], userIndex.Properties.Select(p => p.Name).ToArray());

        var storeIndex = indexes.SingleOrDefault(i => i.GetDatabaseName() == "IX_SessionTickets_StoreId");
        Assert.NotNull(storeIndex);
        Assert.False(storeIndex.IsUnique);
        Assert.Equal(["StoreId"], storeIndex.Properties.Select(p => p.Name).ToArray());

        Assert.Contains(indexes, i => i.GetDatabaseName() == "IX_SessionTickets_ExpiresAtUtc");
        Assert.Contains(indexes, i => i.GetDatabaseName() == "IX_SessionTickets_AbsoluteExpiresAtUtc");

        var merchantAccountIndex = indexes.SingleOrDefault(i => i.GetDatabaseName() == "IX_SessionTickets_MerchantAccountId");
        Assert.NotNull(merchantAccountIndex);
        Assert.False(merchantAccountIndex.IsUnique);
        Assert.Equal(["MerchantAccountId"], merchantAccountIndex.Properties.Select(p => p.Name).ToArray());

        Assert.Equal(5, indexes.Count);
    }

    [Fact]
    public void RuntimeModel_RetailFlowIdentityUser_HasStoreForeignKeyAndNoRedundantStoreIdIndex()
    {
        using var db = CreateDbContext("Server=localhost;Database=RetailFlowModelCheck;Integrated Security=True;TrustServerCertificate=True");
        var identityUser = db.Model.FindEntityType(typeof(RetailFlowIdentityUser));
        Assert.NotNull(identityUser);

        var storeFk = identityUser.GetForeignKeys().SingleOrDefault(x => x.GetConstraintName() == ExpectedUserStoreFkName);
        Assert.NotNull(storeFk);
        Assert.Equal(typeof(Store), storeFk.PrincipalEntityType.ClrType);
        Assert.Equal(["StoreId"], storeFk.Properties.Select(p => p.Name).ToArray());
        Assert.Equal(["Id"], storeFk.PrincipalKey.Properties.Select(p => p.Name).ToArray());
        Assert.False(storeFk.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, storeFk.DeleteBehavior);

        var indexes = identityUser.GetIndexes().ToList();
        var indexNames = indexes.Select(i => i.GetDatabaseName()).ToList();
        var scopedEmailIndex = indexes.SingleOrDefault(i => i.GetDatabaseName() == "UX_AspNetUsers_StoreId_Category_NormalizedEmail");
        Assert.NotNull(scopedEmailIndex);
        Assert.True(scopedEmailIndex.IsUnique);
        Assert.Equal(["StoreId", "IdentityCategory", "NormalizedEmail"], scopedEmailIndex.Properties.Select(p => p.Name).ToArray());
        Assert.Equal("[StoreId] IS NOT NULL", scopedEmailIndex.GetFilter());
        Assert.Contains("UX_AspNetUsers_Platform_NormalizedEmail", indexNames);
        Assert.DoesNotContain("IX_AspNetUsers_StoreId", indexNames);
    }

    // 55
    [Fact]
    public async Task Migration_M2_UpgradeFromPreviousMigration_Succeeds()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            var preApplied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains(PreviousMigration, preApplied);
            Assert.DoesNotContain(TargetMigration, preApplied);
        }

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains(PreviousMigration, applied);
            Assert.Contains(TargetMigration, applied);
        }
    }

    // 56
    [Fact]
    public async Task Migration_M2_WithPlatformAdminNullableStoreId_Succeeds()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        var adminId = Guid.NewGuid();
        var ticketKey = $"ticket-platform-{Guid.NewGuid():N}";
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await InsertUserRawAsync(conn, adminId, null, $"admin-{Guid.NewGuid():N}@retailflow.test");
            await AssignRoleByNameRawAsync(conn, adminId, "PLATFORMADMIN");
            await InsertSessionTicketRawAsync(conn, ticketKey, adminId, null);

            Assert.Equal(0, await CountOrphanSessionUserIdsAsync(conn));
            Assert.Equal(0, await CountInvalidSessionStoreIdsAsync(conn));
            Assert.Equal(0, await CountInvalidUserStoreIdsAsync(conn));
        }

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
            Assert.Contains(TargetMigration, await db.Database.GetAppliedMigrationsAsync());
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT u.Id, u.StoreId, st.[Key], st.StoreId, ar.Name
                FROM dbo.AspNetUsers u
                JOIN dbo.AspNetUserRoles ur ON ur.UserId = u.Id
                JOIN dbo.AspNetRoles ar ON ar.Id = ur.RoleId
                JOIN dbo.SessionTickets st ON st.UserId = u.Id
                WHERE u.Id = @UserId AND st.[Key] = @Key;
                """;
            cmd.Parameters.AddWithValue("@UserId", adminId);
            cmd.Parameters.AddWithValue("@Key", ticketKey);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(adminId, r.GetGuid(0));
            Assert.True(r.IsDBNull(1));
            Assert.Equal(ticketKey, r.GetString(2));
            Assert.True(r.IsDBNull(3));
            Assert.Equal("PlatformAdmin", r.GetString(4));
        }
    }

    // 57
    [Fact]
    public async Task Migration_M2_WithStoreScopedUsersAndSessionTickets_Succeeds()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var ticketKey = $"ticket-store-{Guid.NewGuid():N}";
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
            await InsertUserRawAsync(conn, userId, storeId, $"customer-{Guid.NewGuid():N}@retailflow.test");
            await InsertSessionTicketRawAsync(conn, ticketKey, userId, storeId);

            Assert.Equal(0, await CountOrphanSessionUserIdsAsync(conn));
            Assert.Equal(0, await CountInvalidSessionStoreIdsAsync(conn));
            Assert.Equal(0, await CountInvalidUserStoreIdsAsync(conn));
        }

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
            Assert.Contains(TargetMigration, await db.Database.GetAppliedMigrationsAsync());
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT u.StoreId, st.StoreId
                FROM dbo.AspNetUsers u
                JOIN dbo.SessionTickets st ON st.UserId = u.Id
                WHERE u.Id = @UserId AND st.[Key] = @Key;
                """;
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.Parameters.AddWithValue("@Key", ticketKey);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(storeId, r.GetGuid(0));
            Assert.Equal(storeId, r.GetGuid(1));
        }
    }

    // 58
    [Fact]
    public async Task Migration_M2_AddConstraint_WithOrphanSessionTicketUserId_FailsWithSql547()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        var storeId = Guid.NewGuid();
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
            await InsertSessionTicketRawAsync(conn, $"orphan-user-{Guid.NewGuid():N}", Guid.NewGuid(), storeId);
            Assert.Equal(1, await CountOrphanSessionUserIdsAsync(conn));
            Assert.Equal(0, await CountInvalidSessionStoreIdsAsync(conn));
            Assert.Equal(0, await CountInvalidUserStoreIdsAsync(conn));
        }

        await using (var db = CreateDbContext(connStr))
        {
            var ex = await Assert.ThrowsAsync<SqlException>(() =>
                db.GetService<IMigrator>().MigrateAsync(TargetMigration));
            Assert.Equal(547, ex.Number);
            Assert.Contains(ExpectedSessionUserFkName, ex.Message, StringComparison.Ordinal);

            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();
            await AssertNoM2ArtifactsAsync(conn, db);
        }
    }

    // 59
    [Fact]
    public async Task Migration_M2_AddConstraint_WithInvalidAspNetUsersStoreId_FailsWithSql547()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        var missingStoreId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await InsertUserRawAsync(conn, userId, missingStoreId, $"orphan-store-{Guid.NewGuid():N}@retailflow.test");
            Assert.Equal(0, await CountOrphanSessionUserIdsAsync(conn));
            Assert.Equal(0, await CountInvalidSessionStoreIdsAsync(conn));
            Assert.Equal(1, await CountInvalidUserStoreIdsAsync(conn));
        }

        await using (var db = CreateDbContext(connStr))
        {
            var ex = await Assert.ThrowsAsync<SqlException>(() =>
                db.GetService<IMigrator>().MigrateAsync(TargetMigration));
            Assert.Equal(547, ex.Number);
            Assert.Contains(ExpectedUserStoreFkName, ex.Message, StringComparison.Ordinal);

            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();
            await AssertNoM2ArtifactsAsync(conn, db);
        }
    }

    // 60
    [Fact]
    public async Task Migration_M2_AddConstraint_WithInvalidSessionTicketStoreId_FailsWithSql547()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        var validStoreId = Guid.NewGuid();
        var invalidStoreId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await SeedStoreAsync(conn, validStoreId, Guid.NewGuid().ToString("N")[..8]);
            await InsertUserRawAsync(conn, userId, validStoreId, $"valid-user-{Guid.NewGuid():N}@retailflow.test");
            await InsertSessionTicketRawAsync(conn, $"invalid-store-{Guid.NewGuid():N}", userId, invalidStoreId);
            Assert.Equal(0, await CountOrphanSessionUserIdsAsync(conn));
            Assert.Equal(1, await CountInvalidSessionStoreIdsAsync(conn));
            Assert.Equal(0, await CountInvalidUserStoreIdsAsync(conn));
        }

        await using (var db = CreateDbContext(connStr))
        {
            var ex = await Assert.ThrowsAsync<SqlException>(() =>
                db.GetService<IMigrator>().MigrateAsync(TargetMigration));
            Assert.Equal(547, ex.Number);
            Assert.Contains(ExpectedSessionStoreFkName, ex.Message, StringComparison.Ordinal);

            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();
            await AssertNoM2ArtifactsAsync(conn, db);
        }
    }

    // 61
    [Fact]
    public async Task Migration_M2_UserHardDelete_CascadesToSessionTickets()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        var storeId = Guid.NewGuid();
        var targetUserId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var targetTicket1 = $"target-1-{Guid.NewGuid():N}";
        var targetTicket2 = $"target-2-{Guid.NewGuid():N}";
        var otherTicket = $"other-1-{Guid.NewGuid():N}";

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
            await InsertUserRawAsync(conn, targetUserId, storeId, $"target-{Guid.NewGuid():N}@retailflow.test");
            await InsertUserRawAsync(conn, otherUserId, storeId, $"other-{Guid.NewGuid():N}@retailflow.test");
            await InsertSessionTicketRawAsync(conn, targetTicket1, targetUserId, storeId);
            await InsertSessionTicketRawAsync(conn, targetTicket2, targetUserId, storeId);
            await InsertSessionTicketRawAsync(conn, otherTicket, otherUserId, storeId);

            // Direct SQL DELETE exercising actual SQL Server ON DELETE CASCADE FK
            await using (var delCmd = conn.CreateCommand())
            {
                delCmd.CommandText = "DELETE FROM dbo.AspNetUsers WHERE Id = @UserId;";
                delCmd.Parameters.AddWithValue("@UserId", targetUserId);
                var deletedUsers = await delCmd.ExecuteNonQueryAsync();
                Assert.Equal(1, deletedUsers);
            }

            await using (var checkTargetCmd = conn.CreateCommand())
            {
                checkTargetCmd.CommandText = "SELECT COUNT(*) FROM dbo.SessionTickets WHERE UserId = @UserId;";
                checkTargetCmd.Parameters.AddWithValue("@UserId", targetUserId);
                Assert.Equal(0, Convert.ToInt32(await checkTargetCmd.ExecuteScalarAsync()));
            }

            await using (var checkOtherUserCmd = conn.CreateCommand())
            {
                checkOtherUserCmd.CommandText = "SELECT COUNT(*) FROM dbo.AspNetUsers WHERE Id = @UserId;";
                checkOtherUserCmd.Parameters.AddWithValue("@UserId", otherUserId);
                Assert.Equal(1, Convert.ToInt32(await checkOtherUserCmd.ExecuteScalarAsync()));
            }

            await using (var checkOtherTicketCmd = conn.CreateCommand())
            {
                checkOtherTicketCmd.CommandText = "SELECT COUNT(*) FROM dbo.SessionTickets WHERE [Key] = @Key;";
                checkOtherTicketCmd.Parameters.AddWithValue("@Key", otherTicket);
                Assert.Equal(1, Convert.ToInt32(await checkOtherTicketCmd.ExecuteScalarAsync()));
            }
        }
    }

    // 62
    [Fact]
    public async Task Migration_M2_AllThreeForeignKeys_AreEnabledAndTrusted()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        await AssertM2CatalogMetadataAsync(conn);
    }

    // 63
    [Fact]
    public async Task Migration_M2_DownAndReUpgrade_Succeeds()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var ticketKey = $"roundtrip-{Guid.NewGuid():N}";
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await SeedStoreAsync(conn, storeId, Guid.NewGuid().ToString("N")[..8]);
            await InsertUserRawAsync(conn, userId, storeId, $"rt-{Guid.NewGuid():N}@retailflow.test");
            await InsertSessionTicketRawAsync(conn, ticketKey, userId, storeId);
        }

        // Downgrade M2 -> M1
        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);

            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();
            await AssertNoM2ArtifactsAsync(conn, db);

            await using var dataCmd = conn.CreateCommand();
            dataCmd.CommandText = "SELECT COUNT(*) FROM dbo.SessionTickets WHERE [Key] = @Key;";
            dataCmd.Parameters.AddWithValue("@Key", ticketKey);
            Assert.Equal(1, Convert.ToInt32(await dataCmd.ExecuteScalarAsync()));
        }

        // Re-upgrade M1 -> M2
        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
            Assert.Contains(TargetMigration, await db.Database.GetAppliedMigrationsAsync());

            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();
            await AssertM2CatalogMetadataAsync(conn);

            await using var dataCmd = conn.CreateCommand();
            dataCmd.CommandText = "SELECT COUNT(*) FROM dbo.SessionTickets WHERE [Key] = @Key;";
            dataCmd.Parameters.AddWithValue("@Key", ticketKey);
            Assert.Equal(1, Convert.ToInt32(await dataCmd.ExecuteScalarAsync()));
        }
    }
}
