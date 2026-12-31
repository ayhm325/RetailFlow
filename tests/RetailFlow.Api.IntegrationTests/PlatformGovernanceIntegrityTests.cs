using RetailFlow.Api.IntegrationTests.Helpers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class PlatformGovernanceIntegrityTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public PlatformGovernanceIntegrityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class ThrowingAuditLogService : IPlatformAuditLogService
    {
        public Task RecordAsync(RecordPlatformAuditLogCommand command, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated audit log failure.");

        public Task<PagedPlatformAuditLogsDto> ListAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<byte[]> ExportCsvAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static PlatformStoreService CreateAuthenticatedPlatformService(
        IServiceProvider services,
        Guid adminId) =>
        new(
            services.GetRequiredService<RetailFlowDbContext>(),
            services.GetRequiredService<IDataProtectionProvider>(),
            services.GetRequiredService<IPlatformAuditLogService>(),
            F01bTestActorHelper.ForPlatformAdmin(adminId),
            TimeProvider.System);

    private async Task<Store> CreatePendingStoreAsync(string slugPrefix)
    {
        await using var scope = _fixture.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        try
        {
            var platform = CreateAuthenticatedPlatformService(scope.ServiceProvider, adminId);
            var created = await platform.CreateStoreAsync(
                new CreateStoreCommand(
                    Name: $"Gov {slugPrefix}",
                    Slug: $"{slugPrefix}-{Guid.NewGuid():N}"[..24],
                    StoreType: StoreType.Physical,
                    CurrencyCode: "JOD",
                    TimeZoneId: "Asia/Amman",
                    DeliveryEnabled: true,
                    PickupEnabled: true),
                new PlatformAuditActor(adminId, "admin@test.local"),
                CancellationToken.None);

            return await db.Stores.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        }
        finally
        {
            // Keep shared fixture DB clean so PlatformRbac last-admin counts are unaffected.
            await db.UserRoles.Where(ur => ur.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }

    private async Task<AuthenticatedUserDto> CreateMerchantAsync(Guid storeId, string emailPrefix)
    {
        await using var scope = _fixture.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        return await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
            storeId,
            new CreateMerchantUserCommand(
                Email: $"{emailPrefix}-{Guid.NewGuid():N}@example.test",
                DisplayName: "Gov Merchant",
                Password: "ValidStrong!Password99"),
            CancellationToken.None);
    }

    [Fact]
    public async Task DeactivateAndReactivateMerchantOwner_EnforcesStoreScopeAndWritesAuditAndRevokesSessions()
    {
        var storeA = await CreatePendingStoreAsync("gova");
        var storeB = await CreatePendingStoreAsync("govb");

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var paId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
            try
            {
                var platform = CreateAuthenticatedPlatformService(s.ServiceProvider, paId);
                Assert.True(await platform.ApproveStoreAsync(storeA.Id, new PlatformAuditActor(paId, "admin@test.local"), CancellationToken.None));
                Assert.True(await platform.ApproveStoreAsync(storeB.Id, new PlatformAuditActor(paId, "admin@test.local"), CancellationToken.None));
            }
            finally
            {
                await db.UserRoles.Where(ur => ur.UserId == paId).ExecuteDeleteAsync();
                await db.Users.Where(u => u.Id == paId).ExecuteDeleteAsync();
            }
        }

        var merchantA = await CreateMerchantAsync(storeA.Id, "ma");
        var actorId = Guid.NewGuid();

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            db.SessionTickets.Add(SessionTicket.Create(
                key: $"gov-ticket-{Guid.NewGuid():N}",
                userId: merchantA.UserId,
                storeId: storeA.Id,
                value: [1, 2, 3],
                expiresAtUtc: DateTimeOffset.UtcNow.AddHours(1),
                lastSeenAtUtc: DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        string? stampBefore;
        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            stampBefore = await db.Users.Where(u => u.Id == merchantA.UserId).Select(u => u.SecurityStamp).SingleAsync();
        }

        // Ensure a real active PlatformAdmin actor exists for F-01 service-layer authorization.
        await using (var s = _fixture.CreateAsyncScope())
        {
            var bootstrapAuth = s.ServiceProvider.GetRequiredService<IAuthService>();
            var ensured = await bootstrapAuth.EnsurePlatformAdminAsync(
                $"gov-pa-{Guid.NewGuid():N}@test.local",
                "Gov PA",
                "ValidStrong!Password99",
                CancellationToken.None);
            if (ensured.HasValue)
            {
                actorId = ensured.Value;
            }
            else
            {
                var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                var adminRole = await db.Roles.AsNoTracking()
                    .SingleAsync(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant());
                actorId = await db.UserRoles.AsNoTracking()
                    .Where(ur => ur.RoleId == adminRole.Id)
                    .Select(ur => ur.UserId)
                    .FirstAsync();
            }
        }

        // Cross-store deactivate and reactivate must fail with NotFound
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(actorId));
            var crossDeact = await auth.DeactivateMerchantOwnerAsync(storeB.Id, merchantA.UserId, actorId, "admin@test.local", CancellationToken.None);
            var crossReact = await auth.ReactivateMerchantOwnerAsync(storeB.Id, merchantA.UserId, actorId, "admin@test.local", CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.NotFound, crossDeact);
            Assert.Equal(AccountGovernanceStatus.NotFound, crossReact);
        }

        // Deactivating the sole active MerchantOwner of an Active Store is blocked by ADR-021 D-02
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(actorId));
            var blocked = await auth.DeactivateMerchantOwnerAsync(storeA.Id, merchantA.UserId, actorId, "admin@test.local", CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.LastActiveOwnerBlocked, blocked);
        }

        // Provision a second equal active owner in storeA so deactivating merchantA is allowed
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = s.ServiceProvider.GetRequiredService<IAuthService>();
            await TestIdentityProvisioner.CreateMerchantOwnerAsync(s.ServiceProvider,
                storeA.Id,
                new CreateMerchantUserCommand($"peer-{Guid.NewGuid():N}@test.local", "Peer Owner", "ValidStrong!Password99"),
                CancellationToken.None);
        }

        // Valid store-scoped deactivate succeeds, deletes SessionTickets, rotates SecurityStamp, records audit
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(actorId));
            var result = await auth.DeactivateMerchantOwnerAsync(storeA.Id, merchantA.UserId, actorId, "admin@test.local", CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.Succeeded, result);
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == merchantA.UserId);
            Assert.False(user.IsActive);
            Assert.NotEqual(stampBefore, user.SecurityStamp);
            Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == merchantA.UserId));
            Assert.True(await db.PlatformAuditLogs.AnyAsync(
                l => l.Action == "MerchantOwnerDeactivated" && l.TargetStoreId == storeA.Id));
        }

        // Unscoped PlatformAdmin deactivate endpoint must reject MerchantOwner accounts
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(actorId));
            var wrongRole = await auth.DeactivatePlatformAdminAsync(merchantA.UserId, actorId, "admin@test.local", CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.WrongScopeOrRole, wrongRole);
        }

        // Store-scoped reactivate succeeds and records MerchantOwnerReactivated
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(actorId));
            var result = await auth.ReactivateMerchantOwnerAsync(storeA.Id, merchantA.UserId, actorId, "admin@test.local", CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.Succeeded, result);
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == merchantA.UserId);
            Assert.True(user.IsActive);
            Assert.True(await db.PlatformAuditLogs.AnyAsync(
                l => l.Action == "MerchantOwnerReactivated" && l.TargetStoreId == storeA.Id));
        }
    }

    [Fact]
    public async Task DeactivatePlatformAdmin_BlocksSelfAndMerchantEndpointRejectsPlatformAdminTarget()
    {
        var store = await CreatePendingStoreAsync("govadm");
        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var paId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
            try
            {
                var platform = CreateAuthenticatedPlatformService(s.ServiceProvider, paId);
                Assert.True(await platform.ApproveStoreAsync(store.Id, new PlatformAuditActor(paId, "admin@test.local"), CancellationToken.None));
            }
            finally
            {
                await db.UserRoles.Where(ur => ur.UserId == paId).ExecuteDeleteAsync();
                await db.Users.Where(u => u.Id == paId).ExecuteDeleteAsync();
            }
        }

        Guid adminId;
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = s.ServiceProvider.GetRequiredService<IAuthService>();
            await auth.EnsurePlatformAdminAsync(
                $"gov-admin-{Guid.NewGuid():N}@test.local",
                "Gov Platform Admin",
                "ValidStrong!Password99",
                CancellationToken.None);

            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var adminRole = await db.Roles.AsNoTracking()
                .SingleAsync(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant());
            adminId = await db.UserRoles.AsNoTracking()
                .Where(ur => ur.RoleId == adminRole.Id)
                .Select(ur => ur.UserId)
                .FirstAsync();
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(adminId));

            var selfResult = await auth.DeactivatePlatformAdminAsync(adminId, adminId, "admin@test.local", CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.SelfDeactivationBlocked, selfResult);

            // F-01: Unauthenticated or mismatched/non-PlatformAdmin actor fails closed with Forbidden.
            var unauthAuth = s.ServiceProvider.GetRequiredService<IAuthService>();
            var spoofedResult = await unauthAuth.DeactivatePlatformAdminAsync(adminId, Guid.NewGuid(), "other@test.local", CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.Forbidden, spoofedResult);

            var merchantEndpointOnAdmin = await auth.DeactivateMerchantOwnerAsync(
                store.Id,
                adminId,
                adminId,
                "admin@test.local",
                CancellationToken.None);
            Assert.Equal(AccountGovernanceStatus.SelfDeactivationBlocked, merchantEndpointOnAdmin);
        }
    }

    [Fact]
    public async Task StoreLifecycle_SeparatesReactivateFromApprove_AndRollsBackOnAuditFailure()
    {
        var store = await CreatePendingStoreAsync("govlc");
        Guid adminId;
        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        }

        var actor = new PlatformAuditActor(adminId, "admin@test.local", "trace-wp-pa-02", "127.0.0.1");

        // Audit failure rolls back ApproveStore
        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var dp = s.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
            var failingService = new PlatformStoreService(
                db,
                dp,
                new ThrowingAuditLogService(),
                TestCurrentActorAccessor.ForPlatformAdmin(adminId),
                TimeProvider.System);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => failingService.ApproveStoreAsync(store.Id, actor, CancellationToken.None));
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var current = await db.Stores.AsNoTracking().SingleAsync(x => x.Id == store.Id);
            Assert.Equal(StoreStatus.PendingApproval, current.Status);
        }

        // Real Approve -> Suspend (revokes store-scoped merchant tickets WITHOUT rotating global SecurityStamp, stores reason) -> Reactivate (clears reason, logs StoreReactivated)
        var merchant = await CreateMerchantAsync(store.Id, "sus");
        string? stampBeforeSuspend;
        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            stampBeforeSuspend = await db.Users.Where(u => u.Id == merchant.UserId).Select(u => u.SecurityStamp).SingleAsync();
            db.SessionTickets.Add(SessionTicket.Create(
                key: $"suspend-ticket-{Guid.NewGuid():N}",
                userId: merchant.UserId,
                storeId: store.Id,
                value: [1, 2, 3],
                expiresAtUtc: DateTimeOffset.UtcNow.AddHours(1),
                lastSeenAtUtc: DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var dp = s.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
            var audit = s.ServiceProvider.GetRequiredService<IPlatformAuditLogService>();
            var platform = new PlatformStoreService(db, dp, audit, TestCurrentActorAccessor.ForPlatformAdmin(adminId), TimeProvider.System);
            Assert.True(await platform.ApproveStoreAsync(store.Id, actor, CancellationToken.None));
            Assert.True(await platform.SuspendStoreAsync(store.Id, actor, "Compliance review hold", CancellationToken.None));
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var suspendedStore = await db.Stores.AsNoTracking().SingleAsync(x => x.Id == store.Id);
            Assert.Equal("Compliance review hold", suspendedStore.StatusReason);
            Assert.NotNull(suspendedStore.StatusChangedAtUtc);

            // F01B-05: Store-scoped suspension revokes Store A tickets without rotating user-scoped SecurityStamp.
            var stampAfterSuspend = await db.Users.Where(u => u.Id == merchant.UserId).Select(u => u.SecurityStamp).SingleAsync();
            Assert.Equal(stampBeforeSuspend, stampAfterSuspend);
            Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == merchant.UserId && t.StoreId == store.Id));

            var suspendLog = await db.PlatformAuditLogs.AsNoTracking()
                .SingleAsync(l => l.TargetStoreId == store.Id && l.Action == "StoreTemporarilySuspended");
            Assert.Equal("Compliance review hold", suspendLog.Reason);
            Assert.Equal("trace-wp-pa-02", suspendLog.CorrelationId);
            Assert.Equal("127.0.0.1", suspendLog.IpAddress);
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var platform = CreateAuthenticatedPlatformService(s.ServiceProvider, adminId);
            // Approve from Suspended must be rejected
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => platform.ApproveStoreAsync(store.Id, actor, CancellationToken.None));
            // Reactivate from Suspended succeeds and clears StatusReason
            Assert.True(await platform.ReactivateStoreAsync(store.Id, actor, "Review completed", CancellationToken.None));
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var reactivated = await db.Stores.AsNoTracking().SingleAsync(x => x.Id == store.Id);
            Assert.Null(reactivated.StatusReason);
            var logs = await db.PlatformAuditLogs.AsNoTracking()
                .Where(l => l.TargetStoreId == store.Id)
                .Select(l => l.Action)
                .ToListAsync();
            Assert.Equal(1, logs.Count(a => a == "StoreApproved"));
            Assert.Equal(1, logs.Count(a => a == "StoreTemporarilySuspended"));
            Assert.Equal(1, logs.Count(a => a == "StoreReactivated"));
        }

        // Rejected store cannot be approved or reactivated
        var rejected = await CreatePendingStoreAsync("govrej");
        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var paId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
            try
            {
                var platform = CreateAuthenticatedPlatformService(s.ServiceProvider, paId);
                var rejectedActor = new PlatformAuditActor(paId, "admin@test.local", "trace-wp-pa-02", "127.0.0.1");
                Assert.True(await platform.RejectStoreAsync(rejected.Id, rejectedActor, "Invalid business license", CancellationToken.None));
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => platform.ApproveStoreAsync(rejected.Id, rejectedActor, CancellationToken.None));
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => platform.ReactivateStoreAsync(rejected.Id, rejectedActor, CancellationToken.None));
            }
            finally
            {
                await db.UserRoles.Where(ur => ur.UserId == paId).ExecuteDeleteAsync();
                await db.Users.Where(u => u.Id == paId).ExecuteDeleteAsync();
            }
        }
    }

    [Fact]
    public async Task AuditLog_FiltersByTargetTypeAndOutcome_AndExportsBomSafeCsv()
    {
        var store = await CreatePendingStoreAsync("govcsv");
        await using (var s = _fixture.CreateAsyncScope())
        {
            var audit = s.ServiceProvider.GetRequiredService<IPlatformAuditLogService>();
            await audit.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "StoreSuspended",
                    Summary: "=cmd|'/C calc'!A0",
                    ActorEmail: "csv-admin@test.local",
                    TargetStoreId: store.Id,
                    TargetStoreSlug: store.Slug,
                    Reason: "+formula",
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                CancellationToken.None);

            var filtered = await audit.ListAsync(
                new PlatformAuditLogQuery(
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded,
                    Search: "csv-admin@test.local"),
                CancellationToken.None);
            Assert.Single(filtered.Items);

            var bytes = await audit.ExportCsvAsync(
                new PlatformAuditLogQuery(TargetStoreId: store.Id),
                CancellationToken.None);
            Assert.True(bytes.Length >= 3);
            Assert.Equal(0xEF, bytes[0]);
            Assert.Equal(0xBB, bytes[1]);
            Assert.Equal(0xBF, bytes[2]);

            var csv = System.Text.Encoding.UTF8.GetString(bytes[3..]);
            Assert.Contains("\"'=cmd|'/C calc'!A0\"", csv);
            Assert.Contains("\"'+formula\"", csv);
        }
    }

    [Fact]
    public async Task OperationsHealth_ReturnsSafeRedactedSummaryWithoutSecrets()
    {
        await using var s = _fixture.CreateAsyncScope();
        var ops = s.ServiceProvider.GetRequiredService<IPlatformOperationsService>();
        var health = await ops.GetHealthAsync(CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(health.Status));
        Assert.False(string.IsNullOrWhiteSpace(health.EnvironmentName));
        Assert.NotNull(health.Components);
        Assert.NotNull(health.EmailOutbox);
        foreach (var comp in health.Components)
        {
            Assert.DoesNotContain("Password=", comp.Description ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Server=", comp.Description ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Exception", comp.Description ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task PlatformRbac_ValidatesRoles_ProtectsLastSuperAdmin_AndRecordsAudit()
    {
        Guid adminId;
        await using (var s = _fixture.CreateAsyncScope())
        {
            var auth = s.ServiceProvider.GetRequiredService<IAuthService>();
            await auth.EnsurePlatformAdminAsync(
                $"rbac-admin-{Guid.NewGuid():N}@test.local",
                "RBAC Super Admin",
                "ValidStrong!Password99",
                CancellationToken.None);

            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var adminRole = await db.Roles.AsNoTracking()
                .SingleAsync(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant());
            adminId = await db.UserRoles.AsNoTracking()
                .Where(ur => ur.RoleId == adminRole.Id)
                .Select(ur => ur.UserId)
                .FirstAsync();
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var access = s.ServiceProvider.GetRequiredService<IPlatformAccessService>();
            var actor = new PlatformAuditActor(adminId, "rbac@test.local", "trace-rbac", "127.0.0.1");

            var admins = await access.ListAdminsAsync(CancellationToken.None);
            Assert.Contains(admins, a => a.Id == adminId);

            // Invalid role rejected
            var invalid = await access.UpdateAdminRolesAsync(adminId, ["FakeRole"], actor, CancellationToken.None);
            Assert.Equal(PlatformRoleUpdateStatus.InvalidRole, invalid);

            // Cannot remove PlatformSuperAdmin from last active super admin
            var lastBlocked = await access.UpdateAdminRolesAsync(
                adminId,
                [IdentityRoleNames.PlatformSupport],
                actor,
                CancellationToken.None);
            Assert.Equal(PlatformRoleUpdateStatus.LastSuperAdminBlocked, lastBlocked);

            // Granting PlatformSuperAdmin + PlatformSecurity succeeds and writes audit
            var ok = await access.UpdateAdminRolesAsync(
                adminId,
                [IdentityRoleNames.PlatformSuperAdmin, IdentityRoleNames.PlatformSecurity],
                actor,
                CancellationToken.None);
            Assert.Equal(PlatformRoleUpdateStatus.Succeeded, ok);
        }

        await using (var s = _fixture.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.True(await db.PlatformAuditLogs.AnyAsync(
                l => l.Action == "PlatformAdminRolesUpdated"
                     && l.TargetType == PlatformAuditLog.TargetTypePlatformUser
                     && l.TargetId == adminId.ToString()));
        }
    }

    [Fact]
    public async Task RFPostMerge02_DeactivatePlatformAdmin_LockTimeout_FailsClosed()
    {
        Guid admin1Id;
        Guid admin2Id;

        await using (var setup = _fixture.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var scopeAccessor = setup.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

            var um = setup.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<RetailFlowIdentityUser>>();
            var rm = setup.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<RetailFlowIdentityRole>>();
            if (!await rm.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
            {
                await rm.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.PlatformAdminRoleId,
                    Name = IdentityRoleNames.PlatformAdmin,
                    NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                });
            }

            admin1Id = Guid.NewGuid();
            var a1 = new RetailFlowIdentityUser
            {
                Id = admin1Id,
                UserName = admin1Id.ToString("N"),
                Email = $"rfpm02-pa1-{Guid.NewGuid():N}@test.local",
                DisplayName = "RFPM02 PA1",
                StoreId = null,
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            Assert.True((await um.CreateAsync(a1, "ValidStrong!Password99")).Succeeded);
            Assert.True((await um.AddToRoleAsync(a1, IdentityRoleNames.PlatformAdmin)).Succeeded);

            admin2Id = Guid.NewGuid();
            var a2 = new RetailFlowIdentityUser
            {
                Id = admin2Id,
                UserName = admin2Id.ToString("N"),
                Email = $"rfpm02-pa2-{Guid.NewGuid():N}@test.local",
                DisplayName = "RFPM02 PA2",
                StoreId = null,
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            Assert.True((await um.CreateAsync(a2, "ValidStrong!Password99")).Succeeded);
            Assert.True((await um.AddToRoleAsync(a2, IdentityRoleNames.PlatformAdmin)).Succeeded);
        }

        // 1. Acquire exclusive lock externally on RetailFlow:PlatformAdminDeactivate.
        await using var lockConn = new Microsoft.Data.SqlClient.SqlConnection(_fixture.ConnectionString);
        await lockConn.OpenAsync();
        await using var lockTx = (Microsoft.Data.SqlClient.SqlTransaction)
            await lockConn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using (var cmd = lockConn.CreateCommand())
        {
            cmd.Transaction = lockTx;
            cmd.CommandType = System.Data.CommandType.StoredProcedure;
            cmd.CommandText = "sys.sp_getapplock";
            cmd.Parameters.AddWithValue("@Resource", "RetailFlow:PlatformAdminDeactivate");
            cmd.Parameters.AddWithValue("@LockMode", "Exclusive");
            cmd.Parameters.AddWithValue("@LockOwner", "Transaction");
            cmd.Parameters.AddWithValue("@DbPrincipal", "public");
            cmd.Parameters.AddWithValue("@LockTimeout", 5000);
            var rc = cmd.Parameters.Add("@ReturnCode", System.Data.SqlDbType.Int);
            rc.Direction = System.Data.ParameterDirection.ReturnValue;
            await cmd.ExecuteNonQueryAsync();
            Assert.True(rc.Value is int code && code >= 0);
        }

        // 2. Start DeactivatePlatformAdminAsync while lock is held; observe waiter in sys.dm_tran_locks (zero Task.Delay).
        var deactivateTask = Task.Run(async () =>
        {
            await using var s = _fixture.CreateAsyncScope();
            s.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForPlatform());
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(admin1Id));
            return await auth.DeactivatePlatformAdminAsync(
                admin2Id, admin1Id, "rfpm02-pa1@test.local", CancellationToken.None, "lock timeout fail-closed test");
        });

        var deadline = DateTime.UtcNow.AddSeconds(4);
        var sawWaiter = false;
        try
        {
            await using (var probeConn = new Microsoft.Data.SqlClient.SqlConnection(_fixture.ConnectionString))
            {
                await probeConn.OpenAsync();
                while (DateTime.UtcNow < deadline)
                {
                    await using var probeCmd = probeConn.CreateCommand();
                    probeCmd.CommandText = """
                        SELECT COUNT(1)
                        FROM sys.dm_tran_locks
                        WHERE resource_database_id = DB_ID()
                          AND resource_type = N'APPLICATION'
                          AND request_status = N'WAIT';
                        """;
                    if (Convert.ToInt32(await probeCmd.ExecuteScalarAsync()) > 0)
                    {
                        sawWaiter = true;
                        break;
                    }
                    await Task.Yield();
                }
            }
            Assert.True(sawWaiter, "Expected DeactivatePlatformAdminAsync to wait on RetailFlow:PlatformAdminDeactivate.");

            // 3. Must fail closed with InvalidOperationException when sp_getapplock returns -1.
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => deactivateTask);
            Assert.Contains("ReturnCode=-1", ex.Message);

            await lockTx.RollbackAsync();

            // 4. Fresh DbContext confirms target PlatformAdmin remains Active.
            await using (var verify = _fixture.CreateAsyncScope())
            {
                var db = verify.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                var a2After = await db.Users.AsNoTracking().SingleAsync(u => u.Id == admin2Id);
                Assert.True(a2After.IsActive);
            }
        }
        finally
        {
            await using var cleanup = _fixture.CreateAsyncScope();
            var db = cleanup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Users
                .Where(u => u.Id == admin1Id || u.Id == admin2Id)
                .ExecuteDeleteAsync();
        }
    }
}
