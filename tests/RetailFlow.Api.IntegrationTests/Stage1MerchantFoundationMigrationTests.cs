using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class Stage1MerchantFoundationMigrationTests
{
    private const string PreviousMigration = "20261226095715_AddStoreSuspensionKind";
    private const string TargetMigration = "20261228123539_AddMerchantAccountsAndStoreOwnership";
    private const string ExpectedAkName = "AK_Stores_MerchantAccountId_Id";
    private const string ExpectedFkName = "FK_Stores_MerchantAccounts_MerchantAccountId";

    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task<DisposableSqlTestDatabase> CreateDatabaseAtPreviousMigrationAsync()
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

    private static async Task SeedLegacyStoreAsync(
        SqlConnection conn,
        Guid storeId,
        string name,
        string slug,
        string contactEmail,
        short status,
        DateTimeOffset createdAtUtc)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, SuspensionKind, ContactEmail, CreatedAtUtc)
            VALUES (@Id, @Name, @Slug, 1, @Status, 0, @ContactEmail, @CreatedAtUtc);
            """;
        cmd.Parameters.AddWithValue("@Id", storeId);
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Slug", slug);
        cmd.Parameters.AddWithValue("@Status", status);
        cmd.Parameters.AddWithValue("@ContactEmail", contactEmail);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", createdAtUtc);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task MigrateUp_BackfillsDistinctMerchantAccounts_EnforcesConstraints_AndRollsBackCleanly()
    {
        await using var database = await CreateDatabaseAtPreviousMigrationAsync();

        var s1 = Guid.NewGuid();
        var s2 = Guid.NewGuid();
        var s3 = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            // Intentionally give s1 and s2 identical Name and ContactEmail to prove backfill never merges Stores.
            await SeedLegacyStoreAsync(conn, s1, "Shared Name", "stage1-a", "owner@example.com", 2, t0);
            await SeedLegacyStoreAsync(conn, s2, "Shared Name", "stage1-b", "owner@example.com", 1, t0.AddMinutes(5));
            await SeedLegacyStoreAsync(conn, s3, "Third Store", "stage1-c", "other@example.com", 2, t0.AddMinutes(10));
        }

        // Apply Stage 1 migration
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        // Verify schema, 1:1 distinct backfill, data preservation, and constraints
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();

            // Column must be NOT NULL
            await using (var nullCmd = conn.CreateCommand())
            {
                nullCmd.CommandText = """
                    SELECT is_nullable FROM sys.columns
                    WHERE object_id = OBJECT_ID('dbo.Stores') AND name = 'MerchantAccountId';
                    """;
                var isNullable = (bool)(await nullCmd.ExecuteScalarAsync())!;
                Assert.False(isNullable);
            }

            // Alternate key and FK must exist with expected names and NO_ACTION delete behavior
            await using (var akCmd = conn.CreateCommand())
            {
                akCmd.CommandText = """
                    SELECT COUNT(*) FROM sys.key_constraints
                    WHERE parent_object_id = OBJECT_ID('dbo.Stores') AND name = @Name AND type = 'UQ';
                    """;
                akCmd.Parameters.AddWithValue("@Name", ExpectedAkName);
                Assert.Equal(1, (int)(await akCmd.ExecuteScalarAsync())!);
            }

            await using (var fkCmd = conn.CreateCommand())
            {
                fkCmd.CommandText = """
                    SELECT delete_referential_action_desc FROM sys.foreign_keys
                    WHERE parent_object_id = OBJECT_ID('dbo.Stores') AND name = @Name;
                    """;
                fkCmd.Parameters.AddWithValue("@Name", ExpectedFkName);
                Assert.Equal("NO_ACTION", (string)(await fkCmd.ExecuteScalarAsync())!);
            }

            // Verify 3 distinct MerchantAccounts backfilled and original Store data preserved
            var storeRows = new List<(Guid StoreId, Guid AccountId, string Name, string Slug)>();
            await using (var readCmd = conn.CreateCommand())
            {
                readCmd.CommandText = """
                    SELECT s.Id, s.MerchantAccountId, s.Name, s.Slug
                    FROM dbo.Stores s
                    ORDER BY s.Slug;
                    """;
                await using var reader = await readCmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    storeRows.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3)));
                }
            }

            Assert.Equal(3, storeRows.Count);
            Assert.Equal(3, storeRows.Select(r => r.AccountId).Distinct().Count());
            Assert.DoesNotContain(storeRows, r => r.StoreId == r.AccountId);
            Assert.Contains(storeRows, r => r.StoreId == s1 && r.Name == "Shared Name" && r.Slug == "stage1-a");
            Assert.Contains(storeRows, r => r.StoreId == s2 && r.Name == "Shared Name" && r.Slug == "stage1-b");
            Assert.Contains(storeRows, r => r.StoreId == s3 && r.Name == "Third Store" && r.Slug == "stage1-c");

            await using (var countCmd = conn.CreateCommand())
            {
                countCmd.CommandText = "SELECT COUNT(*) FROM dbo.MerchantAccounts;";
                Assert.Equal(3, (int)(await countCmd.ExecuteScalarAsync())!);
            }

            // Invalid MerchantAccount.Status rejected by CHECK constraint
            var badStatusEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.MerchantAccounts (Id, Name, Status, CreatedAtUtc)
                    VALUES (@Id, 'Bad', 99, SYSUTCDATETIME());
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, badStatusEx.Number);

            // Store referencing nonexistent MerchantAccountId rejected by FK
            var badFkEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.Stores (Id, MerchantAccountId, Name, Slug, StoreType, Status, SuspensionKind, CreatedAtUtc)
                    VALUES (@Id, @AccountId, 'Orphan', 'orphan-slug', 1, 1, 0, SYSUTCDATETIME());
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@AccountId", Guid.NewGuid());
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, badFkEx.Number);

            // Deleting referenced MerchantAccount rejected by Restrict FK
            var restrictEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM dbo.MerchantAccounts WHERE Id = @Id;";
                cmd.Parameters.AddWithValue("@Id", storeRows[0].AccountId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, restrictEx.Number);
        }

        // Verify Stage 1 schema persistence using parameterized SQL for the historical Stage 1 columns
        // (avoids querying later-added columns such as Phase 2.2 FoundingOwnerMembershipId on the Stage 1 table).
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var explicitAccount = MerchantAccount.Create(Guid.NewGuid(), "EF Account", t0);
            var explicitStore = Store.Create(Guid.NewGuid(), explicitAccount.Id, "EF Store", "stage1-ef", StoreType.OnlineOnly, StoreStatus.Active, t0);
            var legacyStore = Store.Create(Guid.NewGuid(), "Legacy EF", "stage1-legacy-ef", StoreType.Physical, StoreStatus.PendingApproval, t0);

            foreach (var acct in new[] { (explicitAccount.Id, explicitAccount.Name, (short)explicitAccount.Status, explicitAccount.CreatedAtUtc), (legacyStore.MerchantAccountId, legacyStore.Name, (short)MerchantAccountStatus.Active, t0) })
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.MerchantAccounts (Id, Name, Status, CreatedAtUtc)
                    VALUES (@Id, @Name, @Status, @CreatedAtUtc);
                    """;
                cmd.Parameters.AddWithValue("@Id", acct.Item1);
                cmd.Parameters.AddWithValue("@Name", acct.Item2);
                cmd.Parameters.AddWithValue("@Status", acct.Item3);
                cmd.Parameters.AddWithValue("@CreatedAtUtc", acct.Item4);
                await cmd.ExecuteNonQueryAsync();
            }

            foreach (var st in new[] { explicitStore, legacyStore })
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.Stores (Id, MerchantAccountId, Name, Slug, StoreType, Status, SuspensionKind, CreatedAtUtc)
                    VALUES (@Id, @MerchantAccountId, @Name, @Slug, @StoreType, @Status, @SuspensionKind, @CreatedAtUtc);
                    """;
                cmd.Parameters.AddWithValue("@Id", st.Id);
                cmd.Parameters.AddWithValue("@MerchantAccountId", st.MerchantAccountId);
                cmd.Parameters.AddWithValue("@Name", st.Name);
                cmd.Parameters.AddWithValue("@Slug", st.Slug);
                cmd.Parameters.AddWithValue("@StoreType", (short)st.StoreType);
                cmd.Parameters.AddWithValue("@Status", (short)st.Status);
                cmd.Parameters.AddWithValue("@SuspensionKind", (short)st.SuspensionKind);
                cmd.Parameters.AddWithValue("@CreatedAtUtc", st.CreatedAtUtc);
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var acctCount = conn.CreateCommand())
            {
                acctCount.CommandText = "SELECT COUNT(*) FROM dbo.MerchantAccounts;";
                Assert.Equal(5, (int)(await acctCount.ExecuteScalarAsync())!);
            }

            await using (var storeCount = conn.CreateCommand())
            {
                storeCount.CommandText = "SELECT COUNT(*) FROM dbo.Stores;";
                Assert.Equal(5, (int)(await storeCount.ExecuteScalarAsync())!);
            }
        }

        // Roll back to previous migration and confirm original Stores remain intact
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();

            await using (var tableCmd = conn.CreateCommand())
            {
                tableCmd.CommandText = "SELECT OBJECT_ID('dbo.MerchantAccounts');";
                Assert.True(await tableCmd.ExecuteScalarAsync() is null or DBNull);
            }

            await using (var colCmd = conn.CreateCommand())
            {
                colCmd.CommandText = """
                    SELECT COUNT(*) FROM sys.columns
                    WHERE object_id = OBJECT_ID('dbo.Stores') AND name = 'MerchantAccountId';
                    """;
                Assert.Equal(0, (int)(await colCmd.ExecuteScalarAsync())!);
            }

            await using (var storeCountCmd = conn.CreateCommand())
            {
                storeCountCmd.CommandText = "SELECT COUNT(*) FROM dbo.Stores WHERE Id IN (@S1, @S2, @S3);";
                storeCountCmd.Parameters.AddWithValue("@S1", s1);
                storeCountCmd.Parameters.AddWithValue("@S2", s2);
                storeCountCmd.Parameters.AddWithValue("@S3", s3);
                Assert.Equal(3, (int)(await storeCountCmd.ExecuteScalarAsync())!);
            }
        }
    }
}
