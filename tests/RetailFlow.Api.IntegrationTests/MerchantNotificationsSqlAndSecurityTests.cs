using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Notifications;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Notifications;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Notifications;
using RetailFlow.Infrastructure.Persistence;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantNotificationsSqlAndSecurityTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    private readonly CatalogSqlTestFixture _fixture;

    public MerchantNotificationsSqlAndSecurityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    // -----------------------------------------------------------------------
    // 1. Domain & Outbox Writer Tests
    // -----------------------------------------------------------------------

    [Fact]
    public void Domain_Entity_Validates_Inputs_And_MarkAsRead_Is_Idempotent()
    {
        var now = DateTimeOffset.UtcNow;
        var notification = MerchantNotification.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            MerchantNotificationEventType.NewOrderPlaced,
            MerchantNotificationSeverity.Info,
            "order",
            Guid.NewGuid(),
            "notifications.newOrder.title",
            "notifications.newOrder.body",
            "{\"orderNumber\":\"RF-1001\",\"total\":\"25\",\"currencyCode\":\"JOD\"}",
            "order:1001:placed",
            now);

        Assert.False(notification.IsRead);
        Assert.Null(notification.ReadAtUtc);

        Assert.True(notification.MarkAsRead(now.AddMinutes(1)));
        Assert.True(notification.IsRead);
        Assert.NotNull(notification.ReadAtUtc);

        // Second call is idempotent
        Assert.False(notification.MarkAsRead(now.AddMinutes(5)));
    }

    // -----------------------------------------------------------------------
    // 2. SQL Integration Tests (Atomic Rollback, Claiming, Deduplication, Isolation)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Sql_Outbox_TransactionRollback_WorkerClaim_Deduplication_Retry_And_Isolation()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeA = Store.Create(Guid.NewGuid(), "Notif Alpha", $"notif-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var storeB = Store.Create(Guid.NewGuid(), "Notif Beta", $"notif-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);

        var owner1Id = Guid.NewGuid();
        var owner2Id = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);

            if (!await db.Roles.AnyAsync(r => r.Id == RetailFlowIdentityRole.MerchantOwnerRoleId))
            {
                db.Roles.Add(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                    Name = IdentityRoleNames.MerchantOwner,
                    NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                });
            }

            if (!await db.Roles.AnyAsync(r => r.Id == RetailFlowIdentityRole.CustomerRoleId))
            {
                db.Roles.Add(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.CustomerRoleId,
                    Name = IdentityRoleNames.Customer,
                    NormalizedName = IdentityRoleNames.Customer.ToUpperInvariant()
                });
            }

            db.Users.AddRange(
                CreateIdentityUser(owner1Id, storeA.Id, $"n-owner1-{suffix}@example.com", IdentityCategory.StoreManager),
                CreateIdentityUser(owner2Id, storeB.Id, $"n-owner2-{suffix}@example.com", IdentityCategory.StoreManager),
                CreateIdentityUser(customerId, storeA.Id, $"n-cust-{suffix}@example.com", IdentityCategory.Customer));

            db.UserRoles.AddRange(
                new IdentityUserRole<Guid> { UserId = owner1Id, RoleId = RetailFlowIdentityRole.MerchantOwnerRoleId },
                new IdentityUserRole<Guid> { UserId = owner2Id, RoleId = RetailFlowIdentityRole.MerchantOwnerRoleId },
                new IdentityUserRole<Guid> { UserId = customerId, RoleId = RetailFlowIdentityRole.CustomerRoleId });

            await db.SaveChangesAsync();
            await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(db, storeA.Id, owner1Id);
            await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(db, storeB.Id, owner2Id);
        }

        try
        {
            // A. Rollback guarantee: rolled-back transaction leaves zero outbox events
            var rolledBackOrderId = Guid.NewGuid();
            await using (var db = _fixture.CreateDbContext())
            {
                await using var tx = await db.Database.BeginTransactionAsync();
                new MerchantNotificationOutboxWriter(db).EnqueueOrderPlaced(
                    storeA.Id,
                    rolledBackOrderId,
                    "RF-ROLLBACK",
                    10m,
                    "JOD",
                    DateTimeOffset.UtcNow);
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
            }

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.False(await db.MerchantNotificationOutboxMessages.AnyAsync(m => m.AggregateId == rolledBackOrderId));
            }

            // B. Committed outbox event + deduplicated staging (use past-due timestamp so SQL SYSUTCDATETIME() claim is deterministic across host/container clock skew)
            var orderId = Guid.NewGuid();
            var enqueuedAtUtc = DateTimeOffset.UtcNow.AddSeconds(-5);
            await using (var db = _fixture.CreateDbContext())
            {
                var writer = new MerchantNotificationOutboxWriter(db);
                writer.EnqueueOrderPlaced(storeA.Id, orderId, "RF-NOTIF-1", 42.500m, "JOD", enqueuedAtUtc);
                // Duplicate enqueue in same UoW is ignored
                writer.EnqueueOrderPlaced(storeA.Id, orderId, "RF-NOTIF-1", 42.500m, "JOD", enqueuedAtUtc);
                await db.SaveChangesAsync();
            }

            // C. Process outbox batch via Worker Processor
            var scopeFactory = new FixtureScopeFactory(_fixture);
            var options = Options.Create(new MerchantNotificationOutboxOptions
            {
                BatchSize = 20,
                LeaseSeconds = 60,
                MaxAttempts = 5,
                RetentionDays = 30
            });
            var processor = new MerchantNotificationOutboxProcessor(
                scopeFactory,
                options,
                NullLogger<MerchantNotificationOutboxProcessor>.Instance);

            var processed = await processor.ProcessDueBatchAsync(CancellationToken.None);
            Assert.True(processed >= 1);

            // Re-run ProcessClaimedEventAsync directly to prove inbox unique constraint deduplication
            await using (var db = _fixture.CreateDbContext())
            {
                var outboxRow = await db.MerchantNotificationOutboxMessages
                    .SingleAsync(m => m.StoreId == storeA.Id && m.AggregateId == orderId);
                Assert.Equal(MerchantNotificationOutboxStatus.Completed, outboxRow.Status);

                var inboxA = await db.MerchantNotifications
                    .Where(n => n.StoreId == storeA.Id && n.ResourceId == orderId)
                    .ToListAsync();

                // Only owner1 (active MerchantOwner of storeA) received it — NOT customerId and NOT owner2 (storeB)
                var notif = Assert.Single(inboxA);
                Assert.Equal(owner1Id, notif.RecipientUserId);
                Assert.False(notif.IsRead);

                // Simulate duplicate replay
                await processor.ProcessClaimedEventAsync(
                    new ClaimedNotificationOutboxEvent(
                        outboxRow.Id,
                        outboxRow.StoreId,
                        outboxRow.EventType,
                        outboxRow.PayloadVersion,
                        outboxRow.AggregateType,
                        outboxRow.AggregateId,
                        outboxRow.PayloadJson,
                        outboxRow.DeduplicationKey,
                        1,
                        Guid.NewGuid()),
                    CancellationToken.None);

                Assert.Equal(1, await db.MerchantNotifications.CountAsync(n => n.StoreId == storeA.Id && n.ResourceId == orderId));

                // D. Inbox Service isolation & read mutations
                var inboxService = new MerchantNotificationInboxService(db);
                Assert.Equal(1, await inboxService.GetUnreadCountAsync(storeA.Id, owner1Id));
                Assert.Equal(0, await inboxService.GetUnreadCountAsync(storeB.Id, owner2Id));

                // Cross-user mark-as-read returns null
                Assert.Null(await inboxService.MarkAsReadAsync(storeA.Id, customerId, notif.Id));

                // Owner1 marks as read
                var marked = await inboxService.MarkAsReadAsync(storeA.Id, owner1Id, notif.Id);
                Assert.NotNull(marked);
                Assert.True(marked!.IsRead);
                Assert.Equal(0, await inboxService.GetUnreadCountAsync(storeA.Id, owner1Id));

                // Inbox totals are served by one aggregate query plus one bounded page query,
                // for each filter mode. This protects the intended two-round-trip contract.
                var inboxQueryCounter = new NotificationInboxQueryCounter();
                var measuredOptions = new DbContextOptionsBuilder<RetailFlowDbContext>()
                    .UseSqlServer(_fixture.ConnectionString)
                    .AddInterceptors(inboxQueryCounter)
                    .Options;
                await using (var measuredDb = new RetailFlowDbContext(measuredOptions))
                {
                    var measuredInbox = new MerchantNotificationInboxService(measuredDb);

                    var allNotifications = await measuredInbox.GetInboxAsync(
                        storeA.Id, owner1Id, null, page: 1, pageSize: 20);
                    Assert.Equal(1, allNotifications.TotalCount);
                    Assert.Equal(0, allNotifications.UnreadCount);
                    Assert.Single(allNotifications.Items);
                    Assert.Equal(2, inboxQueryCounter.NotificationReadCommands);

                    inboxQueryCounter.Reset();
                    var unreadNotifications = await measuredInbox.GetInboxAsync(
                        storeA.Id, owner1Id, true, page: 1, pageSize: 20);
                    Assert.Equal(0, unreadNotifications.TotalCount);
                    Assert.Equal(0, unreadNotifications.UnreadCount);
                    Assert.Empty(unreadNotifications.Items);
                    Assert.Equal(2, inboxQueryCounter.NotificationReadCommands);

                    inboxQueryCounter.Reset();
                    var readNotifications = await measuredInbox.GetInboxAsync(
                        storeA.Id, owner1Id, false, page: 1, pageSize: 20);
                    Assert.Equal(1, readNotifications.TotalCount);
                    Assert.Equal(0, readNotifications.UnreadCount);
                    Assert.Single(readNotifications.Items);
                    Assert.Equal(2, inboxQueryCounter.NotificationReadCommands);
                }
            }
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], [owner1Id, owner2Id, customerId]);
        }
    }

    [Fact]
    public async Task Sql_Outbox_Batches_Inbox_Deduplication_Reads_For_Multiple_Recipients()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow.AddSeconds(-10);
        var store = Store.Create(
            Guid.NewGuid(),
            "Notification Batch Store",
            $"notif-batch-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            now);
        var ownerIds = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var orderId = Guid.NewGuid();
        var claimToken = Guid.NewGuid();
        ClaimedNotificationOutboxEvent claimedEvent;

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);

                if (!await seedDb.Roles.AnyAsync(role => role.Id == RetailFlowIdentityRole.MerchantOwnerRoleId))
                {
                    seedDb.Roles.Add(new RetailFlowIdentityRole
                    {
                        Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                        Name = IdentityRoleNames.MerchantOwner,
                        NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                    });
                }

                seedDb.Users.AddRange(ownerIds.Select((id, index) =>
                    CreateIdentityUser(id, store.Id, $"batch-owner-{index}-{suffix}@example.com", IdentityCategory.StoreManager)));
                seedDb.UserRoles.AddRange(ownerIds.Select(id => new IdentityUserRole<Guid>
                {
                    UserId = id,
                    RoleId = RetailFlowIdentityRole.MerchantOwnerRoleId
                }));

                new MerchantNotificationOutboxWriter(seedDb).EnqueueOrderPlaced(
                    store.Id,
                    orderId,
                    $"RF-NOTIF-BATCH-{suffix}",
                    40m,
                    "JOD",
                    now);
                await seedDb.SaveChangesAsync();
                foreach (var ownerId in ownerIds)
                {
                    await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(seedDb, store.Id, ownerId);
                }

                var outbox = await seedDb.MerchantNotificationOutboxMessages
                    .SingleAsync(message => message.StoreId == store.Id && message.AggregateId == orderId);
                claimedEvent = new ClaimedNotificationOutboxEvent(
                    outbox.Id,
                    outbox.StoreId,
                    outbox.EventType,
                    outbox.PayloadVersion,
                    outbox.AggregateType,
                    outbox.AggregateId,
                    outbox.PayloadJson,
                    outbox.DeduplicationKey,
                    1,
                    claimToken);

                await seedDb.MerchantNotificationOutboxMessages
                    .Where(message => message.Id == outbox.Id)
                    .ExecuteUpdateAsync(update => update
                        .SetProperty(message => message.Status, MerchantNotificationOutboxStatus.Processing)
                        .SetProperty(message => message.AttemptCount, 1)
                        .SetProperty(message => message.ClaimToken, claimToken)
                        .SetProperty(message => message.LeaseExpiresAtUtc, now.AddMinutes(1)));
            }

            var queryCounter = new NotificationInboxQueryCounter();
            var scopeFactory = new InstrumentedFixtureScopeFactory(_fixture.ConnectionString, queryCounter);
            var processor = new MerchantNotificationOutboxProcessor(
                scopeFactory,
                Options.Create(new MerchantNotificationOutboxOptions
                {
                    BatchSize = 20,
                    LeaseSeconds = 60,
                    MaxAttempts = 5,
                    RetentionDays = 30
                }),
                NullLogger<MerchantNotificationOutboxProcessor>.Instance);

            await processor.ProcessClaimedEventAsync(claimedEvent, CancellationToken.None);

            Assert.Equal(1, queryCounter.NotificationReadCommands);

            await using var verifyDb = _fixture.CreateDbContext();
            var notifications = await verifyDb.MerchantNotifications
                .AsNoTracking()
                .Where(notification => notification.StoreId == store.Id
                    && notification.DeduplicationKey == claimedEvent.DeduplicationKey)
                .ToListAsync();

            Assert.Equal(ownerIds.Length, notifications.Count);
            Assert.Equal(
                ownerIds.OrderBy(id => id),
                notifications.Select(notification => notification.RecipientUserId).OrderBy(id => id));
            Assert.Equal(
                MerchantNotificationOutboxStatus.Completed,
                await verifyDb.MerchantNotificationOutboxMessages
                    .Where(message => message.Id == claimedEvent.Id)
                    .Select(message => message.Status)
                    .SingleAsync());
        }
        finally
        {
            await CleanupAsync([store.Id], ownerIds);
        }
    }

    // -----------------------------------------------------------------------
    // 3. API Security & Ownership Tests (401 / 403 / 404 / 200)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Api_Endpoints_Enforce_401_403_CrossStore_CrossActor_And_ReadMutations()
    {
        await using var factory = CreateFactory();
        var storeA = await SeedStoreAsync("Notif Sec A", $"nsec-a-{Guid.NewGuid():N}"[..16]);
        var storeB = await SeedStoreAsync("Notif Sec B", $"nsec-b-{Guid.NewGuid():N}"[..16]);

        const string password = "StrongPassword123!@#";
        var (owner1Id, owner1Email) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.MerchantOwner, password);
        var (owner2Id, owner2Email) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.MerchantOwner, password);
        var (customerId, customerEmail) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.Customer, password);

        var notifId = Guid.NewGuid();
        await using (var db = _fixture.CreateDbContext())
        {
            db.MerchantNotifications.Add(MerchantNotification.Create(
                notifId,
                storeA.Id,
                owner1Id,
                Guid.NewGuid(),
                MerchantNotificationEventType.CodPaymentCollected,
                MerchantNotificationSeverity.Info,
                "order",
                Guid.NewGuid(),
                "notifications.codCollected.title",
                "notifications.codCollected.body",
                "{\"orderNumber\":\"RF-SEC-1\",\"total\":\"15\",\"currencyCode\":\"JOD\"}",
                $"order:{notifId:N}:cod",
                DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        try
        {
            // 1. Unauthenticated -> 401
            using var anonClient = CreateHostClient(factory);
            var anonRes = await anonClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/notifications/unread-count");
            Assert.Equal(HttpStatusCode.Unauthorized, anonRes.StatusCode);

            // 2. Customer role -> 403
            using var custClient = CreateHostClient(factory);
            await SignInAsync(custClient, storeA.Slug, customerEmail, password, isMerchant: false);
            var custRes = await custClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/notifications");
            Assert.Equal(HttpStatusCode.Forbidden, custRes.StatusCode);

            // 3. Owner1 authenticated
            using var owner1Client = CreateHostClient(factory);
            await SignInAsync(owner1Client, storeA.Slug, owner1Email, password);

            // Cross-store -> 403
            var crossStoreRes = await owner1Client.GetAsync($"/api/stores/{storeB.Slug}/merchant/notifications/unread-count");
            Assert.Equal(HttpStatusCode.Forbidden, crossStoreRes.StatusCode);

            // Unread count = 1
            var countDto = await owner1Client.GetFromJsonAsync<MerchantNotificationUnreadCountDto>(
                $"/api/stores/{storeA.Slug}/merchant/notifications/unread-count", JsonOptions);
            Assert.NotNull(countDto);
            Assert.Equal(1, countDto!.UnreadCount);

            // 4. Owner2 in the SAME store cannot see or mark Owner1's notification as read
            using var owner2Client = CreateHostClient(factory);
            await SignInAsync(owner2Client, storeA.Slug, owner2Email, password);

            var owner2Inbox = await owner2Client.GetFromJsonAsync<PagedMerchantNotificationsResponse>(
                $"/api/stores/{storeA.Slug}/merchant/notifications", JsonOptions);
            Assert.NotNull(owner2Inbox);
            Assert.Empty(owner2Inbox!.Items);

            using var owner2ReadReq = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/stores/{storeA.Slug}/merchant/notifications/{notifId}/read");
            owner2ReadReq.Headers.Add("X-CSRF", "1");
            var owner2ReadRes = await owner2Client.SendAsync(owner2ReadReq);
            Assert.Equal(HttpStatusCode.NotFound, owner2ReadRes.StatusCode);

            // 5. Owner1 marks notification read -> unread count becomes 0
            using var owner1ReadReq = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/stores/{storeA.Slug}/merchant/notifications/{notifId}/read");
            owner1ReadReq.Headers.Add("X-CSRF", "1");
            var owner1ReadRes = await owner1Client.SendAsync(owner1ReadReq);
            Assert.Equal(HttpStatusCode.OK, owner1ReadRes.StatusCode);

            var countAfter = await owner1Client.GetFromJsonAsync<MerchantNotificationUnreadCountDto>(
                $"/api/stores/{storeA.Slug}/merchant/notifications/unread-count", JsonOptions);
            Assert.Equal(0, countAfter!.UnreadCount);
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], [owner1Id, owner2Id, customerId]);
        }
    }

    private sealed class FixtureScopeFactory(CatalogSqlTestFixture fixture) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new FixtureScope(fixture.CreateDbContext());
    }

    private sealed class FixtureScope(RetailFlowDbContext db) : IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;
        public object? GetService(Type serviceType) => serviceType == typeof(RetailFlowDbContext) ? db : null;
        public void Dispose() => db.Dispose();
    }

    private sealed class InstrumentedFixtureScopeFactory(
        string connectionString,
        NotificationInboxQueryCounter queryCounter) : IServiceScopeFactory
    {
        public IServiceScope CreateScope()
        {
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(connectionString)
                .AddInterceptors(queryCounter)
                .Options;
            return new FixtureScope(new RetailFlowDbContext(options));
        }
    }

    private sealed class NotificationInboxQueryCounter : DbCommandInterceptor
    {
        public int NotificationReadCommands { get; private set; }

        public void Reset() => NotificationReadCommands = 0;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var commandText = command.CommandText.TrimStart();
            if (commandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("[MerchantNotifications]", StringComparison.OrdinalIgnoreCase))
            {
                NotificationReadCommands++;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static RetailFlowIdentityUser CreateIdentityUser(
        Guid id,
        Guid storeId,
        string email,
        IdentityCategory identityCategory)
    {
        return new RetailFlowIdentityUser
        {
            Id = id,
            UserName = id.ToString("N"),
            NormalizedUserName = id.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = "Notification Test User",
            StoreId = storeId,
            IdentityCategory = identityCategory,
            SecurityStamp = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            LockoutEnabled = true,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>()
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
    }

    private static HttpClient CreateHostClient(WebApplicationFactory<Program> factory)
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://retail.example.com"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });
    }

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
            var roleId = roleName switch
            {
                IdentityRoleNames.PlatformAdmin => RetailFlowIdentityRole.PlatformAdminRoleId,
                IdentityRoleNames.MerchantOwner => RetailFlowIdentityRole.MerchantOwnerRoleId,
                _ => RetailFlowIdentityRole.CustomerRoleId
            };
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = roleId,
                Name = roleName,
                NormalizedName = roleName.ToUpperInvariant()
            });
        }

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = $"{roleName} User",
            StoreId = storeId,
            IdentityCategory = roleName == IdentityRoleNames.MerchantOwner
                ? IdentityCategory.StoreManager
                : IdentityCategory.Customer,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, roleName)).Succeeded);
        if (roleName == IdentityRoleNames.MerchantOwner)
        {
            await using var seedDb = _fixture.CreateDbContext();
            await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(seedDb, storeId, userId);
        }
        return (userId, email);
    }

    private static async Task SignInAsync(HttpClient client, string storeSlug, string email, string password, bool isMerchant = true)
    {
        var route = isMerchant
            ? $"/api/stores/{storeSlug}/merchant/auth/login"
            : $"/api/stores/{storeSlug}/auth/login";
        using var loginReq = new HttpRequestMessage(HttpMethod.Post, route);
        loginReq.Headers.Add("X-CSRF", "1");
        loginReq.Content = JsonContent.Create(new { email, password });
        var loginRes = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
    }

    [Fact]
    public async Task CleanupExpiredAsync_DeletesExpiredTerminalRowsInBoundedBatches_AndPreservesRecentRows()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Cleanup Store", $"cleanup-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var expiredAt = now.AddDays(-35);
        var recentAt = now.AddDays(-2);
        var expiredCount = MerchantNotificationOutboxProcessor.RetentionBatchSize + 5;
        Guid recentId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            await db.SaveChangesAsync();

            var expiredIds = new List<Guid>(expiredCount);
            var rows = new List<MerchantNotificationOutboxMessage>(expiredCount + 1);
            for (var i = 0; i < expiredCount; i++)
            {
                var id = Guid.NewGuid();
                expiredIds.Add(id);
                rows.Add(MerchantNotificationOutboxMessage.CreatePending(
                    id,
                    store.Id,
                    MerchantNotificationEventType.NewOrderPlaced,
                    "order",
                    id,
                    "{}",
                    $"expired-{suffix}-{i}",
                    expiredAt));
            }

            rows.Add(MerchantNotificationOutboxMessage.CreatePending(
                recentId,
                store.Id,
                MerchantNotificationEventType.NewOrderPlaced,
                "order",
                recentId,
                "{}",
                $"recent-{suffix}",
                recentAt));

            db.MerchantNotificationOutboxMessages.AddRange(rows);
            await db.SaveChangesAsync();

            await db.MerchantNotificationOutboxMessages
                .Where(m => expiredIds.Contains(m.Id))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Status, MerchantNotificationOutboxStatus.Completed)
                    .SetProperty(m => m.CompletedAtUtc, expiredAt)
                    .SetProperty(m => m.TerminalAtUtc, expiredAt));

            await db.MerchantNotificationOutboxMessages
                .Where(m => m.Id == recentId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Status, MerchantNotificationOutboxStatus.Completed)
                    .SetProperty(m => m.CompletedAtUtc, recentAt)
                    .SetProperty(m => m.TerminalAtUtc, recentAt));
        }

        try
        {
            var scopeFactory = new InstrumentedFixtureScopeFactory(_fixture.ConnectionString, new NotificationInboxQueryCounter());
            var processor = new MerchantNotificationOutboxProcessor(
                scopeFactory,
                Options.Create(new MerchantNotificationOutboxOptions
                {
                    BatchSize = 20,
                    LeaseSeconds = 60,
                    MaxAttempts = 5,
                    RetentionDays = 30
                }),
                NullLogger<MerchantNotificationOutboxProcessor>.Instance);

            var deleted = await processor.CleanupExpiredAsync(now, CancellationToken.None);
            Assert.True(deleted >= expiredCount);

            await using var verifyDb = _fixture.CreateDbContext();
            var remainingIds = await verifyDb.MerchantNotificationOutboxMessages
                .AsNoTracking()
                .Where(m => m.StoreId == store.Id)
                .Select(m => m.Id)
                .ToListAsync();

            Assert.Single(remainingIds);
            Assert.Equal(recentId, remainingIds[0]);
        }
        finally
        {
            await CleanupAsync([store.Id], []);
        }
    }

    private async Task CleanupAsync(Guid[] storeIds, Guid[] userIds)
    {
        if (userIds.Length > 0)
        {
            await using var db = _fixture.CreateDbContext();
            await db.MerchantNotifications.Where(n => userIds.Contains(n.RecipientUserId)).ExecuteDeleteAsync();
            await _fixture.DeleteUsersAsync(userIds);
        }
        await _fixture.DeleteStoresAsync(storeIds);
    }
}
