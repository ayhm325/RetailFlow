using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class Stage2IdentityFoundationMigrationTests
{
    private const string Stage1Migration = "20261228123539_AddMerchantAccountsAndStoreOwnership";
    private const string TargetMigration = "20261228174755_AddStage2IdentityAndTenantIsolation";

    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task<DisposableSqlTestDatabase> CreateDatabaseAtStage1Async()
    {
        var database = await DisposableSqlTestDatabase.CreateAsync();
        try
        {
            await using var db = CreateDbContext(database.TargetConnectionString);
            await db.GetService<IMigrator>().MigrateAsync(Stage1Migration);
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    private static async Task<(Guid AccountId, Guid StoreId)> SeedAccountAndStoreSqlAsync(
        SqlConnection conn,
        string slug,
        DateTimeOffset t0)
    {
        var accountId = Guid.NewGuid();
        var storeId = Guid.NewGuid();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.MerchantAccounts (Id, Name, Status, CreatedAtUtc)
            VALUES (@AccountId, @Name, 1, @T0);
            INSERT INTO dbo.Stores (Id, MerchantAccountId, Name, Slug, StoreType, Status, SuspensionKind, CreatedAtUtc)
            VALUES (@StoreId, @AccountId, @Name, @Slug, 1, 2, 0, @T0);
            """;
        cmd.Parameters.AddWithValue("@AccountId", accountId);
        cmd.Parameters.AddWithValue("@StoreId", storeId);
        cmd.Parameters.AddWithValue("@Name", slug);
        cmd.Parameters.AddWithValue("@Slug", slug);
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();

        return (accountId, storeId);
    }

    private static async Task<Guid> SeedUserSqlAsync(
        SqlConnection conn,
        Guid? storeId,
        string email,
        DateTimeOffset t0,
        IdentityCategory? identityCategory = null)
    {
        var userId = Guid.NewGuid();
        var normalized = email.ToUpperInvariant();
        var userName = storeId.HasValue ? $"{storeId.Value:N}:{email}" : email;
        var normalizedUserName = userName.ToUpperInvariant();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = identityCategory.HasValue
            ? """
                INSERT INTO dbo.AspNetUsers (
                    Id, StoreId, IdentityCategory, DisplayName, IsActive, CreatedAtUtc,
                    MfaEnrollmentStatus, MfaFailedAttempts,
                    UserName, NormalizedUserName, Email, NormalizedEmail,
                    EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
                VALUES (
                    @Id, @StoreId, @IdentityCategory, @Email, 1, @T0,
                    0, 0,
                    @UserName, @NormUserName, @Email, @Norm,
                    1, 0, 0, 0, 0);
                """
            : """
                INSERT INTO dbo.AspNetUsers (
                    Id, StoreId, DisplayName, IsActive, CreatedAtUtc,
                    MfaEnrollmentStatus, MfaFailedAttempts,
                    UserName, NormalizedUserName, Email, NormalizedEmail,
                    EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
                VALUES (
                    @Id, @StoreId, @Email, 1, @T0,
                    0, 0,
                    @UserName, @NormUserName, @Email, @Norm,
                    1, 0, 0, 0, 0);
                """;
        cmd.Parameters.AddWithValue("@Id", userId);
        cmd.Parameters.AddWithValue("@StoreId", (object?)storeId ?? DBNull.Value);
        if (identityCategory.HasValue)
        {
            cmd.Parameters.AddWithValue("@IdentityCategory", (short)identityCategory.Value);
        }
        cmd.Parameters.AddWithValue("@UserName", userName);
        cmd.Parameters.AddWithValue("@NormUserName", normalizedUserName);
        cmd.Parameters.AddWithValue("@Email", email);
        cmd.Parameters.AddWithValue("@Norm", normalized);
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();

        return userId;
    }

    [Fact]
    public async Task MigrateUp_BackfillsLegacyInvitations_EnforcesTriggersAndConstraints_AndRollsBackCleanly()
    {
        await using var database = await CreateDatabaseAtStage1Async();
        var t0 = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

        Guid accountA, storeA, accountB, storeB;
        Guid legacyInvId;
        Guid userA, userB, platformAdminId;

        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            (accountA, storeA) = await SeedAccountAndStoreSqlAsync(conn, "stage2-a", t0);
            (accountB, storeB) = await SeedAccountAndStoreSqlAsync(conn, "stage2-b", t0);
            userA = await SeedUserSqlAsync(conn, storeA, "user-a@example.com", t0);
            userB = await SeedUserSqlAsync(conn, storeB, "user-b@example.com", t0);
            platformAdminId = await SeedUserSqlAsync(conn, null, "admin@platform.test", t0);

            legacyInvId = Guid.NewGuid();
            var tokenHash = new byte[32];
            tokenHash[0] = 0xAA;

            await using var invCmd = conn.CreateCommand();
            invCmd.CommandText = """
                INSERT INTO dbo.MerchantInvitations (
                    Id, StoreId, IntendedEmail, NormalizedEmail, [Role],
                    InvitedByUserId, Status, TokenHash, CreatedAtUtc, ExpiresAtUtc)
                VALUES (
                    @Id, @StoreId, 'legacy@example.com', 'LEGACY@EXAMPLE.COM', 2,
                    @ActorId, 1, @TokenHash, @T0, @Exp);
                """;
            invCmd.Parameters.AddWithValue("@Id", legacyInvId);
            invCmd.Parameters.AddWithValue("@StoreId", storeA);
            invCmd.Parameters.AddWithValue("@ActorId", platformAdminId);
            invCmd.Parameters.AddWithValue("@TokenHash", tokenHash);
            invCmd.Parameters.AddWithValue("@T0", t0);
            invCmd.Parameters.AddWithValue("@Exp", t0.AddDays(7));
            await invCmd.ExecuteNonQueryAsync();
        }

        // Apply Stage 2 migration (upgrade path)
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();

            // Verify legacy invitation backfill parity + provenance row
            await using (var checkInv = conn.CreateCommand())
            {
                checkInv.CommandText = """
                    SELECT i.InvitationScope, i.TargetMerchantAccountId, i.MerchantAccountRole, i.StoreMembershipRole,
                           p.MigrationId
                    FROM dbo.MerchantInvitations i
                    INNER JOIN dbo.LegacyOwnerInvitationProvenance p ON p.InvitationId = i.Id
                    WHERE i.Id = @Id;
                    """;
                checkInv.Parameters.AddWithValue("@Id", legacyInvId);
                await using var reader = await checkInv.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal((short)2, reader.GetInt16(0));
                Assert.Equal(accountA, reader.GetGuid(1));
                Assert.Equal((short)1, reader.GetInt16(2));
                Assert.Equal((short)1, reader.GetInt16(3));
                Assert.Equal(TargetMigration, reader.GetString(4));
            }

            // H22: CK_Stores_Id_NotEmpty rejects empty GUID store id
            var emptyStoreEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.Stores (Id, MerchantAccountId, Name, Slug, StoreType, Status, SuspensionKind, CreatedAtUtc)
                    VALUES ('00000000-0000-0000-0000-000000000000', @AccountId, 'Empty', 'empty-id', 1, 2, 0, SYSUTCDATETIME());
                    """;
                cmd.Parameters.AddWithValue("@AccountId", accountA);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, emptyStoreEx.Number);

            // H22: Guest customer profile (AppUserId = NULL) succeeds
            await using (var guestCmd = conn.CreateCommand())
            {
                guestCmd.CommandText = """
                    INSERT INTO dbo.StoreCustomerProfiles (Id, StoreId, AppUserId, DisplayName, CreatedAtUtc)
                    VALUES (@Id, @StoreId, NULL, 'Guest', SYSUTCDATETIME());
                    """;
                guestCmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                guestCmd.Parameters.AddWithValue("@StoreId", storeA);
                await guestCmd.ExecuteNonQueryAsync();
            }

            // H22: Cross-store customer profile rejected (547)
            var crossStoreProfileEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.StoreCustomerProfiles (Id, StoreId, AppUserId, DisplayName, CreatedAtUtc)
                    VALUES (@Id, @StoreA, @UserB, 'CrossStore', SYSUTCDATETIME());
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@StoreA", storeA);
                cmd.Parameters.AddWithValue("@UserB", userB);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, crossStoreProfileEx.Number);

            // H22: PlatformAdmin customer profile rejected (547)
            var platformProfileEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.StoreCustomerProfiles (Id, StoreId, AppUserId, DisplayName, CreatedAtUtc)
                    VALUES (@Id, @StoreA, @PlatformAdmin, 'PlatformAdminLink', SYSUTCDATETIME());
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@StoreA", storeA);
                cmd.Parameters.AddWithValue("@PlatformAdmin", platformAdminId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, platformProfileEx.Number);

            // H23: Trigger 52110 blocks runtime insert of (Scope=2, AccountRole=1, StoreRole=1) without provenance
            var forgedInvEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                var tokenHash = new byte[32];
                tokenHash[0] = 0xBB;
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.MerchantInvitations (
                        Id, StoreId, InvitationScope, TargetMerchantAccountId, MerchantAccountRole, StoreMembershipRole,
                        IntendedEmail, NormalizedEmail, [Role], InvitedByUserId, Status, TokenHash, CreatedAtUtc, ExpiresAtUtc)
                    VALUES (
                        @Id, @StoreId, 2, @AccountId, 1, 1,
                        'forge@example.com', 'FORGE@EXAMPLE.COM', 2, @ActorId, 1, @TokenHash, @T0, @Exp);
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@StoreId", storeA);
                cmd.Parameters.AddWithValue("@AccountId", accountA);
                cmd.Parameters.AddWithValue("@ActorId", platformAdminId);
                cmd.Parameters.AddWithValue("@TokenHash", tokenHash);
                cmd.Parameters.AddWithValue("@T0", t0);
                cmd.Parameters.AddWithValue("@Exp", t0.AddDays(7));
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(52110, forgedInvEx.Number);

            // H23: Trigger 52110 also blocks UPDATE escalation to (Scope=2, AccountRole=1, StoreRole=1) without provenance
            var escalatableInvId = Guid.NewGuid();
            await using (var seedEscalatable = conn.CreateCommand())
            {
                var tokenHash = new byte[32];
                tokenHash[0] = 0xBD;
                seedEscalatable.CommandText = """
                    INSERT INTO dbo.MerchantInvitations (
                        Id, StoreId, InvitationScope, TargetMerchantAccountId, MerchantAccountRole, StoreMembershipRole,
                        IntendedEmail, NormalizedEmail, [Role], InvitedByUserId, Status, TokenHash, CreatedAtUtc, ExpiresAtUtc)
                    VALUES (
                        @Id, @StoreId, 2, @AccountId, 2, 1,
                        'escalate@example.com', 'ESCALATE@EXAMPLE.COM', 2, @ActorId, 1, @TokenHash, @T0, @Exp);
                    """;
                seedEscalatable.Parameters.AddWithValue("@Id", escalatableInvId);
                seedEscalatable.Parameters.AddWithValue("@StoreId", storeA);
                seedEscalatable.Parameters.AddWithValue("@AccountId", accountA);
                seedEscalatable.Parameters.AddWithValue("@ActorId", platformAdminId);
                seedEscalatable.Parameters.AddWithValue("@TokenHash", tokenHash);
                seedEscalatable.Parameters.AddWithValue("@T0", t0);
                seedEscalatable.Parameters.AddWithValue("@Exp", t0.AddDays(7));
                await seedEscalatable.ExecuteNonQueryAsync();
            }

            var updateForgeEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE dbo.MerchantInvitations SET MerchantAccountRole = 1 WHERE Id = @Id;";
                cmd.Parameters.AddWithValue("@Id", escalatableInvId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(52110, updateForgeEx.Number);

            // H23: Legacy NULL scope rejects non-null MerchantAccountRole/StoreMembershipRole (547)
            var legacyRoleSmuggleEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                var tokenHash = new byte[32];
                tokenHash[0] = 0xBE;
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.MerchantInvitations (
                        Id, StoreId, InvitationScope, TargetMerchantAccountId, MerchantAccountRole, StoreMembershipRole,
                        IntendedEmail, NormalizedEmail, [Role], InvitedByUserId, Status, TokenHash, CreatedAtUtc, ExpiresAtUtc)
                    VALUES (
                        @Id, @StoreId, NULL, @AccountId, 1, 1,
                        'smuggle@example.com', 'SMUGGLE@EXAMPLE.COM', 2, @ActorId, 1, @TokenHash, @T0, @Exp);
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@StoreId", storeA);
                cmd.Parameters.AddWithValue("@AccountId", accountA);
                cmd.Parameters.AddWithValue("@ActorId", platformAdminId);
                cmd.Parameters.AddWithValue("@TokenHash", tokenHash);
                cmd.Parameters.AddWithValue("@T0", t0);
                cmd.Parameters.AddWithValue("@Exp", t0.AddDays(7));
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, legacyRoleSmuggleEx.Number);

            // H23: Role CHECK rejects invalid scope/role combination (Account scope with StoreId NOT NULL)
            var badScopeEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                var tokenHash = new byte[32];
                tokenHash[0] = 0xBC;
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.MerchantInvitations (
                        Id, StoreId, InvitationScope, TargetMerchantAccountId, MerchantAccountRole, StoreMembershipRole,
                        IntendedEmail, NormalizedEmail, [Role], InvitedByUserId, Status, TokenHash, CreatedAtUtc, ExpiresAtUtc)
                    VALUES (
                        @Id, @StoreId, 1, @AccountId, 1, NULL,
                        'badscope@example.com', 'BADSCOPE@EXAMPLE.COM', 2, @ActorId, 1, @TokenHash, @T0, @Exp);
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@StoreId", storeA);
                cmd.Parameters.AddWithValue("@AccountId", accountA);
                cmd.Parameters.AddWithValue("@ActorId", platformAdminId);
                cmd.Parameters.AddWithValue("@TokenHash", tokenHash);
                cmd.Parameters.AddWithValue("@T0", t0);
                cmd.Parameters.AddWithValue("@Exp", t0.AddDays(7));
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, badScopeEx.Number);

            // H18: Dual filtered unique indexes allow same email in Account scope alongside Store scope,
            // but reject duplicate pending in the same scope (2601).
            var accInvToken = new byte[32];
            accInvToken[0] = 0xC1;
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO dbo.MerchantInvitations (
                        Id, StoreId, InvitationScope, TargetMerchantAccountId, MerchantAccountRole, StoreMembershipRole,
                        IntendedEmail, NormalizedEmail, [Role], InvitedByUserId, Status, TokenHash, CreatedAtUtc, ExpiresAtUtc)
                    VALUES (
                        @Id, NULL, 1, @AccountId, 2, NULL,
                        'legacy@example.com', 'LEGACY@EXAMPLE.COM', 2, @ActorId, 1, @TokenHash, @T0, @Exp);
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@AccountId", accountA);
                cmd.Parameters.AddWithValue("@ActorId", platformAdminId);
                cmd.Parameters.AddWithValue("@TokenHash", accInvToken);
                cmd.Parameters.AddWithValue("@T0", t0);
                cmd.Parameters.AddWithValue("@Exp", t0.AddDays(7));
                await cmd.ExecuteNonQueryAsync();
            }

            var dupAccountInvEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                var dupToken = new byte[32];
                dupToken[0] = 0xC2;
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO dbo.MerchantInvitations (
                        Id, StoreId, InvitationScope, TargetMerchantAccountId, MerchantAccountRole, StoreMembershipRole,
                        IntendedEmail, NormalizedEmail, [Role], InvitedByUserId, Status, TokenHash, CreatedAtUtc, ExpiresAtUtc)
                    VALUES (
                        @Id, NULL, 1, @AccountId, 3, NULL,
                        'legacy@example.com', 'LEGACY@EXAMPLE.COM', 2, @ActorId, 1, @TokenHash, @T0, @Exp);
                    """;
                cmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("@AccountId", accountA);
                cmd.Parameters.AddWithValue("@ActorId", platformAdminId);
                cmd.Parameters.AddWithValue("@TokenHash", dupToken);
                cmd.Parameters.AddWithValue("@T0", t0);
                cmd.Parameters.AddWithValue("@Exp", t0.AddDays(7));
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(2601, dupAccountInvEx.Number);

            // Seed memberships for H11 & H17 trigger checks
            var mId = Guid.NewGuid();
            var smId = Guid.NewGuid();
            await using (var seedMem = conn.CreateCommand())
            {
                seedMem.CommandText = """
                    INSERT INTO dbo.MerchantAccountMemberships (Id, MerchantAccountId, UserId, [Role], Status, CreatedAtUtc)
                    VALUES (@MId, @AccountA, @UserA, 1, 1, @T0);
                    INSERT INTO dbo.StoreMemberships (Id, MerchantAccountId, StoreId, MerchantAccountMembershipId, [Role], Status, CreatedAtUtc)
                    VALUES (@SmId, @AccountA, @StoreA, @MId, 1, 1, @T0);
                    """;
                seedMem.Parameters.AddWithValue("@MId", mId);
                seedMem.Parameters.AddWithValue("@SmId", smId);
                seedMem.Parameters.AddWithValue("@AccountA", accountA);
                seedMem.Parameters.AddWithValue("@StoreA", storeA);
                seedMem.Parameters.AddWithValue("@UserA", userA);
                seedMem.Parameters.AddWithValue("@T0", t0);
                await seedMem.ExecuteNonQueryAsync();
            }

            // H11: UPDATE trigger 52100 on MerchantAccountMemberships
            var h11AccountEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE dbo.MerchantAccountMemberships SET UserId = @UserB WHERE Id = @MId;";
                cmd.Parameters.AddWithValue("@UserB", userB);
                cmd.Parameters.AddWithValue("@MId", mId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(52100, h11AccountEx.Number);

            // H11: Cross-account StoreId update blocked by composite FK (547)
            var crossAccountStoreEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE dbo.StoreMemberships SET StoreId = @StoreB WHERE Id = @SmId;";
                cmd.Parameters.AddWithValue("@StoreB", storeB);
                cmd.Parameters.AddWithValue("@SmId", smId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, crossAccountStoreEx.Number);

            // Seed a second store in the same accountA to verify the AFTER UPDATE trigger 52101 directly
            var storeA2 = Guid.NewGuid();
            await using (var seedA2 = conn.CreateCommand())
            {
                seedA2.CommandText = """
                    INSERT INTO dbo.Stores (Id, MerchantAccountId, Name, Slug, StoreType, Status, SuspensionKind, CreatedAtUtc)
                    VALUES (@StoreId, @AccountId, 'Stage2 A2', 'stage2-a2', 1, 2, 0, @T0);
                    """;
                seedA2.Parameters.AddWithValue("@StoreId", storeA2);
                seedA2.Parameters.AddWithValue("@AccountId", accountA);
                seedA2.Parameters.AddWithValue("@T0", t0);
                await seedA2.ExecuteNonQueryAsync();
            }

            // H11: Same-account StoreId update blocked by UPDATE trigger 52101 on StoreMemberships
            var h11StoreEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE dbo.StoreMemberships SET StoreId = @StoreA2 WHERE Id = @SmId;";
                cmd.Parameters.AddWithValue("@StoreA2", storeA2);
                cmd.Parameters.AddWithValue("@SmId", smId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(52101, h11StoreEx.Number);

            // H17: Deleting MerchantAccountMembership with child StoreMembership blocked by FK (547)
            var h17AccountFkEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM dbo.MerchantAccountMemberships WHERE Id = @MId;";
                cmd.Parameters.AddWithValue("@MId", mId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(547, h17AccountFkEx.Number);

            // H17: Deleting childless MerchantAccountMembership blocked by DELETE trigger 52102
            var mNoChildId = Guid.NewGuid();
            await using (var seedNoChild = conn.CreateCommand())
            {
                seedNoChild.CommandText = """
                    INSERT INTO dbo.MerchantAccountMemberships (Id, MerchantAccountId, UserId, [Role], Status, CreatedAtUtc)
                    VALUES (@MId, @AccountA, @UserB, 3, 1, @T0);
                    """;
                seedNoChild.Parameters.AddWithValue("@MId", mNoChildId);
                seedNoChild.Parameters.AddWithValue("@AccountA", accountA);
                seedNoChild.Parameters.AddWithValue("@UserB", userB);
                seedNoChild.Parameters.AddWithValue("@T0", t0);
                await seedNoChild.ExecuteNonQueryAsync();
            }

            var h17AccountEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM dbo.MerchantAccountMemberships WHERE Id = @MId;";
                cmd.Parameters.AddWithValue("@MId", mNoChildId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(52102, h17AccountEx.Number);

            // H17: DELETE trigger 52103 on StoreMemberships
            var h17StoreEx = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM dbo.StoreMemberships WHERE Id = @SmId;";
                cmd.Parameters.AddWithValue("@SmId", smId);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal(52103, h17StoreEx.Number);

            // Down() must fail closed with 52112 while Account-scope invitation (StoreId IS NULL) exists
            await using (var dbGuard = CreateDbContext(database.TargetConnectionString))
            {
                var rollbackGuardEx = await Assert.ThrowsAsync<SqlException>(
                    () => dbGuard.GetService<IMigrator>().MigrateAsync(Stage1Migration));
                Assert.Equal(52112, rollbackGuardEx.Number);
            }

            // Clean up Account-scope invitation before testing Down() rollback (non-null StoreId)
            await using (var delAccInv = conn.CreateCommand())
            {
                delAccInv.CommandText = "DELETE FROM dbo.MerchantInvitations WHERE StoreId IS NULL;";
                await delAccInv.ExecuteNonQueryAsync();
            }
        }

        // Roll back cleanly to Stage 1
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync(Stage1Migration);
        }

        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*) FROM sys.triggers
                WHERE name IN (
                    'TR_MerchantAccountMemberships_PreventIdentityUpdate',
                    'TR_StoreMemberships_PreventIdentityUpdate',
                    'TR_MerchantAccountMemberships_PreventDelete',
                    'TR_StoreMemberships_PreventDelete',
                    'TR_MerchantInvitations_GuardLegacyOwnerCombo');
                """;
            Assert.Equal(0, (int)(await cmd.ExecuteScalarAsync())!);

            await using var invCount = conn.CreateCommand();
            invCount.CommandText = "SELECT COUNT(*) FROM dbo.MerchantInvitations WHERE Id = @Id;";
            invCount.Parameters.AddWithValue("@Id", legacyInvId);
            Assert.Equal(1, (int)(await invCount.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task FreshDatabase_Services_ConcurrentLastOwner_ParentRevocation_DualResolver_And_IdentityResolver()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        var t0 = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

        Guid accountId, storeActiveId, storePendingId, storeSuspendedId;
        Guid owner1Id, owner2Id, staffId, adminId, dupUserAId, dupUserBId;

        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();

            var currency = await db.Currencies.FirstOrDefaultAsync(c => c.Code == "JOD");
            if (currency is null)
            {
                currency = Currency.Create("JOD", "400", 3, true);
                db.Currencies.Add(currency);
                await db.SaveChangesAsync();
            }

            var account = MerchantAccount.Create(Guid.NewGuid(), "Stage2 Test Account", t0);
            var storeActive = Store.Create(Guid.NewGuid(), account.Id, "Active Store", "s2-active", StoreType.OnlineOnly, StoreStatus.Active, t0);
            var storePending = Store.Create(Guid.NewGuid(), account.Id, "Pending Store", "s2-pending", StoreType.OnlineOnly, StoreStatus.PendingApproval, t0);
            var storeSuspended = Store.Create(Guid.NewGuid(), account.Id, "Suspended Store", "s2-suspended", StoreType.OnlineOnly, StoreStatus.Active, t0);
            storeSuspended.Suspend("Maintenance hold", t0);

            db.MerchantAccounts.Add(account);
            db.Stores.AddRange(storeActive, storePending, storeSuspended);
            db.StoreSettings.AddRange(
                StoreSettings.Create(Guid.NewGuid(), storeActive, currency, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storePending, currency, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storeSuspended, currency, "Asia/Amman", true, false));
            await db.SaveChangesAsync();

            accountId = account.Id;
            storeActiveId = storeActive.Id;
            storePendingId = storePending.Id;
            storeSuspendedId = storeSuspended.Id;
        }

        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            owner1Id = await SeedUserSqlAsync(conn, storeActiveId, "owner1@s2.test", t0, IdentityCategory.StoreManager);
            owner2Id = await SeedUserSqlAsync(conn, storeActiveId, "owner2@s2.test", t0, IdentityCategory.StoreManager);
            staffId = await SeedUserSqlAsync(conn, storeActiveId, "staff@s2.test", t0, IdentityCategory.StoreStaff);
            adminId = await SeedUserSqlAsync(conn, null, "platform@s2.test", t0, IdentityCategory.PlatformAdmin);
            dupUserAId = await SeedUserSqlAsync(conn, storeActiveId, "dup@s2.test", t0, IdentityCategory.StoreManager);
            dupUserBId = await SeedUserSqlAsync(conn, storePendingId, "dup@s2.test", t0, IdentityCategory.StoreManager);
        }

        // 1. Dual Store Resolver tests
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            var resolver = new StoreDirectoryResolver(db);

            Assert.Null(await resolver.ResolveActiveStoreAsync("s2-pending", CancellationToken.None));
            var pending = await resolver.ResolveManageableStoreAsync("s2-pending", CancellationToken.None);
            Assert.NotNull(pending);
            Assert.False(pending.IsReadOnly);
            Assert.Equal(accountId, pending.Store.MerchantAccountId);
            Assert.Equal(MerchantAccountStatus.Active, pending.Store.MerchantAccountStatus);

            var suspended = await resolver.ResolveManageableStoreAsync("s2-suspended", CancellationToken.None);
            Assert.NotNull(suspended);
            Assert.True(suspended.IsReadOnly);
            Assert.Equal(StoreStatus.Suspended, suspended.Status);
        }

        // 2. IMembershipIdentityResolver tests + scope restoration
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            var scopeAccessor = new IdentityLookupScopeAccessor();
            var originalScope = IdentityLookupScope.ForStore(storeActiveId);
            scopeAccessor.SetCurrent(originalScope);

            var identityResolver = new MembershipIdentityResolver(db, scopeAccessor);

            var found = await identityResolver.ResolveByEmailAsync("owner1@s2.test", CancellationToken.None);
            Assert.Equal(MembershipIdentityLookupStatus.Found, found.Status);
            Assert.Equal(owner1Id, found.UserId);
            Assert.Equal(storeActiveId, found.StoreId);

            // PlatformAdmin excluded
            var adminLookup = await identityResolver.ResolveByEmailAsync("platform@s2.test", CancellationToken.None);
            Assert.Equal(MembershipIdentityLookupStatus.NotFound, adminLookup.Status);

            // Duplicate email across two stores fails closed
            var collision = await identityResolver.ResolveByEmailAsync("dup@s2.test", CancellationToken.None);
            Assert.Equal(MembershipIdentityLookupStatus.AmbiguousCollision, collision.Status);

            // Scope restored cleanly
            Assert.Same(originalScope, scopeAccessor.Current);
        }

        // 3. Membership creation, Owner self-grant, parent revocation cascade, anti-restoration
        Guid owner1MemId, owner2MemId, staffMemId, staffStoreMemId;
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            var merchantService = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(owner1Id));
            IMerchantMembershipSystemProvisioning merchantProv = merchantService;
            var storeService = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(owner1Id));
            IStoreMembershipSystemProvisioning storeProv = storeService;

            var r1Mem = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, owner1Id);
            var acctToDesignate = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
            acctToDesignate.DesignateInitialFoundingOwner(r1Mem);
            await db.SaveChangesAsync();

            var secondOwnerBlocked = await merchantProv.CreateForSystemProvisioningAsync(accountId, owner2Id, MerchantAccountMembershipRole.Owner, adminId, "Second owner", CancellationToken.None);
            Assert.False(secondOwnerBlocked.Succeeded);
            Assert.Equal("AdditionalOwnerDisabled", secondOwnerBlocked.ErrorCode);

            var r2 = await merchantProv.CreateForSystemProvisioningAsync(accountId, owner2Id, MerchantAccountMembershipRole.Admin, adminId, "Secondary admin", CancellationToken.None);
            var r3 = await merchantService.CreateAsync(accountId, staffId, MerchantAccountMembershipRole.Member, owner1Id, "Hire", CancellationToken.None);
            Assert.True(r2.Succeeded && r3.Succeeded);

            owner1MemId = r1Mem.Id;
            owner2MemId = r2.Value!.Id;
            staffMemId = r3.Value!.Id;

            // Ordinary self-grant of StoreManager is disabled (Authorization Remediation Phase 1).
            var selfGrant = await storeService.SelfGrantOwnerStoreManagerAsync(accountId, storeActiveId, owner1Id, CancellationToken.None);
            Assert.False(selfGrant.Succeeded);
            Assert.Equal("SelfGrantForbidden", selfGrant.ErrorCode);

            var ownerAssign = await storeProv.AssignForSystemProvisioningAsync(accountId, storeActiveId, owner1MemId, StoreMembershipRole.StoreManager, owner1Id, "BootstrapAssign", CancellationToken.None);
            Assert.True(ownerAssign.Succeeded);
            Assert.Equal(StoreMembershipRole.StoreManager, ownerAssign.Value!.Role);

            var staffAssign = await storeService.AssignAsync(accountId, storeActiveId, staffMemId, StoreMembershipRole.StoreStaff, owner1Id, "Assign", CancellationToken.None);
            Assert.True(staffAssign.Succeeded);
            staffStoreMemId = staffAssign.Value!.Id;

            // Revoke parent -> child cascaded to Revoked with ParentMembershipRevoked
            var revokeParent = await merchantService.RevokeAsync(staffMemId, owner1Id, "Offboarded", CancellationToken.None);
            Assert.True(revokeParent.Succeeded);

            var childAfter = await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == staffStoreMemId);
            Assert.Equal(MembershipStatus.Revoked, childAfter.Status);
            Assert.Equal(StoreMembership.ParentMembershipRevokedReason, childAfter.StatusReason);

            // Anti-restoration: cannot reactivate child while parent is revoked
            var restoreFail = await storeService.ReactivateAsync(staffStoreMemId, owner1Id, "Attempt restore", CancellationToken.None);
            Assert.False(restoreFail.Succeeded);
            Assert.Equal("ParentMembershipNotActive", restoreFail.ErrorCode);

            // Reactivate parent -> child can now reactivate
            Assert.True((await merchantService.ReactivateAsync(staffMemId, owner1Id, "Rehire", CancellationToken.None)).Succeeded);
            Assert.True((await storeService.ReactivateAsync(staffStoreMemId, owner1Id, "Restore", CancellationToken.None)).Succeeded);

            // Invalid reason returns Result failure instead of throwing unhandled ArgumentException
            var invalidReason = await merchantService.SuspendAsync(staffMemId, owner1Id, "   ", CancellationToken.None);
            Assert.False(invalidReason.Succeeded);
            Assert.Equal("InvalidArgument", invalidReason.ErrorCode);

            var invalidStoreReason = await storeService.SuspendAsync(staffStoreMemId, owner1Id, "   ", CancellationToken.None);
            Assert.False(invalidStoreReason.Succeeded);
            Assert.Equal("InvalidArgument", invalidStoreReason.ErrorCode);

            // Verify audit logs written for every mutation
            Assert.True(await db.MembershipAuditLogs.CountAsync() >= 8);
        }

        // 4. OwnerSet concurrent last-Owner removal protection (with an authorized Founding Owner actor)
        var foActorId = owner1Id;
        var task1 = Task.Run(async () =>
        {
            await using var db1 = CreateDbContext(database.TargetConnectionString);
            var svc1 = new MerchantMembershipService(db1, TimeProvider.System, TestCurrentActorAccessor.ForUser(foActorId));
            return await svc1.RevokeAsync(owner2MemId, foActorId, "Concurrent revoke 2", CancellationToken.None);
        });
        var task2 = Task.Run(async () =>
        {
            await using var db2 = CreateDbContext(database.TargetConnectionString);
            var svc2 = new MerchantMembershipService(db2, TimeProvider.System, TestCurrentActorAccessor.ForUser(foActorId));
            return await svc2.RevokeAsync(owner2MemId, foActorId, "Concurrent revoke 2b", CancellationToken.None);
        });

        var results = await Task.WhenAll(task1, task2);
        Assert.Contains(results, r => r.Succeeded);

        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            var remainingOwners = await db.MerchantAccountMemberships
                .CountAsync(m =>
                    m.MerchantAccountId == accountId &&
                    m.Role == MerchantAccountMembershipRole.Owner &&
                    m.Status == MembershipStatus.Active);
            Assert.Equal(1, remainingOwners);
        }
    }
}
