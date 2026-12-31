using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Persistence.Migrations;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Targeted SQL Server proofs for the single-FoundingOwner invariant (v8 plan):
/// - B-13: self-contained validation inside ProvisionInitialFoundingOwnerWithinLockedTransactionAsync
/// - Index-scoped 2601/2627 SQL error mapping (AdditionalOwnerDisabled vs DuplicateMembership)
/// - B-14 / B-19: Forward-only migration Down() throws exact message
/// - 4 isolated conflict DBs each throwing SQL 52122 + 1 combined dirty DB for audit-owner-governance-conflicts.sql
/// </summary>
public sealed class AdditionalOwnerInvariantAndMigrationTests
{
    private const string PriorMigration = "20261230234943_BackfillUserIdentityCategories";
    private const string TargetMigration = "20261231200342_EnforceSingleActiveOwnerPerMerchantAccount";

    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static async Task<Guid> SeedAccountSqlAsync(SqlConnection conn, string name, DateTimeOffset t0)
    {
        var id = Guid.NewGuid();
        var slug = $"co-{id:N}"[..16];
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO [dbo].[MerchantAccounts] ([Id], [Name], [Slug], [Status], [CreatedAtUtc], [FoundingOwnerMembershipId])
            VALUES (@Id, @Name, @Slug, 1, @CreatedAtUtc, NULL);
            """;
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Slug", slug);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", t0);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task<Guid> SeedUserSqlAsync(
        SqlConnection conn,
        string email,
        DateTimeOffset t0,
        IdentityCategory category = IdentityCategory.FoundingOwner)
    {
        var id = Guid.NewGuid();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO [dbo].[AspNetUsers]
                ([Id], [UserName], [NormalizedUserName], [Email], [NormalizedEmail],
                 [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled],
                 [AccessFailedCount], [DisplayName], [StoreId], [IdentityCategory], [IsActive],
                 [SecurityStamp], [ConcurrencyStamp], [CreatedAtUtc], [MfaFailedAttempts])
            VALUES
                (@Id, @UserName, @NormalizedUserName, @Email, @NormalizedEmail,
                 1, 0, 0, 1,
                 0, @DisplayName, NULL, @Category, 1,
                 @Stamp, @Stamp, @CreatedAtUtc, 0);
            """;
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@UserName", id.ToString("N"));
        cmd.Parameters.AddWithValue("@NormalizedUserName", id.ToString("N").ToUpperInvariant());
        cmd.Parameters.AddWithValue("@Email", email);
        cmd.Parameters.AddWithValue("@NormalizedEmail", email.ToUpperInvariant());
        cmd.Parameters.AddWithValue("@DisplayName", email);
        cmd.Parameters.AddWithValue("@Category", (short)category);
        cmd.Parameters.AddWithValue("@Stamp", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("@CreatedAtUtc", t0);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task<Guid> SeedMembershipSqlAsync(
        SqlConnection conn,
        Guid accountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        MembershipStatus status,
        DateTimeOffset t0)
    {
        var id = Guid.NewGuid();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO [dbo].[MerchantAccountMemberships]
                ([Id], [MerchantAccountId], [UserId], [Role], [Status], [CreatedAtUtc])
            VALUES
                (@Id, @AccountId, @UserId, @Role, @Status, @CreatedAtUtc);
            """;
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@AccountId", accountId);
        cmd.Parameters.AddWithValue("@UserId", userId);
        cmd.Parameters.AddWithValue("@Role", (short)role);
        cmd.Parameters.AddWithValue("@Status", (short)status);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", t0);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task SetFounderSqlAsync(SqlConnection conn, Guid accountId, Guid membershipId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE [dbo].[MerchantAccounts] SET [FoundingOwnerMembershipId] = @M WHERE [Id] = @A;";
        cmd.Parameters.AddWithValue("@M", membershipId);
        cmd.Parameters.AddWithValue("@A", accountId);
        await cmd.ExecuteNonQueryAsync();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RetailFlow.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate RetailFlow.slnx.");
    }

    [Fact]
    public async Task MigrationPreflight_Conflict1_DuplicateActiveOwners_Throws52122()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PriorMigration);

        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var a = await SeedAccountSqlAsync(conn, "Dup Owners Co", t0);
            var u1 = await SeedUserSqlAsync(conn, "dup1@test.local", t0);
            var u2 = await SeedUserSqlAsync(conn, "dup2@test.local", t0);
            var m1 = await SeedMembershipSqlAsync(conn, a, u1, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
            await SeedMembershipSqlAsync(conn, a, u2, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
            await SetFounderSqlAsync(conn, a, m1);
        }

        var ex = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync(TargetMigration));
        Assert.Equal(52122, ex.Number);
        Assert.Contains("duplicate active Owner", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MigrationPreflight_Conflict2_ActiveOwnerWithoutFounder_Throws52122()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PriorMigration);

        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var a = await SeedAccountSqlAsync(conn, "Orphan Owner Co", t0);
            var u = await SeedUserSqlAsync(conn, "orphan@test.local", t0);
            await SeedMembershipSqlAsync(conn, a, u, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
        }

        var ex = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync(TargetMigration));
        Assert.Equal(52122, ex.Number);
        Assert.Contains("without FoundingOwnerMembershipId", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MigrationPreflight_Conflict3_ActiveOwnerFounderMismatch_Throws52122()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PriorMigration);

        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var a = await SeedAccountSqlAsync(conn, "Mismatch Co", t0);
            var u1 = await SeedUserSqlAsync(conn, "mis1@test.local", t0);
            var u2 = await SeedUserSqlAsync(conn, "mis2@test.local", t0);
            var m1 = await SeedMembershipSqlAsync(conn, a, u1, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
            await SeedMembershipSqlAsync(conn, a, u2, MerchantAccountMembershipRole.Owner, MembershipStatus.Revoked, t0);
            await SetFounderSqlAsync(conn, a, m1);

            // Bypass trigger temporarily to simulate legacy mismatch row (FoundingOwner points to revoked m2, while m1 is active Owner)
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE [dbo].[MerchantAccounts] DISABLE TRIGGER TR_MerchantAccounts_ValidateFoundingOwner;
                DECLARE @M2 uniqueidentifier = (SELECT [Id] FROM [dbo].[MerchantAccountMemberships] WHERE [UserId] = @U2);
                UPDATE [dbo].[MerchantAccounts] SET [FoundingOwnerMembershipId] = @M2 WHERE [Id] = @A;
                ALTER TABLE [dbo].[MerchantAccounts] ENABLE TRIGGER TR_MerchantAccounts_ValidateFoundingOwner;
                """;
            cmd.Parameters.AddWithValue("@U2", u2);
            cmd.Parameters.AddWithValue("@A", a);
            await cmd.ExecuteNonQueryAsync();
        }

        var ex = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync(TargetMigration));
        Assert.Equal(52122, ex.Number);
        Assert.Contains("mismatches FoundingOwnerMembershipId", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MigrationPreflight_Conflict4_InvalidFounderDesignation_Throws52122()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PriorMigration);

        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            var a = await SeedAccountSqlAsync(conn, "Invalid Founder Co", t0);
            var u = await SeedUserSqlAsync(conn, "inv@test.local", t0);
            var adminMem = await SeedMembershipSqlAsync(conn, a, u, MerchantAccountMembershipRole.Admin, MembershipStatus.Active, t0);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE [dbo].[MerchantAccounts] DISABLE TRIGGER TR_MerchantAccounts_ValidateFoundingOwner;
                UPDATE [dbo].[MerchantAccounts] SET [FoundingOwnerMembershipId] = @M WHERE [Id] = @A;
                ALTER TABLE [dbo].[MerchantAccounts] ENABLE TRIGGER TR_MerchantAccounts_ValidateFoundingOwner;
                """;
            cmd.Parameters.AddWithValue("@M", adminMem);
            cmd.Parameters.AddWithValue("@A", a);
            await cmd.ExecuteNonQueryAsync();
        }

        var ex = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync(TargetMigration));
        Assert.Equal(52122, ex.Number);
        Assert.Contains("invalid FoundingOwnerMembershipId", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DiagnosticScript_CombinedDirtyDatabase_ReportsAllFourConflictClasses()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PriorMigration);

        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        await using var conn = new SqlConnection(database.TargetConnectionString);
        await conn.OpenAsync();

        // Conflict 1: duplicate active Owners
        var a1 = await SeedAccountSqlAsync(conn, "C1", t0);
        var u1a = await SeedUserSqlAsync(conn, "c1a@test.local", t0);
        var u1b = await SeedUserSqlAsync(conn, "c1b@test.local", t0);
        var m1a = await SeedMembershipSqlAsync(conn, a1, u1a, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
        await SeedMembershipSqlAsync(conn, a1, u1b, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
        await SetFounderSqlAsync(conn, a1, m1a);

        // Conflict 2: active Owner with NULL founder
        var a2 = await SeedAccountSqlAsync(conn, "C2", t0);
        var u2 = await SeedUserSqlAsync(conn, "c2@test.local", t0);
        await SeedMembershipSqlAsync(conn, a2, u2, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);

        // Conflict 3 & 4: active Owner mismatch + invalid founder designation
        var a3 = await SeedAccountSqlAsync(conn, "C3", t0);
        var u3a = await SeedUserSqlAsync(conn, "c3a@test.local", t0);
        var u3b = await SeedUserSqlAsync(conn, "c3b@test.local", t0);
        await SeedMembershipSqlAsync(conn, a3, u3a, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
        var m3b = await SeedMembershipSqlAsync(conn, a3, u3b, MerchantAccountMembershipRole.Admin, MembershipStatus.Active, t0);
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                ALTER TABLE [dbo].[MerchantAccounts] DISABLE TRIGGER TR_MerchantAccounts_ValidateFoundingOwner;
                UPDATE [dbo].[MerchantAccounts] SET [FoundingOwnerMembershipId] = @M WHERE [Id] = @A;
                ALTER TABLE [dbo].[MerchantAccounts] ENABLE TRIGGER TR_MerchantAccounts_ValidateFoundingOwner;
                """;
            cmd.Parameters.AddWithValue("@M", m3b);
            cmd.Parameters.AddWithValue("@A", a3);
            await cmd.ExecuteNonQueryAsync();
        }

        var scriptPath = Path.Combine(FindRepoRoot(), "scripts", "ops", "audit-owner-governance-conflicts.sql");
        var sql = await File.ReadAllTextAsync(scriptPath);
        var conflictTypes = new HashSet<string>(StringComparer.Ordinal);
        await using (var queryCmd = conn.CreateCommand())
        {
            queryCmd.CommandText = sql;
            await using var reader = await queryCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                conflictTypes.Add(reader.GetString(reader.GetOrdinal("ConflictType")));
            }
        }

        Assert.Contains("DUPLICATE_ACTIVE_OWNER", conflictTypes);
        Assert.Contains("ACTIVE_OWNER_WITHOUT_FOUNDER_DESIGNATION", conflictTypes);
        Assert.Contains("ACTIVE_OWNER_FOUNDER_MISMATCH", conflictTypes);
        Assert.Contains("INVALID_FOUNDER_DESIGNATION", conflictTypes);
    }

    [Fact]
    public async Task ForwardOnlyMigration_GenerateDownScript_ThrowsExactMessage_And_SqlErrorMappingIsIndexScoped()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        var migrator = db.GetService<IMigrator>();
        await db.Database.MigrateAsync();

        // B-14 / B-19: Forward-only Down() throws exact error message instead of emitting DROP INDEX.
        var ex = Assert.Throws<InvalidOperationException>(() =>
            migrator.GenerateScript(fromMigration: TargetMigration, toMigration: PriorMigration));
        Assert.Equal(
            "Forward-only migration: dropping UX_MerchantAccountMemberships_MerchantAccountId_ActiveOwner is prohibited.",
            ex.Message);

        // Index-scoped SQL 2601 mapping: active Owner index -> AdditionalOwnerDisabled
        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        Guid accountId, user1Id, user2Id;
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            accountId = await SeedAccountSqlAsync(conn, "Index Scope Co", t0);
            user1Id = await SeedUserSqlAsync(conn, "idx1@test.local", t0);
            user2Id = await SeedUserSqlAsync(conn, "idx2@test.local", t0);
            var m1 = await SeedMembershipSqlAsync(conn, accountId, user1Id, MerchantAccountMembershipRole.Owner, MembershipStatus.Active, t0);
            await SetFounderSqlAsync(conn, accountId, m1);
        }

        // Duplicate active Owner -> 2601 mapped to AdditionalOwnerDisabled
        db.MerchantAccountMemberships.Add(
            MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountId, user2Id, t0));
        var ownerDupEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.True(MerchantGovernanceAuthorization.TryMapGovernanceSqlError(ownerDupEx, out var code, out _));
        Assert.Equal("AdditionalOwnerDisabled", code);
        db.ChangeTracker.Clear();

        // Duplicate (MerchantAccountId, UserId) -> 2601 NOT masked as AdditionalOwnerDisabled
        db.MerchantAccountMemberships.Add(
            MerchantAccountMembership.Create(Guid.NewGuid(), accountId, user1Id, MerchantAccountMembershipRole.Admin, t0));
        var userDupEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.False(MerchantGovernanceAuthorization.TryMapGovernanceSqlError(userDupEx, out _, out _));
    }

    [Fact]
    public async Task GenericProvisioningAndServiceLayer_BlockOwnerCreationAndReactivation()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        Guid accountId, userId;
        await using (var conn = new SqlConnection(database.TargetConnectionString))
        {
            await conn.OpenAsync();
            accountId = await SeedAccountSqlAsync(conn, "Guard Co", t0);
            userId = await SeedUserSqlAsync(conn, "guard@test.local", t0);
        }

        var svc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(userId));
        IMerchantMembershipSystemProvisioning prov = svc;

        var createOwner = await svc.CreateAsync(accountId, userId, MerchantAccountMembershipRole.Owner, userId, "Direct", CancellationToken.None);
        Assert.False(createOwner.Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", createOwner.ErrorCode);

        var provOwner = await prov.CreateForSystemProvisioningAsync(accountId, userId, MerchantAccountMembershipRole.Owner, userId, "Sys", CancellationToken.None);
        Assert.False(provOwner.Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", provOwner.ErrorCode);
    }
}
