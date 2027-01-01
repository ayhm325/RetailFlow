using RetailFlow.Api.IntegrationTests.Helpers;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class FoundingOwnerGovernanceDatabaseTests
{
    private const string FoundingOwnerConstraintName = "FK_MerchantAccounts_FoundingOwnerMembership";
    private const string AccountValidateTriggerName = "TR_MerchantAccounts_ValidateFoundingOwner";
    private const string MembershipProtectTriggerName = "TR_MerchantAccountMemberships_ProtectFoundingOwner";

    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task<DisposableSqlTestDatabase> CreateMigratedDatabaseAsync()
    {
        var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        try
        {
            await using var db = CreateDbContext(database.TargetConnectionString);
            await db.Database.MigrateAsync();
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    private static async Task<Guid> SeedUserSqlAsync(
        SqlConnection conn,
        string email,
        DateTimeOffset t0,
        IdentityCategory category)
    {
        var userId = Guid.NewGuid();
        var normalized = email.ToUpperInvariant();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.AspNetUsers (
                Id, StoreId, IdentityCategory, DisplayName, IsActive, CreatedAtUtc,
                MfaEnrollmentStatus, MfaFailedAttempts,
                UserName, NormalizedUserName, Email, NormalizedEmail,
                EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
            VALUES (
                @Id, NULL, @IdentityCategory, @Email, 1, @T0,
                0, 0,
                @Email, @Norm, @Email, @Norm,
                1, 0, 0, 0, 0);
            """;
        cmd.Parameters.AddWithValue("@Id", userId);
        cmd.Parameters.AddWithValue("@IdentityCategory", (short)category);
        cmd.Parameters.AddWithValue("@Email", email);
        cmd.Parameters.AddWithValue("@Norm", normalized);
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();
        return userId;
    }

    private static async Task<Guid> SeedAccountSqlAsync(
        SqlConnection conn,
        string name,
        DateTimeOffset t0,
        Guid? foundingOwnerMembershipId = null)
    {
        var accountId = Guid.NewGuid();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.MerchantAccounts (Id, Name, Slug, Status, FoundingOwnerMembershipId, CreatedAtUtc)
            VALUES (@Id, @Name, @Slug, 1, @FoundingOwnerMembershipId, @T0);
            """;
        cmd.Parameters.AddWithValue("@Id", accountId);
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Slug", $"acct-{accountId:N}");
        cmd.Parameters.AddWithValue("@FoundingOwnerMembershipId", (object?)foundingOwnerMembershipId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();
        return accountId;
    }

    private static async Task<Guid> SeedMembershipSqlAsync(
        SqlConnection conn,
        Guid accountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        MembershipStatus status,
        DateTimeOffset t0)
    {
        var membershipId = Guid.NewGuid();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.MerchantAccountMemberships (Id, MerchantAccountId, UserId, Role, Status, CreatedAtUtc)
            VALUES (@Id, @AccountId, @UserId, @Role, @Status, @T0);
            """;
        cmd.Parameters.AddWithValue("@Id", membershipId);
        cmd.Parameters.AddWithValue("@AccountId", accountId);
        cmd.Parameters.AddWithValue("@UserId", userId);
        cmd.Parameters.AddWithValue("@Role", (short)role);
        cmd.Parameters.AddWithValue("@Status", (short)status);
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();
        return membershipId;
    }

    [Fact]
    public async Task EfCoreModel_ConfiguresCompositeRestrictFkAndDisablesSqlOutputClause()
    {
        await using var database = await CreateMigratedDatabaseAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);

        var entity = db.Model.FindEntityType(typeof(MerchantAccount));
        Assert.NotNull(entity);
        Assert.False(entity!.IsSqlOutputClauseUsed(StoreObjectIdentifier.Table("MerchantAccounts", null)));

        var fk = entity.GetForeignKeys()
            .Single(x => x.GetConstraintName() == FoundingOwnerConstraintName);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.False(fk.IsRequired);
        Assert.Equal(new[] { "Id", "FoundingOwnerMembershipId" }, fk.Properties.Select(p => p.Name).ToArray());
        Assert.Equal(new[] { "MerchantAccountId", "Id" }, fk.PrincipalKey.Properties.Select(p => p.Name).ToArray());

        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT delete_referential_action_desc, update_referential_action_desc
            FROM sys.foreign_keys
            WHERE name = @FkName;
            """;
        cmd.Parameters.AddWithValue("@FkName", FoundingOwnerConstraintName);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("NO_ACTION", reader.GetString(0));
        Assert.Equal("NO_ACTION", reader.GetString(1));
    }

    [Fact]
    public async Task EfCoreSaveChanges_WithTriggersEnabled_SucceedsForBootstrapAndReplacement()
    {
        await using var database = await CreateMigratedDatabaseAsync();
        var t0 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

        await using var db = CreateDbContext(database.TargetConnectionString);
        Guid user1, user2;
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            user1 = await SeedUserSqlAsync(conn, "fo-ef-1@example.test", t0, IdentityCategory.FoundingOwner);
            user2 = await SeedUserSqlAsync(conn, "fo-ef-2@example.test", t0, IdentityCategory.FoundingOwner);
        }

        var account = MerchantAccount.Create(Guid.NewGuid(), "EF Trigger Test", t0);
        db.MerchantAccounts.Add(account);
        await db.SaveChangesAsync();

        var initialRowVersion = account.RowVersion.ToArray();
        Assert.NotEmpty(initialRowVersion);
        Assert.Null(account.FoundingOwnerMembershipId);

        var m1 = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), account.Id, user1, t0);
        var m2 = MerchantAccountMembership.Create(Guid.NewGuid(), account.Id, user2, MerchantAccountMembershipRole.Admin, t0);
        db.MerchantAccountMemberships.AddRange(m1, m2);
        await db.SaveChangesAsync();

        account.DesignateInitialFoundingOwner(m1);
        await db.SaveChangesAsync();
        Assert.Equal(m1.Id, account.FoundingOwnerMembershipId);
        Assert.NotEqual(initialRowVersion, account.RowVersion);

        var secondRowVersion = account.RowVersion.ToArray();
        account.ClearFoundingOwnerDesignationForReplacement(m1.Id, m1);
        await db.SaveChangesAsync();
        account.RevokePreviousFoundingOwnerForReplacement(m1, t0.AddMinutes(1), "ReplacedInTest");
        await db.SaveChangesAsync();
        account.PromoteCandidateForFoundingOwnerReplacement(m1, m2, t0.AddMinutes(2), "PromotedInTest");
        await db.SaveChangesAsync();
        account.CompleteFoundingOwnerDesignationForReplacement(m1, m2);
        await db.SaveChangesAsync();
        Assert.Equal(m2.Id, account.FoundingOwnerMembershipId);
        Assert.NotEqual(secondRowVersion, account.RowVersion);
    }

    [Fact]
    public async Task CompositeForeignKey_AllowsSameAccountAndNull_RejectsCrossTenant()
    {
        await using var database = await CreateMigratedDatabaseAsync();
        var t0 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();

        var userA = await SeedUserSqlAsync(conn, "fo-a@example.test", t0, IdentityCategory.FoundingOwner);
        var userB = await SeedUserSqlAsync(conn, "fo-b@example.test", t0, IdentityCategory.FoundingOwner);
        var accountA = await SeedAccountSqlAsync(conn, "Account A", t0);
        var accountB = await SeedAccountSqlAsync(conn, "Account B", t0);
        var ownerA = await SeedMembershipSqlAsync(conn, accountA, userA, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
        var ownerB = await SeedMembershipSqlAsync(conn, accountB, userB, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);

        await using (var valid = conn.CreateCommand())
        {
            valid.CommandText = "UPDATE dbo.MerchantAccounts SET FoundingOwnerMembershipId = @M WHERE Id = @A;";
            valid.Parameters.AddWithValue("@M", ownerA);
            valid.Parameters.AddWithValue("@A", accountA);
            Assert.Equal(1, await valid.ExecuteNonQueryAsync());
        }

        await using (var crossTenant = conn.CreateCommand())
        {
            crossTenant.CommandText = "UPDATE dbo.MerchantAccounts SET FoundingOwnerMembershipId = @M WHERE Id = @A;";
            crossTenant.Parameters.AddWithValue("@M", ownerB);
            crossTenant.Parameters.AddWithValue("@A", accountA);
            var ex = await Assert.ThrowsAsync<SqlException>(() => crossTenant.ExecuteNonQueryAsync());
            Assert.Equal(547, ex.Number);
        }

        Assert.NotEqual(Guid.Empty, accountB);
    }

    [Theory]
    [InlineData(MerchantAccountMembershipRole.Admin, MembershipStatus.Active)]
    [InlineData(MerchantAccountMembershipRole.Member, MembershipStatus.Active)]
    [InlineData(MerchantAccountMembershipRole.Owner, MembershipStatus.Suspended)]
    [InlineData(MerchantAccountMembershipRole.Owner, MembershipStatus.Revoked)]
    public async Task AccountTrigger_RejectsNonOwnerOrInactiveDesignation_With52120(
        MerchantAccountMembershipRole role,
        MembershipStatus status)
    {
        await using var database = await CreateMigratedDatabaseAsync();
        var t0 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();
        var user = await SeedUserSqlAsync(conn, $"invalid-{role}-{status}@example.test", t0, IdentityCategory.FoundingOwner);
        var account = await SeedAccountSqlAsync(conn, "Invalid Designation Account", t0);
        var membership = await SeedMembershipSqlAsync(conn, account, user, role, status, t0);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE dbo.MerchantAccounts SET FoundingOwnerMembershipId = @M WHERE Id = @A;";
        cmd.Parameters.AddWithValue("@M", membership);
        cmd.Parameters.AddWithValue("@A", account);

        var ex = await Assert.ThrowsAsync<SqlException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(52120, ex.Number);
    }

    [Fact]
    public async Task MembershipTrigger_RejectsDemoteSuspendRevoke_AndPreservesExistingTriggers()
    {
        await using var database = await CreateMigratedDatabaseAsync();
        var t0 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();
        var user1 = await SeedUserSqlAsync(conn, "protect-1@example.test", t0, IdentityCategory.FoundingOwner);
        var user2 = await SeedUserSqlAsync(conn, "protect-2@example.test", t0, IdentityCategory.FoundingOwner);
        var account = await SeedAccountSqlAsync(conn, "Protected Account", t0);
        var account2 = await SeedAccountSqlAsync(conn, "Other Account", t0);
        var fo = await SeedMembershipSqlAsync(conn, account, user1, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);

        await using (var setFo = conn.CreateCommand())
        {
            setFo.CommandText = "UPDATE dbo.MerchantAccounts SET FoundingOwnerMembershipId = @M WHERE Id = @A;";
            setFo.Parameters.AddWithValue("@M", fo);
            setFo.Parameters.AddWithValue("@A", account);
            await setFo.ExecuteNonQueryAsync();
        }

        // Demote -> 52121
        await using (var demote = conn.CreateCommand())
        {
            demote.CommandText = "UPDATE dbo.MerchantAccountMemberships SET Role = 2 WHERE Id = @M;";
            demote.Parameters.AddWithValue("@M", fo);
            var ex = await Assert.ThrowsAsync<SqlException>(() => demote.ExecuteNonQueryAsync());
            Assert.Equal(52121, ex.Number);
        }

        // Suspend -> 52121
        await using (var suspend = conn.CreateCommand())
        {
            suspend.CommandText = "UPDATE dbo.MerchantAccountMemberships SET Status = 2, StatusReason = 'test' WHERE Id = @M;";
            suspend.Parameters.AddWithValue("@M", fo);
            var ex = await Assert.ThrowsAsync<SqlException>(() => suspend.ExecuteNonQueryAsync());
            Assert.Equal(52121, ex.Number);
        }

        // Revoke -> 52121
        await using (var revoke = conn.CreateCommand())
        {
            revoke.CommandText = "UPDATE dbo.MerchantAccountMemberships SET Status = 3, StatusReason = 'test' WHERE Id = @M;";
            revoke.Parameters.AddWithValue("@M", fo);
            var ex = await Assert.ThrowsAsync<SqlException>(() => revoke.ExecuteNonQueryAsync());
            Assert.Equal(52121, ex.Number);
        }

        // Moving the designated Founding Owner across accounts is blocked by the composite FK before AFTER triggers (547).
        await using (var moveAccount = conn.CreateCommand())
        {
            moveAccount.CommandText = "UPDATE dbo.MerchantAccountMemberships SET MerchantAccountId = @A2 WHERE Id = @M;";
            moveAccount.Parameters.AddWithValue("@A2", account2);
            moveAccount.Parameters.AddWithValue("@M", fo);
            var ex = await Assert.ThrowsAsync<SqlException>(() => moveAccount.ExecuteNonQueryAsync());
            Assert.Equal(547, ex.Number);
        }

        // Existing PreventIdentityUpdate trigger still blocks UserId mutation on Founding Owner -> 52100.
        await using (var changeUser = conn.CreateCommand())
        {
            changeUser.CommandText = "UPDATE dbo.MerchantAccountMemberships SET UserId = @U2 WHERE Id = @M;";
            changeUser.Parameters.AddWithValue("@U2", user2);
            changeUser.Parameters.AddWithValue("@M", fo);
            var ex = await Assert.ThrowsAsync<SqlException>(() => changeUser.ExecuteNonQueryAsync());
            Assert.Equal(52100, ex.Number);
        }

        // Hard deletion of the designated Founding Owner is blocked by the composite FK / PreventDelete trigger (547 or 52102).
        await using (var delete = conn.CreateCommand())
        {
            delete.CommandText = "DELETE FROM dbo.MerchantAccountMemberships WHERE Id = @M;";
            delete.Parameters.AddWithValue("@M", fo);
            var ex = await Assert.ThrowsAsync<SqlException>(() => delete.ExecuteNonQueryAsync());
            Assert.Contains(ex.Number, new[] { 547, 52102 });
        }

        Assert.NotEqual(Guid.Empty, user2);
    }

    [Fact]
    public async Task Triggers_AreSetBasedAndRollBackMultiRowStatementsAndTransactions()
    {
        await using var database = await CreateMigratedDatabaseAsync();
        var t0 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();
        var u1 = await SeedUserSqlAsync(conn, "multi-1@example.test", t0, IdentityCategory.FoundingOwner);
        // Legacy DB trigger fixture: represents a pre-ADR-024 Additional Owner membership row for multi-row rollback verification.
        var u2 = await SeedUserSqlAsync(conn, "multi-2@example.test", t0, IdentityCategory.FoundingOwner);
        var u3 = await SeedUserSqlAsync(conn, "multi-3@example.test", t0, IdentityCategory.FoundingOwner);
        var a1 = await SeedAccountSqlAsync(conn, "Multi 1", t0);
        var a2 = await SeedAccountSqlAsync(conn, "Multi 2", t0);
        var fo1 = await SeedMembershipSqlAsync(conn, a1, u1, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
        var member1 = await SeedMembershipSqlAsync(conn, a1, u2, MerchantAccountMembershipRole.Admin, MembershipStatus.Active, t0);
        var admin2 = await SeedMembershipSqlAsync(conn, a2, u3, MerchantAccountMembershipRole.Admin, MembershipStatus.Active, t0);

        // Multi-row MerchantAccount update: 1 valid + 1 invalid (Admin) -> full rollback
        await using (var multiAcc = conn.CreateCommand())
        {
            multiAcc.CommandText = """
                UPDATE dbo.MerchantAccounts
                SET FoundingOwnerMembershipId = CASE Id
                    WHEN @A1 THEN @FO1
                    WHEN @A2 THEN @Admin2
                END
                WHERE Id IN (@A1, @A2);
                """;
            multiAcc.Parameters.AddWithValue("@A1", a1);
            multiAcc.Parameters.AddWithValue("@A2", a2);
            multiAcc.Parameters.AddWithValue("@FO1", fo1);
            multiAcc.Parameters.AddWithValue("@Admin2", admin2);
            var ex = await Assert.ThrowsAsync<SqlException>(() => multiAcc.ExecuteNonQueryAsync());
            Assert.Equal(52120, ex.Number);
        }

        await using (var checkA1 = conn.CreateCommand())
        {
            checkA1.CommandText = "SELECT FoundingOwnerMembershipId FROM dbo.MerchantAccounts WHERE Id = @A1;";
            checkA1.Parameters.AddWithValue("@A1", a1);
            Assert.Equal(DBNull.Value, await checkA1.ExecuteScalarAsync());
        }

        // Set FO1 validly, then attempt multi-row membership revoke (additionalOwner1 + fo1) -> full rollback
        await using (var setFo1 = conn.CreateCommand())
        {
            setFo1.CommandText = "UPDATE dbo.MerchantAccounts SET FoundingOwnerMembershipId = @FO1 WHERE Id = @A1;";
            setFo1.Parameters.AddWithValue("@FO1", fo1);
            setFo1.Parameters.AddWithValue("@A1", a1);
            await setFo1.ExecuteNonQueryAsync();
        }

        await using (var multiMem = conn.CreateCommand())
        {
            multiMem.CommandText = "UPDATE dbo.MerchantAccountMemberships SET Status = 3 WHERE Id IN (@M1, @M2);";
            multiMem.Parameters.AddWithValue("@M1", member1);
            multiMem.Parameters.AddWithValue("@M2", fo1);
            var ex = await Assert.ThrowsAsync<SqlException>(() => multiMem.ExecuteNonQueryAsync());
            Assert.Equal(52121, ex.Number);
        }

        await using (var checkStatuses = conn.CreateCommand())
        {
            checkStatuses.CommandText = "SELECT COUNT(*) FROM dbo.MerchantAccountMemberships WHERE Id IN (@M1, @M2) AND Status = 1;";
            checkStatuses.Parameters.AddWithValue("@M1", member1);
            checkStatuses.Parameters.AddWithValue("@M2", fo1);
            Assert.Equal(2, (int)(await checkStatuses.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task ConcurrentReplaceAndRevoke_SerializedWithL2_NeverLeavesInvalidFoundingOwner()
    {
        await using var database = await CreateMigratedDatabaseAsync();
        var t0 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

        Guid accountId, m1Id, m2Id;
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var u1 = await SeedUserSqlAsync(conn, "race-1@example.test", t0, IdentityCategory.FoundingOwner);
            var u2 = await SeedUserSqlAsync(conn, "race-2@example.test", t0, IdentityCategory.FoundingOwner);
            accountId = await SeedAccountSqlAsync(conn, "Race Account", t0);
            m1Id = await SeedMembershipSqlAsync(conn, accountId, u1, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
            m2Id = await SeedMembershipSqlAsync(conn, accountId, u2, MerchantAccountMembershipRole.Admin, MembershipStatus.Active, t0);

            await using var setInitial = conn.CreateCommand();
            setInitial.CommandText = "UPDATE dbo.MerchantAccounts SET FoundingOwnerMembershipId = @M1 WHERE Id = @A;";
            setInitial.Parameters.AddWithValue("@M1", m1Id);
            setInitial.Parameters.AddWithValue("@A", accountId);
            await setInitial.ExecuteNonQueryAsync();
        }

        var l2 = AppLockResourceFactory.MerchantAccountOwnerSet(accountId);
        var replaceEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var replaceTask = Task.Run(async () =>
        {
            await using var db = CreateDbContext(database.TargetConnectionString);
            await using var tx = await db.Database.BeginTransactionAsync();
            await AppLockResourceFactory.AcquireAsync(db, tx, l2, AppLockMode.Exclusive, CancellationToken.None);
            replaceEntered.SetResult();
            await Task.Delay(150);

            var acc = await db.MerchantAccounts.SingleAsync(x => x.Id == accountId);
            var m1 = await db.MerchantAccountMemberships.SingleAsync(x => x.Id == m1Id);
            var m2 = await db.MerchantAccountMemberships.SingleAsync(x => x.Id == m2Id);
            var replaceNow = DateTimeOffset.UtcNow;
            acc.ClearFoundingOwnerDesignationForReplacement(m1.Id, m1);
            await db.SaveChangesAsync();
            acc.RevokePreviousFoundingOwnerForReplacement(m1, replaceNow, "ReplacedInTest");
            await db.SaveChangesAsync();
            acc.PromoteCandidateForFoundingOwnerReplacement(m1, m2, replaceNow, "PromotedInTest");
            await db.SaveChangesAsync();
            acc.CompleteFoundingOwnerDesignationForReplacement(m1, m2);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        });

        await replaceEntered.Task;

        var revokeTask = Task.Run(async () =>
        {
            await using var db = CreateDbContext(database.TargetConnectionString);
            await using var tx = await db.Database.BeginTransactionAsync();
            await AppLockResourceFactory.AcquireAsync(db, tx, l2, AppLockMode.Exclusive, CancellationToken.None);

            var acc = await db.MerchantAccounts.AsNoTracking().SingleAsync(x => x.Id == accountId);
            if (acc.FoundingOwnerMembershipId == m1Id)
            {
                await tx.RollbackAsync();
                return false;
            }

            var target = await db.MerchantAccountMemberships.SingleAsync(x => x.Id == m1Id);
            target.Revoke("Replaced as founding owner", t0.AddMinutes(1));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        });

        await Task.WhenAll(replaceTask, revokeTask);
        Assert.True(await revokeTask);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        var finalAccount = await verifyDb.MerchantAccounts.AsNoTracking().SingleAsync(x => x.Id == accountId);
        var finalFo = await verifyDb.MerchantAccountMemberships.AsNoTracking().SingleAsync(x => x.Id == finalAccount.FoundingOwnerMembershipId);
        Assert.Equal(m2Id, finalAccount.FoundingOwnerMembershipId);
        Assert.Equal(MerchantAccountMembershipRole.Owner, finalFo.Role);
        Assert.Equal(MembershipStatus.Active, finalFo.Status);
    }

    [Fact]
    public async Task TriggersExistAndAreEnabled_AfterMigration()
    {
        await using var database = await CreateMigratedDatabaseAsync();
        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT name, is_disabled
            FROM sys.triggers
            WHERE name IN (@T1, @T2)
            ORDER BY name;
            """;
        cmd.Parameters.AddWithValue("@T1", AccountValidateTriggerName);
        cmd.Parameters.AddWithValue("@T2", MembershipProtectTriggerName);

        var rows = new List<(string Name, bool IsDisabled)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetString(0), reader.GetBoolean(1)));
        }

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.False(r.IsDisabled));
    }
}
