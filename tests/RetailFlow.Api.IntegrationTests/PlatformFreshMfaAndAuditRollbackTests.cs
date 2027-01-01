using System.Transactions;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.IntegrationTests.Helpers;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Direct SQL Server proofs for:
/// 1. Real AuthService.VerifyFreshTotpForPlatformOperationAsync (MfaNotEnrolled, lockout after threshold,
///    replay rejection, role/StoreId/category Forbidden, and ambient TransactionScopeAsyncFlowOption.Enabled persistence).
/// 2. Real PlatformAuditLogService wrapper throwing AFTER RecordAsync/SaveChangesAsync and BEFORE CommitAsync,
///    confirming full rollback of FoundingOwner replacement, invitations, child StoreMemberships, and PlatformAuditLog.
/// </summary>
public sealed class PlatformFreshMfaAndAuditRollbackTests
{
    private sealed class FixedTimeProvider(DateTimeOffset nowUtc) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = nowUtc;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class ThrowingAfterRealAuditLogService(IPlatformAuditLogService inner) : IPlatformAuditLogService
    {
        public async Task RecordAsync(RecordPlatformAuditLogCommand command, CancellationToken cancellationToken)
        {
            await inner.RecordAsync(command, cancellationToken);
            if (command.Action == "FoundingOwnerReplaced")
            {
                throw new InvalidOperationException("Simulated failure after PlatformAuditLog SaveChangesAsync and before Commit.");
            }
        }

        public Task<PagedPlatformAuditLogsDto> ListAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            inner.ListAsync(query, cancellationToken);

        public Task<byte[]> ExportCsvAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            inner.ExportCsvAsync(query, cancellationToken);
    }

    private static ServiceProvider BuildServices(string connectionString, TimeProvider timeProvider)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddHttpContextAccessor();
        services.AddAuthentication().AddCookie();
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new TestHostEnvironment());
        services.AddSingleton(timeProvider);
        services.AddSingleton<IRetailFlowEmailSender, NoOpEmailSender>();
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = connectionString
            })
            .Build();
        services.AddSingleton<IConfiguration>(config);
        services.AddRetailFlowInfrastructure(config, isDevelopment: true);
        return services.BuildServiceProvider();
    }

    private sealed class TestHostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Microsoft.Extensions.Hosting.Environments.Development;
        public string ApplicationName { get; set; } = "RetailFlow.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    private sealed class NoOpEmailSender : IRetailFlowEmailSender
    {
        public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendSecurityNotificationAsync(string toEmail, string subject, string body, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static async Task<Guid> SeedPlatformAdminWithOptionalMfaAsync(
        RetailFlowDbContext db,
        string email,
        string? totpSecret,
        IdentityCategory category = IdentityCategory.PlatformAdmin,
        bool assignPlatformRole = true,
        Guid? storeId = null)
    {
        var userId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = "Platform Admin MFA Test",
            StoreId = storeId,
            IdentityCategory = category,
            IsActive = true,
            EmailConfirmed = true,
            TwoFactorEnabled = totpSecret is not null,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });

        if (assignPlatformRole)
        {
            var role = await db.Roles.FirstOrDefaultAsync(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant());
            if (role is null)
            {
                role = new RetailFlowIdentityRole
                {
                    Id = Guid.NewGuid(),
                    Name = IdentityRoleNames.PlatformAdmin,
                    NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                };
                db.Roles.Add(role);
            }

            db.UserRoles.Add(new IdentityUserRole<Guid>
            {
                UserId = userId,
                RoleId = role.Id
            });
        }

        if (totpSecret is not null)
        {
            db.UserTokens.Add(new IdentityUserToken<Guid>
            {
                UserId = userId,
                LoginProvider = "[AspNetUserStore]",
                Name = "AuthenticatorKey",
                Value = totpSecret
            });
        }

        await db.SaveChangesAsync();
        return userId;
    }

    [Fact]
    public async Task VerifyFreshTotpForPlatformOperationAsync_EnforcesScopeRoleMfaLockoutReplayAndAmbientSuppression()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var fixedNow = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(fixedNow);

        await using var sp = BuildServices(database.TargetConnectionString, timeProvider);
        using (var migScope = sp.CreateScope())
        {
            await migScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        var secret = TotpCryptoHelper.GenerateBase32Secret();
        Guid enrolledAdminId, unenrolledAdminId, wrongCategoryId, noRoleAdminId;
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            enrolledAdminId = await SeedPlatformAdminWithOptionalMfaAsync(db, "enrolled@mfa.test", secret);
            unenrolledAdminId = await SeedPlatformAdminWithOptionalMfaAsync(db, "unenrolled@mfa.test", null);
            wrongCategoryId = await SeedPlatformAdminWithOptionalMfaAsync(db, "wrongcat@mfa.test", secret, IdentityCategory.FoundingOwner);
            noRoleAdminId = await SeedPlatformAdminWithOptionalMfaAsync(db, "norole@mfa.test", secret, IdentityCategory.PlatformAdmin, assignPlatformRole: false);
        }

        using var testScope = sp.CreateScope();
        var auth = testScope.ServiceProvider.GetRequiredService<IAuthService>();

        // Un-enrolled MFA
        Assert.Equal(
            FreshTotpVerificationStatus.MfaNotEnrolled,
            await auth.VerifyFreshTotpForPlatformOperationAsync(unenrolledAdminId, "123456", CancellationToken.None));

        // Wrong IdentityCategory & missing PlatformAdmin role
        var validCode = TotpCryptoHelper.ComputeTotpForTime(secret, fixedNow).ToString("D6");
        Assert.Equal(
            FreshTotpVerificationStatus.Forbidden,
            await auth.VerifyFreshTotpForPlatformOperationAsync(wrongCategoryId, validCode, CancellationToken.None));
        Assert.Equal(
            FreshTotpVerificationStatus.Forbidden,
            await auth.VerifyFreshTotpForPlatformOperationAsync(noRoleAdminId, validCode, CancellationToken.None));

        // Ambient TransactionScopeAsyncFlowOption.Enabled left INCOMPLETE -> TOTP step MUST remain persisted.
        using (var ambient = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            var result = await auth.VerifyFreshTotpForPlatformOperationAsync(enrolledAdminId, validCode, CancellationToken.None);
            Assert.Equal(FreshTotpVerificationStatus.Succeeded, result);
            // Intentionally do NOT call ambient.Complete()
        }

        await using (var freshVerify = CreateDbContext(database.TargetConnectionString))
        {
            var user = await freshVerify.Users.AsNoTracking().SingleAsync(u => u.Id == enrolledAdminId);
            Assert.NotNull(user.LastUsedTotpTimeStep);
        }

        // Replaying the same valid TOTP in the same time step -> Replayed
        Assert.Equal(
            FreshTotpVerificationStatus.Replayed,
            await auth.VerifyFreshTotpForPlatformOperationAsync(enrolledAdminId, validCode, CancellationToken.None));

        // Advance time step, then send repeated invalid codes until LockedOut threshold is reached.
        timeProvider.Current = fixedNow.AddMinutes(5);
        FreshTotpVerificationStatus lastStatus = FreshTotpVerificationStatus.InvalidCode;
        for (var i = 0; i < 6; i++)
        {
            lastStatus = await auth.VerifyFreshTotpForPlatformOperationAsync(enrolledAdminId, "000000", CancellationToken.None);
            if (lastStatus == FreshTotpVerificationStatus.LockedOut)
            {
                break;
            }
        }

        Assert.Equal(FreshTotpVerificationStatus.LockedOut, lastStatus);
    }

    [Fact]
    public async Task ReplaceFoundingOwner_WhenPlatformAuditFailsAfterSave_RollsBackAllStateIncludingAuditAndInvitations()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var now = DateTimeOffset.UtcNow;
        var adminId = await SeedPlatformAdminWithOptionalMfaAsync(db, "admin@auditrb.test", TotpCryptoHelper.GenerateBase32Secret());
        var account = MerchantAccount.Create(Guid.NewGuid(), "Rollback Co", now);
        var store = Store.Create(Guid.NewGuid(), account.Id, "Main", $"rb-{Guid.NewGuid():N}"[..12], StoreType.OnlineOnly, StoreStatus.Active, now);
        var prevUser = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            UserName = $"p-{Guid.NewGuid():N}",
            NormalizedUserName = $"P-{Guid.NewGuid():N}",
            Email = "prevfo@auditrb.test",
            NormalizedEmail = "PREVFO@AUDITRB.TEST",
            DisplayName = "Prev FO",
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        };
        var candUser = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            UserName = $"c-{Guid.NewGuid():N}",
            NormalizedUserName = $"C-{Guid.NewGuid():N}",
            Email = "candfo@auditrb.test",
            NormalizedEmail = "CANDFO@AUDITRB.TEST",
            DisplayName = "Cand FO",
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        };
        db.AddRange(account, store, prevUser, candUser);
        await db.SaveChangesAsync();

        var prevFo = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), account.Id, prevUser.Id, now);
        var candMem = MerchantAccountMembership.Create(Guid.NewGuid(), account.Id, candUser.Id, MerchantAccountMembershipRole.Admin, now);
        db.MerchantAccountMemberships.AddRange(prevFo, candMem);
        await db.SaveChangesAsync();

        account.DesignateInitialFoundingOwner(prevFo);
        var childSm = StoreMembership.Create(Guid.NewGuid(), account.Id, store.Id, prevFo.Id, StoreMembershipRole.StoreManager, now);
        var pendingInvite = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(),
            account.Id,
            store.Id,
            MerchantAccountMembershipRole.Member,
            StoreMembershipRole.StoreStaff,
            "pending@auditrb.test",
            prevUser.Id,
            System.Security.Cryptography.SHA256.HashData(Guid.NewGuid().ToByteArray()),
            protectedDeliveryToken: null,
            now,
            now.AddDays(7));
        db.AddRange(childSm, pendingInvite);
        await db.SaveChangesAsync();

        var realAudit = new PlatformAuditLogService(db, TimeProvider.System);
        var throwingAudit = new ThrowingAfterRealAuditLogService(realAudit);
        var svc = new PlatformMerchantAccountService(
            db,
            throwingAudit,
            new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForPlatformAdmin(adminId)),
            TimeProvider.System,
            TestCurrentActorAccessor.ForPlatformAdmin(adminId),
            dataProtectionProvider: null,
            authService: TestPlatformAuthServiceStub.CreateForActor(adminId));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.ReplaceFoundingOwnerAsync(
                account.Id,
                prevFo.Id,
                candMem.Id,
                "Trigger audit rollback",
                new PlatformAuditActor(adminId, "admin@auditrb.test", "corr-rb", "127.0.0.1"),
                CancellationToken.None,
                TestPlatformAuthServiceStub.AcceptedCode));
        Assert.Contains("Simulated failure", ex.Message);

        // Fresh DbContext verifies COMPLETE atomic rollback including PlatformAuditLog and invitations.
        await using var verify = CreateDbContext(database.TargetConnectionString);
        var reloadedAccount = await verify.MerchantAccounts.AsNoTracking().SingleAsync(a => a.Id == account.Id);
        Assert.Equal(prevFo.Id, reloadedAccount.FoundingOwnerMembershipId);
        Assert.Equal(MembershipStatus.Active, (await verify.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == prevFo.Id)).Status);
        Assert.Equal(MerchantAccountMembershipRole.Admin, (await verify.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == candMem.Id)).Role);
        Assert.Equal(MembershipStatus.Active, (await verify.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == childSm.Id)).Status);
        Assert.Equal(MerchantInvitationStatus.Pending, (await verify.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == pendingInvite.Id)).Status);
        Assert.False(await verify.PlatformAuditLogs.AsNoTracking().AnyAsync(a => a.Action == "FoundingOwnerReplaced" && a.TargetId == account.Id.ToString()));
    }
}
