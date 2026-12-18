using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RetailFlow.Application.Common;
using RetailFlow.Application.Finance;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Finance;
using RetailFlow.Infrastructure.Identity;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class FinancialOperationsSqlAndSecurityTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public FinancialOperationsSqlAndSecurityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Sql_Ledger_Adjustments_Idempotency_And_Session_Reconciliation_With_IfMatch()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Fin Alpha", $"fin-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Fin Beta", $"fin-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var actorId = Guid.NewGuid();
        var orderAId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            var sA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
            var sB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(sA, sB);
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES ({orderAId}, {storeA.Id}, {Guid.NewGuid()}, {"RF-FIN-100"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {50m}, {5m}, {55m}, {now}, {now.AddHours(1)}, {"+962790000100"});
                """);

            db.CodCollectionLedgerEntries.Add(CodCollectionLedgerEntry.CreateCollection(
                Guid.NewGuid(), storeA.Id, orderAId, 55m, 55m, "JOD", $"COD-RF-FIN-{suffix}", actorId, now, $"collect:{orderAId:N}"));
            await db.SaveChangesAsync();
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var svc = new FinancialOperationsService(db, new FixedTimeProvider(now));

            // 1. Idempotent corrective adjustment (-5 JOD partial shortage)
            var adj1 = await svc.RecordAdjustmentAsync(
                storeA.Id,
                actorId,
                new RecordCodAdjustmentCommand(orderAId, null, CodLedgerEntryType.Adjustment, -5m, "Carrier short remittance", $"adj-{suffix}"));
            var adj2 = await svc.RecordAdjustmentAsync(
                storeA.Id,
                actorId,
                new RecordCodAdjustmentCommand(orderAId, null, CodLedgerEntryType.Adjustment, -5m, "Carrier short remittance", $"adj-{suffix}"));
            Assert.Equal(adj1.Id, adj2.Id);

            await Assert.ThrowsAsync<IdempotencyPayloadMismatchException>(() =>
                svc.RecordAdjustmentAsync(
                    storeA.Id,
                    actorId,
                    new RecordCodAdjustmentCommand(
                        orderAId,
                        null,
                        CodLedgerEntryType.Adjustment,
                        -4m,
                        "Carrier short remittance",
                        $"adj-{suffix}")));

            async Task<CodLedgerEntryDto> RecordConcurrentAdjustmentAsync()
            {
                await using var concurrentDb = _fixture.CreateDbContext();
                var concurrentService = new FinancialOperationsService(concurrentDb, new FixedTimeProvider(now));
                return await concurrentService.RecordAdjustmentAsync(
                    storeA.Id,
                    actorId,
                    new RecordCodAdjustmentCommand(
                        orderAId,
                        null,
                        CodLedgerEntryType.Adjustment,
                        -2m,
                        "Carrier short remittance",
                        $"adj-race-{suffix}"));
            }

            var concurrentAdjustments = await Task.WhenAll(
                RecordConcurrentAdjustmentAsync(),
                RecordConcurrentAdjustmentAsync());
            Assert.Equal(concurrentAdjustments[0].Id, concurrentAdjustments[1].Id);

            async Task<CodLedgerEntryDto> RecordConcurrentAdjustmentAsync()
            {
                await using var concurrentDb = _fixture.CreateDbContext();
                var concurrentService = new FinancialOperationsService(concurrentDb, new FixedTimeProvider(now));
                return await concurrentService.RecordAdjustmentAsync(
                    storeA.Id,
                    actorId,
                    new RecordCodAdjustmentCommand(
                        orderAId,
                        null,
                        CodLedgerEntryType.Adjustment,
                        -2m,
                        "Carrier short remittance",
                        $"adj-race-{suffix}"));
            }

            var concurrentAdjustments = await Task.WhenAll(
                RecordConcurrentAdjustmentAsync(),
                RecordConcurrentAdjustmentAsync());
            Assert.Equal(concurrentAdjustments[0].Id, concurrentAdjustments[1].Id);

            // StoreB sees zero
            var ovB = await svc.GetOverviewAsync(storeB.Id);
            Assert.Equal(0m, ovB.TotalLedgerCollectedAmount);

            var ovA = await svc.GetOverviewAsync(storeA.Id);
            Assert.Equal(50m, ovA.TotalLedgerCollectedAmount);
            Assert.Equal(50m, ovA.UnsettledCollectedAmount);

            // 2. Open cash reconciliation session (server computes ExpectedAmount = 50m)
            var session = await svc.OpenSessionAsync(storeA.Id, actorId, new OpenCashSessionCommand($"CS-{suffix}", null));
            Assert.Equal(50m, session.ExpectedAmount);
            Assert.Equal(2, session.AttachedEntriesCount);

            // Session attachment is the one permitted operational transition:
            // both ledger rows were attached by OpenSessionAsync above.
            var attachedLedgerEntry = await db.CodCollectionLedgerEntries
                .AsNoTracking()
                .Where(e => e.StoreId == storeA.Id && e.OrderId == orderAId)
                .Select(e => new { e.Id, e.CashSessionId })
                .FirstAsync();
            Assert.Equal(session.Id, attachedLedgerEntry.CashSessionId);

            var ledgerEntryId = attachedLedgerEntry.Id;

            // Financial facts and deletion must be rejected by the SQL Server trigger,
            // even when writes bypass the EF domain model.
            var immutableUpdate = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.CodCollectionLedgerEntries
                    SET CollectedAmount = CollectedAmount + 1
                    WHERE Id = {ledgerEntryId};
                    """));
            Assert.Equal(51031, immutableUpdate.Number);

            var detachAttempt = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.CodCollectionLedgerEntries
                    SET CashSessionId = NULL
                    WHERE Id = {ledgerEntryId};
                    """));
            Assert.Equal(51031, detachAttempt.Number);

            // Use a real session in the same store so the FK does not mask the append-only trigger.
            var alternateSession = CashReconciliationSession.Open(
                Guid.NewGuid(), storeA.Id, $"CS-ALT-{suffix}", "JOD", 0m, actorId, now);
            db.CashReconciliationSessions.Add(alternateSession);
            await db.SaveChangesAsync();

            var reassignmentAttempt = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.CodCollectionLedgerEntries
                    SET CashSessionId = {alternateSession.Id}
                    WHERE Id = {ledgerEntryId};
                    """));
            Assert.Equal(51031, reassignmentAttempt.Number);

            var deleteAttempt = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM dbo.CodCollectionLedgerEntries
                    WHERE Id = {ledgerEntryId};
                    """));
            Assert.Equal(51030, deleteAttempt.Number);

            // MERGE can mix DELETE and UPDATE actions in one statement. The trigger
            // must reject the deleted row even though inserted also contains an updated row.
            var otherLedgerEntryId = await db.CodCollectionLedgerEntries
                .AsNoTracking()
                .Where(e => e.StoreId == storeA.Id && e.OrderId == orderAId && e.Id != ledgerEntryId)
                .Select(e => e.Id)
                .SingleAsync();

            var mixedMergeDeleteAttempt = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    MERGE dbo.CodCollectionLedgerEntries AS target
                    USING (VALUES ({ledgerEntryId}), ({otherLedgerEntryId})) AS source (Id)
                    ON target.Id = source.Id
                    WHEN MATCHED AND target.Id = {ledgerEntryId} THEN DELETE
                    WHEN MATCHED THEN UPDATE SET CashSessionId = target.CashSessionId;
                    """));
            Assert.Equal(51030, mixedMergeDeleteAttempt.Number);

            // 3. Stale If-Match throws OrderPreconditionException
            await Assert.ThrowsAsync<OrderPreconditionException>(() =>
                svc.CloseSessionAsync(storeA.Id, actorId, session.Id, new CloseCashSessionCommand(50m, null), IfMatchPrecondition.FromVersion("bad-etag")));

            // 4. Closing with variance without reason throws InvalidOperationException
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CloseSessionAsync(storeA.Id, actorId, session.Id, new CloseCashSessionCommand(48m, null), IfMatchPrecondition.FromVersion(session.Version)));

            // 5. Closing with variance + reason succeeds
            var closed = await svc.CloseSessionAsync(
                storeA.Id,
                actorId,
                session.Id,
                new CloseCashSessionCommand(48m, "Coinage discrepancy"),
                IfMatchPrecondition.FromVersion(session.Version));

            Assert.NotNull(closed);
            Assert.Equal(CashSessionStatus.ClosedWithVariance, closed!.Status);
            Assert.Equal(-2m, closed.VarianceAmount);

            var ovAfter = await svc.GetOverviewAsync(storeA.Id);
            Assert.Equal(0m, ovAfter.UnsettledCollectedAmount);
            Assert.Equal(48m, ovAfter.TotalSettledAmount);
            Assert.Equal(-2m, ovAfter.NetVarianceAmount);
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], []);
        }
    }

    [Fact]
    public async Task Sql_TenantScopedForeignKey_Rejects_CodLedgerEntry_Pointing_To_AnotherStoresOrder()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Ledger Tenant A", $"ledger-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Ledger Tenant B", $"ledger-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var orderId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        try
        {
            await using var db = _fixture.CreateDbContext();
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(
                StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false));
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES ({orderId}, {storeA.Id}, {Guid.NewGuid()}, {"RF-TENANT-" + suffix}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {20m}, {0m}, {20m}, {now}, {now.AddHours(1)}, {"+962790000201"});
                """);

            db.CodCollectionLedgerEntries.Add(CodCollectionLedgerEntry.CreateCollection(
                Guid.NewGuid(), storeB.Id, orderId, 20m, 20m, "JOD", $"TENANT-LEDGER-{suffix}", actorId, now));

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], []);
        }
    }

    [Fact]
    public async Task Api_Finance_Endpoints_Enforce_401_And_CrossStore_403()
    {
        await using var factory = CreateFactory();
        var storeA = await SeedStoreAsync("FinApi A", $"fapi-a-{Guid.NewGuid():N}"[..16]);
        var storeB = await SeedStoreAsync("FinApi B", $"fapi-b-{Guid.NewGuid():N}"[..16]);
        const string password = "StrongPassword123!@#";
        var (ownerId, ownerEmail) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.MerchantOwner, password);

        try
        {
            using var anon = CreateHostClient(factory);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/stores/{storeA.Slug}/merchant/finance/overview")).StatusCode);

            using var owner = CreateHostClient(factory);
            await SignInAsync(owner, storeA.Slug, ownerEmail, password);

            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync($"/api/stores/{storeB.Slug}/merchant/finance/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/stores/{storeA.Slug}/merchant/finance/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/stores/{storeA.Slug}/merchant/finance/ledger")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/stores/{storeA.Slug}/merchant/finance/sessions")).StatusCode);
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], [ownerId]);
        }
    }

    [Fact]
    public async Task Sql_Concurrent_CashSession_Opens_AllocateEachLedgerEntryExactlyOnce()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Concurrent Cash Store", $"cash-concurrent-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var actorId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                await seedDb.SaveChangesAsync();

                await seedDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                    VALUES ({orderId}, {store.Id}, {Guid.NewGuid()}, {"RF-CASH-CONCURRENT-" + suffix}, {1}, {(int)OrderStatus.Completed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {35m}, {0m}, {35m}, {now}, {now.AddHours(1)}, {"+962790000305"});
                    """);

                seedDb.CodCollectionLedgerEntries.Add(CodCollectionLedgerEntry.CreateCollection(
                    entryId,
                    store.Id,
                    orderId,
                    35m,
                    35m,
                    "JOD",
                    $"COD-CASH-CONCURRENT-{suffix}",
                    actorId,
                    now,
                    $"collect:{orderId:N}"));
                await seedDb.SaveChangesAsync();
            }

            async Task<CashReconciliationSessionDto?> TryOpenAsync(string reference)
            {
                await using var db = _fixture.CreateDbContext();
                var service = new FinancialOperationsService(db, new FixedTimeProvider(now));
                try
                {
                    return await service.OpenSessionAsync(
                        store.Id,
                        actorId,
                        new OpenCashSessionCommand(reference, null));
                }
                catch (InvalidOperationException ex) when (
                    ex.Message.Contains("No unsettled COD ledger entries", StringComparison.Ordinal))
                {
                    return null;
                }
            }

            var results = await Task.WhenAll(
                TryOpenAsync($"CS-A-{suffix}"),
                TryOpenAsync($"CS-B-{suffix}"));

            var created = Assert.Single(results.Where(result => result is not null));
            Assert.Equal(1, created!.AttachedEntriesCount);
            Assert.Equal(35m, created.ExpectedAmount);

            await using var verifyDb = _fixture.CreateDbContext();
            var sessions = await verifyDb.CashReconciliationSessions
                .AsNoTracking()
                .Where(session => session.StoreId == store.Id)
                .ToListAsync();
            var attachedEntries = await verifyDb.CodCollectionLedgerEntries
                .AsNoTracking()
                .Where(entry => entry.StoreId == store.Id && entry.Id == entryId)
                .ToListAsync();

            Assert.Single(sessions);
            Assert.Equal(created.Id, sessions[0].Id);
            var attached = Assert.Single(attachedEntries);
            Assert.Equal(created.Id, attached.CashSessionId);
        }
        finally
        {
            await CleanupAsync([store.Id], []);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset fixedUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fixedUtc;
    }

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["PlatformSecurity:RequireMerchantMfa"] = "false",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
            });

    private static HttpClient CreateHostClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://retail.example.com"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private async Task<Store> SeedStoreAsync(string name, string slug)
    {
        var store = Store.Create(Guid.NewGuid(), name, slug, StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    private async Task<(Guid UserId, string Email)> SeedUserAsync(
        WebApplicationFactory<Program> factory,
        Guid storeId,
        string roleName,
        string password)
    {
        var userId = Guid.NewGuid();
        var email = $"{roleName.ToLowerInvariant()}-{userId:N}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        if (!await roleManager.RoleExistsAsync(roleName))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                Name = roleName,
                NormalizedName = roleName.ToUpperInvariant()
            });
        }

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = "Finance User",
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, roleName)).Succeeded);
        return (userId, email);
    }

    private static async Task SignInAsync(HttpClient client, string storeSlug, string email, string password)
    {
        using var loginReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeSlug}/auth/login");
        loginReq.Headers.Add("X-CSRF", "1");
        loginReq.Content = JsonContent.Create(new { email, password });
        var loginRes = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
    }

    private async Task CleanupAsync(Guid[] storeIds, Guid[] userIds)
    {
        if (userIds.Length > 0)
        {
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => userIds.Contains(t.UserId)).ExecuteDeleteAsync();
            await db.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
        }
        await _fixture.DeleteStoresAsync(storeIds);
    }
}
