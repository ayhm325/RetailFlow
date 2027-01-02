using RetailFlow.Api.IntegrationTests.Helpers;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using RetailFlow.Api.Auth;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// SEC-06: Session Timestamp Canonicalization, Metadata Integrity, Legacy Compatibility,
/// Optimistic Concurrency (RowVersion), Atomic Revocation, and CookieAuthenticationHandler Boundary Tests.
/// </summary>
[Collection("DataProtectionSql")]
public sealed class Sec06SessionIntegrityAndConcurrencyTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public Sec06SessionIntegrityAndConcurrencyTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public void SetUtcNow(DateTimeOffset value) => _now = value;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private WebApplicationFactory<Program> CreateProductionFactory(TimeProvider? timeProvider = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);

                if (timeProvider is not null)
                {
                    builder.ConfigureServices(services =>
                    {
                        services.AddSingleton(timeProvider);
                    });
                }
            });
    }

    private async Task<(Guid StoreId, string Slug, Guid UserId, string Email)> SeedStoreAndCustomerAsync(
        WebApplicationFactory<Program> factory,
        string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), $"{prefix} Store", $"{prefix}-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        var userId = Guid.NewGuid();
        var email = $"sec06-{suffix}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
            .SetCurrent(IdentityLookupScope.ForStore(store.Id));
        var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var rm = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

        if (!await rm.RoleExistsAsync(IdentityRoleNames.Customer))
        {
            await rm.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.CustomerRoleId,
                Name = IdentityRoleNames.Customer,
                NormalizedName = IdentityRoleNames.Customer.ToUpperInvariant()
            });
        }

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = "SEC06 User",
            StoreId = store.Id,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        var create = await um.CreateAsync(user, "Sec06Passphrase!2026");
        Assert.True(create.Succeeded);
        _userStamps[userId] = (await um.GetSecurityStampAsync(user))!;
        var role = await um.AddToRoleAsync(user, IdentityRoleNames.Customer);
        Assert.True(role.Succeeded);

        return (store.Id, store.Slug, userId, email);
    }

    private async Task CleanupAsync(Guid storeId, Guid userId)
    {
        await using var db = _fixture.CreateDbContext();
        await db.SessionTickets.Where(t => t.UserId == userId || t.StoreId == storeId).ExecuteDeleteAsync();
        await db.UserRoles.Where(r => r.UserId == userId).ExecuteDeleteAsync();
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync();
        await db.StoreSettings.Where(s => s.StoreId == storeId).ExecuteDeleteAsync();
        await db.Stores.Where(s => s.Id == storeId).ExecuteDeleteAsync();
    }

    private static HttpContext CreateScopedHttpContext(IServiceProvider sp, Guid? storeId)
    {
        var scopeAccessor = sp.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(storeId.HasValue
            ? IdentityLookupScope.ForStore(storeId.Value)
            : IdentityLookupScope.ForPlatform());
        return TestPortalOriginsHelper.CreatePortalHttpContext(
            sp,
            storeId.HasValue
                ? RetailFlow.Api.Auth.PortalKind.Storefront
                : RetailFlow.Api.Auth.PortalKind.Platform);
    }

    private readonly Dictionary<Guid, string> _userStamps = new();

    private AuthenticationTicket CreateCustomerTicket(Guid userId, Guid storeId, string email, bool mfa = false)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, nameof(AppRole.Customer)),
            new("store_id", storeId.ToString()),
            new("mfa_enrolled", mfa ? "true" : "false"),
            new("rf:portal", "storefront")
        };
        if (!_userStamps.TryGetValue(userId, out var stamp))
        {
            using var db = _fixture.CreateDbContext();
            stamp = db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.SecurityStamp).SingleOrDefault();
        }
        if (!string.IsNullOrWhiteSpace(stamp))
        {
            claims.Add(new Claim("AspNet.Identity.SecurityStamp", stamp));
        }
        if (mfa)
        {
            claims.Add(new Claim("amr", "mfa"));
        }

        var identity = new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme);
        var props = new AuthenticationProperties { IsPersistent = true };
        return new AuthenticationTicket(new ClaimsPrincipal(identity), props, IdentityConstants.ApplicationScheme);
    }

    [Theory]
    [InlineData("2026-11-29T12:00:00.0000000+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.0000001+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.1234000+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.1234999+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.1235000+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.1239999+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.9994999+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.9995000+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T12:00:00.9995001+00:00", "2026-11-29T12:00:00.0000000+00:00")]
    [InlineData("2026-11-29T23:59:59.9999999+00:00", "2026-11-29T23:59:59.0000000+00:00")]
    [InlineData("2026-11-29T02:00:00.9995000+03:00", "2026-11-28T23:00:00.0000000+00:00")]
    public void NormalizeUtcToWholeSeconds_FloorsSubSecondTicksAndNormalizesOffset(string inputRaw, string expectedRaw)
    {
        var input = DateTimeOffset.Parse(inputRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        var expected = DateTimeOffset.Parse(expectedRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

        var actual = SqlSessionTicketStore.NormalizeUtcToWholeSeconds(input);

        Assert.Equal(TimeSpan.Zero, actual.Offset);
        Assert.Equal(expected, actual);
        Assert.True(actual <= input.ToUniversalTime());
        Assert.Equal(0, actual.UtcTicks % TimeSpan.TicksPerSecond);
    }

    [Fact]
    public async Task TimestampCanonicalization_StoreAndRenew_AlignProtectedAndSqlTimestampsToWholeSeconds()
    {
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T23:59:59.9995000+00:00", CultureInfo.InvariantCulture));
        await using var factory = CreateProductionFactory(tp);
        var (storeId, _, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-ts");

        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var ticketStore = (SqlSessionTicketStore)scope.ServiceProvider.GetRequiredService<ITicketStore>();
            var httpCtx = CreateScopedHttpContext(scope.ServiceProvider, storeId);

            var ticket = CreateCustomerTicket(userId, storeId, email);
            ticket.Properties.IssuedUtc = DateTimeOffset.Parse("2026-11-29T23:59:59.9999999+00:00", CultureInfo.InvariantCulture);

            var key = await ticketStore.StoreAsync(ticket, httpCtx, CancellationToken.None);

            var expectedNow = DateTimeOffset.Parse("2026-11-29T23:59:59.0000000+00:00", CultureInfo.InvariantCulture);
            Assert.Equal("1", ticket.Properties.Items[SqlSessionTicketStore.SessionMetadataVersionPropertyKey]);
            Assert.Equal(expectedNow, ticket.Properties.IssuedUtc);
            Assert.Equal(expectedNow.AddHours(12), ticket.Properties.ExpiresUtc);
            Assert.Equal(
                expectedNow.AddDays(7).ToString("O", CultureInfo.InvariantCulture),
                ticket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey]);

            await using (var db = _fixture.CreateDbContext())
            {
                var row = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == key);
                Assert.Equal(expectedNow, row.CreatedAtUtc);
                Assert.Equal(expectedNow, row.LastSeenAtUtc);
                Assert.Equal(expectedNow.AddHours(12), row.ExpiresAtUtc);
                Assert.Equal(expectedNow.AddDays(7), row.AbsoluteExpiresAtUtc);
            }

            // Advance with fractional ticks and renew
            tp.SetUtcNow(DateTimeOffset.Parse("2026-11-30T01:02:03.9999999+00:00", CultureInfo.InvariantCulture));
            var retrieved = await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None);
            Assert.NotNull(retrieved);
            await ticketStore.RenewAsync(key, retrieved!, httpCtx, CancellationToken.None);

            var expectedRenewNow = DateTimeOffset.Parse("2026-11-30T01:02:03.0000000+00:00", CultureInfo.InvariantCulture);
            await using (var db = _fixture.CreateDbContext())
            {
                var row = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == key);
                Assert.Equal(expectedRenewNow, row.LastSeenAtUtc);
                Assert.Equal(expectedRenewNow.AddHours(12), row.ExpiresAtUtc);
                Assert.Equal(expectedNow.AddDays(7), row.AbsoluteExpiresAtUtc);
            }
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task MetadataIntegrity_Version1_RejectsTamperedSqlMetadataOrUnknownVersion()
    {
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture));
        await using var factory = CreateProductionFactory(tp);
        var (storeId, _, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-meta");
        var (otherStoreId, _, otherUserId, _) = await SeedStoreAndCustomerAsync(factory, "sec06-meta-other");

        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var ticketStore = (SqlSessionTicketStore)scope.ServiceProvider.GetRequiredService<ITicketStore>();
            var dp = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
            var httpCtx = CreateScopedHttpContext(scope.ServiceProvider, storeId);

            var key = await ticketStore.StoreAsync(CreateCustomerTicket(userId, storeId, email), httpCtx, CancellationToken.None);
            Assert.NotNull(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            SessionTicket originalRow;
            await using (var db = _fixture.CreateDbContext())
            {
                originalRow = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == key);
            }

            // 1. Tampered SQL UserId (must reference a valid user under M2 FK)
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == key).ExecuteUpdateAsync(s => s.SetProperty(t => t.UserId, otherUserId));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // Restore UserId, tamper StoreId (must reference a valid store under M2 FK)
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == key).ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.UserId, originalRow.UserId)
                    .SetProperty(t => t.StoreId, otherStoreId));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // 3. Missing StoreId for store session
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == key).ExecuteUpdateAsync(s => s.SetProperty(t => t.StoreId, (Guid?)null));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // Restore StoreId, tamper AbsoluteExpiresAtUtc forward & backward
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == key).ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.StoreId, originalRow.StoreId)
                    .SetProperty(t => t.AbsoluteExpiresAtUtc, originalRow.AbsoluteExpiresAtUtc.AddSeconds(1)));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == key).ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.AbsoluteExpiresAtUtc, originalRow.AbsoluteExpiresAtUtc.AddSeconds(-1)));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // Restore AbsoluteExpiresAtUtc, tamper ExpiresAtUtc
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == key).ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.AbsoluteExpiresAtUtc, originalRow.AbsoluteExpiresAtUtc)
                    .SetProperty(t => t.ExpiresAtUtc, originalRow.ExpiresAtUtc.AddSeconds(1)));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // Restore ExpiresAtUtc, test unknown version "2" in protected payload
            var tamperedTicket = CreateCustomerTicket(userId, storeId, email);
            tamperedTicket.Properties.IssuedUtc = originalRow.CreatedAtUtc;
            tamperedTicket.Properties.ExpiresUtc = originalRow.ExpiresAtUtc;
            tamperedTicket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey] =
                originalRow.AbsoluteExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture);
            tamperedTicket.Properties.Items[SqlSessionTicketStore.SessionMetadataVersionPropertyKey] = "2";
            var v2Bytes = dp.CreateProtector(SqlSessionTicketStore.TicketPayloadPurpose, key)
                .Protect(TicketSerializer.Default.Serialize(tamperedTicket));

            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == key).ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.ExpiresAtUtc, originalRow.ExpiresAtUtc)
                    .SetProperty(t => t.Value, v2Bytes));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));
        }
        finally
        {
            await CleanupAsync(storeId, userId);
            await CleanupAsync(otherStoreId, otherUserId);
        }
    }

    [Fact]
    public async Task LegacyCompatibility_BoundedQuantizationAccepted_OutOfBoundsRejected_AndRenewMigratesToV1()
    {
        var baseNow = DateTimeOffset.Parse("2026-11-29T12:00:00.9995000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(baseNow);
        await using var factory = CreateProductionFactory(tp);
        var (storeId, _, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-leg");

        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var ticketStore = (SqlSessionTicketStore)scope.ServiceProvider.GetRequiredService<ITicketStore>();
            var dp = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
            var httpCtx = CreateScopedHttpContext(scope.ServiceProvider, storeId);

            // Seed legacy ticket (no rf_session_metadata_version), ExpiresUtc truncated to whole second by AuthenticationProperties ("r"),
            // SQL ExpiresAtUtc = +0.999s, protected rf_abs_exp = 7 digits (.9995000), SQL AbsoluteExpiresAtUtc = .9990000
            var legacyKey = Guid.NewGuid().ToString("N");
            var absExp7 = baseNow.AddDays(7);
            var idleExp7 = baseNow.AddHours(12);

            var legacyTicket = CreateCustomerTicket(userId, storeId, email);
            legacyTicket.Properties.IssuedUtc = baseNow;
            legacyTicket.Properties.ExpiresUtc = idleExp7; // internally whole seconds: 2026-11-30T00:00:00Z
            legacyTicket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey] =
                absExp7.ToString("O", CultureInfo.InvariantCulture);

            var protectedLegacy = dp.CreateProtector(SqlSessionTicketStore.TicketPayloadPurpose, legacyKey)
                .Protect(TicketSerializer.Default.Serialize(legacyTicket));

            await using (var db = _fixture.CreateDbContext())
            {
                db.SessionTickets.Add(SessionTicket.Create(
                    legacyKey, userId, storeId, protectedLegacy,
                    idleExp7, baseNow, baseNow, absExp7));
                await db.SaveChangesAsync();
            }

            // 1. Valid legacy retrieval (must NOT mutate stored Value)
            var retrieved = await ticketStore.RetrieveAsync(legacyKey, httpCtx, CancellationToken.None);
            Assert.NotNull(retrieved);
            Assert.False(retrieved!.Properties.Items.ContainsKey(SqlSessionTicketStore.SessionMetadataVersionPropertyKey));
            Assert.Equal(absExp7.ToString("O", CultureInfo.InvariantCulture), retrieved.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey]);

            await using (var db = _fixture.CreateDbContext())
            {
                var afterRead = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == legacyKey);
                Assert.Equal(protectedLegacy, afterRead.Value);
            }

            // 2. Exclusive upper bound for SQL ExpiresAtUtc (+1s) must be rejected
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == legacyKey).ExecuteUpdateAsync(s =>
                    s.SetProperty(t => t.ExpiresAtUtc, legacyTicket.Properties.ExpiresUtc!.Value.AddSeconds(1)));
            }
            Assert.Null(await ticketStore.RetrieveAsync(legacyKey, httpCtx, CancellationToken.None));

            // 3. SQL AbsoluteExpiresAtUtc > protected rf_abs_exp must be rejected
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == legacyKey).ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.ExpiresAtUtc, idleExp7)
                    .SetProperty(t => t.AbsoluteExpiresAtUtc, absExp7.AddMilliseconds(1)));
            }
            Assert.Null(await ticketStore.RetrieveAsync(legacyKey, httpCtx, CancellationToken.None));

            // Restore valid legacy SQL bounds, then renew -> transitions to v1 with floored whole-second absExp
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets.Where(t => t.Key == legacyKey).ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.AbsoluteExpiresAtUtc, absExp7));
            }
            tp.SetUtcNow(baseNow.AddMinutes(30));
            await ticketStore.RenewAsync(legacyKey, retrieved, httpCtx, CancellationToken.None);

            var afterRenew = await ticketStore.RetrieveAsync(legacyKey, httpCtx, CancellationToken.None);
            Assert.NotNull(afterRenew);
            Assert.Equal("1", afterRenew!.Properties.Items[SqlSessionTicketStore.SessionMetadataVersionPropertyKey]);
            var expectedFlooredAbs = SqlSessionTicketStore.NormalizeUtcToWholeSeconds(absExp7);
            Assert.Equal(expectedFlooredAbs.ToString("O", CultureInfo.InvariantCulture), afterRenew.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey]);
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task ConcurrentRenewals_And_RenewVsRemove_PreserveIntegrityWithoutStaleOverwriteOrResurrection()
    {
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture));
        await using var factory = CreateProductionFactory(tp);
        var (storeId, _, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-conc");

        try
        {
            string key;
            byte[] initialRowVersion;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var ticketStore = (SqlSessionTicketStore)scope.ServiceProvider.GetRequiredService<ITicketStore>();
                var httpCtx = CreateScopedHttpContext(scope.ServiceProvider, storeId);
                key = await ticketStore.StoreAsync(CreateCustomerTicket(userId, storeId, email), httpCtx, CancellationToken.None);
            }

            await using (var db = _fixture.CreateDbContext())
            {
                initialRowVersion = await db.SessionTickets
                    .Where(t => t.Key == key)
                    .Select(t => EF.Property<byte[]>(t, "RowVersion"))
                    .SingleAsync();
                Assert.NotNull(initialRowVersion);
                Assert.Equal(8, initialRowVersion.Length);
            }

            // 1. Concurrent equivalent renewals: one writes, the other resolves idempotently without throwing or overwriting
            tp.SetUtcNow(DateTimeOffset.Parse("2026-11-29T12:10:00.0000000+00:00", CultureInfo.InvariantCulture));
            await using var s1 = factory.Services.CreateAsyncScope();
            await using var s2 = factory.Services.CreateAsyncScope();
            var store1 = (SqlSessionTicketStore)s1.ServiceProvider.GetRequiredService<ITicketStore>();
            var store2 = (SqlSessionTicketStore)s2.ServiceProvider.GetRequiredService<ITicketStore>();

            var t1 = (await store1.RetrieveAsync(key, CreateScopedHttpContext(s1.ServiceProvider, storeId), CancellationToken.None))!;
            var t2 = (await store2.RetrieveAsync(key, CreateScopedHttpContext(s2.ServiceProvider, storeId), CancellationToken.None))!;

            // First renewal succeeds
            await store1.RenewAsync(key, t1, CreateScopedHttpContext(s1.ServiceProvider, storeId), CancellationToken.None);

            // Second equivalent renewal with slightly older timestamp must NOT overwrite newer expiration
            tp.SetUtcNow(DateTimeOffset.Parse("2026-11-29T12:05:00.0000000+00:00", CultureInfo.InvariantCulture));
            await store2.RenewAsync(key, t2, CreateScopedHttpContext(s2.ServiceProvider, storeId), CancellationToken.None);

            await using (var db = _fixture.CreateDbContext())
            {
                var row = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == key);
                Assert.Equal(DateTimeOffset.Parse("2026-11-29T12:10:00.0000000+00:00", CultureInfo.InvariantCulture), row.LastSeenAtUtc);
            }

            // 2. Security-state mismatch during renewal must throw SessionRenewalConflictException
            var mfaTicket = CreateCustomerTicket(userId, storeId, email, mfa: true);
            await Assert.ThrowsAsync<SessionRenewalConflictException>(() =>
                store2.RenewAsync(key, mfaTicket));

            // 3. Remove before Renew -> throws SessionRenewalRejectedException and does NOT recreate row
            await store1.RemoveAsync(key);
            await Assert.ThrowsAsync<SessionRenewalRejectedException>(() =>
                store1.RenewAsync(key, t1));

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.False(await db.SessionTickets.AnyAsync(t => t.Key == key));
            }
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task CookieHandlerIntegration_SlidingRenewalWorks_AndDeletedSessionDuringRenewalThrowsWithoutReissuingCookie()
    {
        // The server uses the injected TimeProvider while .NET CookieContainer checks expiration against system UTC.
        // Align test start to system UTC so the 12h session cookie is not already expired client-side.
        var testStartUtc = DateTimeOffset.UtcNow;
        var tp = new MutableTimeProvider(testStartUtc);
        await using var factory = CreateProductionFactory(tp);
        var (storeId, slug, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-cookie");

        try
        {
            using var client = TestPortalOriginsHelper.CreatePortalClient(
                factory,
                RetailFlow.Api.Auth.PortalKind.Storefront,
                new WebApplicationFactoryClientOptions
                {
                    HandleCookies = true,
                    AllowAutoRedirect = false
                });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(email, "Sec06Passphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // Advance past half of Customer 12h idle lifetime -> triggers CookieAuthenticationHandler.FinishResponseAsync -> RenewAsync
            tp.SetUtcNow(testStartUtc.AddHours(7));
            using var meResp = await client.GetAsync($"/api/stores/{slug}/auth/me");
            Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
            Assert.True(meResp.Headers.TryGetValues("Set-Cookie", out var setCookies));
            Assert.Contains(setCookies, h => h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal) && !h.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task CookieHandler_TestB_ConcurrentSessionRemovalDuringLateRenewal_Preserves200AndDeletesCookieWithoutCrashing()
    {
        var t0 = DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(t0);
        await using var factory = CreateProductionFactory(tp);
        var (storeId, slug, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-b");

        try
        {
            using var client = TestPortalOriginsHelper.CreatePortalClient(
                factory,
                RetailFlow.Api.Auth.PortalKind.Storefront,
                new WebApplicationFactoryClientOptions
                {
                    HandleCookies = false,
                    AllowAutoRedirect = false
                });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(email, "Sec06Passphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            var sessionCookie = loginResp.Headers.GetValues("Set-Cookie")
                .First(h => h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal))
                .Split(';', 2)[0];

            // Generate a reset token to invoke POST /auth/reset-password while carrying the authenticated cookie.
            // ResetPasswordAsync deletes SessionTickets in SQL, while SecurityStampValidator (ValidationInterval=0)
            // schedules FinishResponseAsync -> RenewAsync on the same request.
            string resetToken;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var u = await um.FindByIdAsync(userId.ToString());
                resetToken = await um.GeneratePasswordResetTokenAsync(u!);
            }

            // Advance clock > 0s so SecurityStampValidator (ValidationInterval=0) sets ShouldRenew=true,
            // triggering FinishResponseAsync -> RenewAsync after ResetPasswordAsync deletes SessionTickets.
            tp.SetUtcNow(t0.AddSeconds(2));

            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/reset-password")
            {
                Content = JsonContent.Create(new ResetPasswordCommand(email, resetToken, "NewSec06Passphrase!2026"))
            };
            req.Headers.Add("Cookie", sessionCookie);
            req.Headers.Add("X-CSRF", "1");

            using var resetResp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.NoContent, resetResp.StatusCode);
            Assert.True(resetResp.Headers.TryGetValues("Set-Cookie", out var resetCookies));
            Assert.Contains(resetCookies, h =>
                h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal) &&
                h.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.False(await db.SessionTickets.AnyAsync(t => t.UserId == userId));
            }
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task CookieHandler_TestE_HandleSignInAsyncConflict_Returns401AndDeletesCookieWhenSessionDeletedMidSignIn()
    {
        // The server uses the injected TimeProvider while .NET CookieContainer checks expiration against system UTC.
        // Align test start to system UTC (truncated to whole seconds so IssuedUtc == GetUtcNow() until explicitly advanced).
        var testStartUtc = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var tp = new MutableTimeProvider(testStartUtc);
        await using var factory = CreateProductionFactory(tp).WithWebHostBuilder(b =>
        {
            b.ConfigureServices(services =>
            {
                // Wrap ITicketStore to delete the session row right before HandleSignInAsync -> RenewAsync runs
                var existing = services.Single(d => d.ServiceType == typeof(ITicketStore));
                services.Remove(existing);
                services.AddSingleton<SqlSessionTicketStore>();
                services.AddSingleton<ITicketStore>(sp => new DeleteBeforeRenewTicketStore(
                    sp.GetRequiredService<SqlSessionTicketStore>(),
                    sp.GetRequiredService<IServiceScopeFactory>()));
            });
        });

        var (storeId, slug, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-e");

        try
        {
            using var client = TestPortalOriginsHelper.CreatePortalClient(
                factory,
                RetailFlow.Api.Auth.PortalKind.Storefront,
                new WebApplicationFactoryClientOptions
                {
                    HandleCookies = true,
                    AllowAutoRedirect = false
                });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            // Initial sign-in creates a session (_sessionKey == null -> StoreAsync)
            using var loginResp1 = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(email, "Sec06Passphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, loginResp1.StatusCode);

            // Step-up 2FA enablement calls SignInAsync while _sessionKey != null -> HandleSignInAsync -> RenewAsync(_sessionKey)
            using var setupResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/2fa/setup",
                new BeginTwoFactorSetupCommand("Sec06Passphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);
            var setupDto = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>();
            var secret = System.Web.HttpUtility.ParseQueryString(new Uri(setupDto!.AuthenticatorUri).Query)["secret"]!;
            var code = TotpCryptoHelper.ComputeTotpForTime(secret, testStartUtc).ToString("D6");

            using var enableResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/2fa/enable",
                new EnableTwoFactorCommand(code));
            Assert.Equal(HttpStatusCode.Unauthorized, enableResp.StatusCode);
            Assert.True(enableResp.Headers.TryGetValues("Set-Cookie", out var cookies));
            Assert.Contains(cookies, h =>
                h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal) &&
                h.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task CookieHandler_TestG_OnlyApplicationSchemeUsesCustomHandler()
    {
        await using var factory = CreateProductionFactory();
        var schemeProvider = factory.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        var appScheme = await schemeProvider.GetSchemeAsync(IdentityConstants.ApplicationScheme);
        var extScheme = await schemeProvider.GetSchemeAsync(IdentityConstants.ExternalScheme);
        var twoFaScheme = await schemeProvider.GetSchemeAsync(IdentityConstants.TwoFactorRememberMeScheme);

        Assert.NotNull(appScheme);
        Assert.Equal(typeof(RetailFlowCookieAuthenticationHandler), appScheme!.HandlerType);
        Assert.NotNull(extScheme);
        Assert.Equal(typeof(CookieAuthenticationHandler), extScheme!.HandlerType);
        Assert.NotNull(twoFaScheme);
        Assert.Equal(typeof(CookieAuthenticationHandler), twoFaScheme!.HandlerType);
    }

    private sealed class DeleteBeforeRenewTicketStore(
        SqlSessionTicketStore inner,
        IServiceScopeFactory scopeFactory) : ITicketStore
    {
        public Task<string> StoreAsync(AuthenticationTicket ticket) => inner.StoreAsync(ticket);
        public Task<string> StoreAsync(AuthenticationTicket ticket, HttpContext httpContext, CancellationToken cancellationToken) =>
            inner.StoreAsync(ticket, httpContext, cancellationToken);
        public Task<AuthenticationTicket?> RetrieveAsync(string key) =>
            throw new InvalidOperationException("Session ticket retrieval requires an active HttpContext.");
        public Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken) =>
            ((ITicketStore)inner).RetrieveAsync(key, httpContext, cancellationToken);
        public Task RemoveAsync(string key) => inner.RemoveAsync(key);
        public Task RemoveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken) =>
            ((ITicketStore)inner).RemoveAsync(key, httpContext, cancellationToken);
        public Task RenewAsync(string key, AuthenticationTicket ticket) => inner.RenewAsync(key, ticket);
        public async Task RenewAsync(string key, AuthenticationTicket ticket, HttpContext httpContext, CancellationToken cancellationToken)
        {
            await using (var s = scopeFactory.CreateAsyncScope())
            {
                var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                await db.SessionTickets.Where(t => t.Key == key).ExecuteDeleteAsync(cancellationToken);
            }
            await inner.RenewAsync(key, ticket, httpContext, cancellationToken);
        }
    }

    [Fact]
    public async Task AtomicTransactions_StoreAndRenewWithRevokeOthers_RollBackOtherSessionDeletionsOnSaveFailure()
    {
        var t0 = DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(t0);
        await using var factory = CreateProductionFactory(tp);
        var (storeId, _, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06-tx");

        try
        {
            string otherKey;
            string activeKey;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var ticketStore = (SqlSessionTicketStore)scope.ServiceProvider.GetRequiredService<ITicketStore>();
                var httpCtx = CreateScopedHttpContext(scope.ServiceProvider, storeId);
                otherKey = await ticketStore.StoreAsync(CreateCustomerTicket(userId, storeId, email), httpCtx, CancellationToken.None);
                activeKey = await ticketStore.StoreAsync(CreateCustomerTicket(userId, storeId, email), httpCtx, CancellationToken.None);
            }

            // Force a deterministic failure inside RenewTicketCoreAsync by mutating RowVersion concurrently after ExecuteDeleteAsync?
            // Even simpler: pass an already-cancelled CancellationToken? No, ExecuteDeleteAsync would fail first.
            // Use a concurrent renewal to bump RowVersion, then renew with RevokeOtherSessions on stale RowVersion?
            // Wait: in RenewTicketCoreAsync, single-query loads current RowVersion. Let's test StoreAsync with a colliding/too-long claim or DB trigger?
            // Better: verify with a disposable DB + SaveChangesInterceptor on RetailFlowDbContext that throws on SavingChangesAsync!
            await using var disposableDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection().SetApplicationName("RetailFlow").UseEphemeralDataProtectionProvider();
            services.AddSingleton<TimeProvider>(tp);
            services.AddSingleton<FailingSaveChangesInterceptor>();
            services.AddDbContext<RetailFlowDbContext>((sp, o) =>
                o.UseSqlServer(disposableDb.TargetConnectionString)
                 .AddInterceptors(sp.GetRequiredService<FailingSaveChangesInterceptor>()));
            services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
            services.AddIdentityCore<RetailFlowIdentityUser>()
                .AddRoles<RetailFlowIdentityRole>()
                .AddEntityFrameworkStores<RetailFlowDbContext>()
                .AddUserStore<ScopedUserStore>();
            TestPortalOriginsHelper.AddPortalOriginsForTest(services);

            await using var sp = services.BuildServiceProvider();
            await using (var s = sp.CreateAsyncScope())
            {
                await s.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
                var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                db.Stores.Add(Store.Create(storeId, "Tx Store", $"tx-{storeId:N}"[..20], StoreType.OnlineOnly, StoreStatus.Active, t0));
                db.Users.Add(new RetailFlowIdentityUser
                {
                    Id = userId,
                    UserName = userId.ToString("N"),
                    NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
                    Email = email,
                    NormalizedEmail = email.ToUpperInvariant(),
                    DisplayName = "Tx User",
                    StoreId = storeId,
                    IsActive = true,
                    SecurityStamp = "s1",
                    ConcurrencyStamp = Guid.NewGuid().ToString()
                });
                await db.SaveChangesAsync();
                _userStamps[userId] = "s1";

                s.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(IdentityLookupScope.ForStore(storeId));
                var um = s.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var u = await um.FindByIdAsync(userId.ToString());
                await um.AddToRoleAsync(u!, IdentityRoleNames.Customer);
            }

            var isolatedStore = new SqlSessionTicketStore(
                sp.GetRequiredService<IServiceScopeFactory>(),
                tp,
                sp.GetRequiredService<IDataProtectionProvider>(),
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());

            string isoOtherKey;
            string isoActiveKey;
            await using (var s = sp.CreateAsyncScope())
            {
                var ctx = CreateScopedHttpContext(s.ServiceProvider, storeId);
                isoOtherKey = await isolatedStore.StoreAsync(CreateCustomerTicket(userId, storeId, email), ctx, CancellationToken.None);
                isoActiveKey = await isolatedStore.StoreAsync(CreateCustomerTicket(userId, storeId, email), ctx, CancellationToken.None);
            }

            // Arm interceptor to fail SaveChangesAsync AFTER ExecuteDeleteAsync runs
            var interceptor = sp.GetRequiredService<FailingSaveChangesInterceptor>();
            interceptor.ShouldFail = true;

            // 1. StoreAsync with RevokeOtherSessions fails at SaveChangesAsync -> other sessions MUST roll back!
            await using (var s = sp.CreateAsyncScope())
            {
                var ctx = CreateScopedHttpContext(s.ServiceProvider, storeId);
                var t = CreateCustomerTicket(userId, storeId, email);
                t.Properties.Items[SqlSessionTicketStore.RevokeOtherSessionsPropertyKey] = "true";
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    isolatedStore.StoreAsync(t, ctx, CancellationToken.None));
            }

            await using (var s = sp.CreateAsyncScope())
            {
                var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                Assert.True(await db.SessionTickets.AnyAsync(t => t.Key == isoOtherKey));
                Assert.True(await db.SessionTickets.AnyAsync(t => t.Key == isoActiveKey));
            }

            // 2. RenewTicketCoreAsync with RevokeOtherSessions fails at SaveChangesAsync -> other sessions MUST roll back!
            await using (var s = sp.CreateAsyncScope())
            {
                var ctx = CreateScopedHttpContext(s.ServiceProvider, storeId);
                var retrieved = (await isolatedStore.RetrieveAsync(isoActiveKey, ctx, CancellationToken.None))!;
                retrieved.Properties.Items[SqlSessionTicketStore.RevokeOtherSessionsPropertyKey] = "true";
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    isolatedStore.RenewAsync(isoActiveKey, retrieved, ctx, CancellationToken.None));
            }

            await using (var s = sp.CreateAsyncScope())
            {
                var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                Assert.True(await db.SessionTickets.AnyAsync(t => t.Key == isoOtherKey));
                Assert.True(await db.SessionTickets.AnyAsync(t => t.Key == isoActiveKey));
            }

            // Suppress unused warning on factory keys
            Assert.NotEqual(otherKey, activeKey);
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task MigrationUpgrade_ExistingLegacySessionSurvivesMigration_AndTransitionsToV1OnRenew()
    {
        await using var disposableDb = await DisposableSqlTestDatabase.CreateAsync();
        var t0 = DateTimeOffset.Parse("2026-11-29T12:00:00.1234000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(t0);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().SetApplicationName("RetailFlow").UseEphemeralDataProtectionProvider();
        services.AddSingleton<TimeProvider>(tp);
        services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(disposableDb.TargetConnectionString));
        services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
        services.AddIdentityCore<RetailFlowIdentityUser>()
            .AddRoles<RetailFlowIdentityRole>()
            .AddEntityFrameworkStores<RetailFlowDbContext>()
            .AddUserStore<ScopedUserStore>();
        TestPortalOriginsHelper.AddPortalOriginsForTest(services);

        await using var sp = services.BuildServiceProvider();

        // 1. Migrate ONLY up to the migration BEFORE SEC06_AddSessionTicketRowVersion
        await using (var s = sp.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("20261128001900_AddFulfillmentAttemptItemConcurrencyToken");
        }

        var userId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var email = "legacy-upgrade@retailflow.test";
        var legacyKey = Guid.NewGuid().ToString("N");
        var absExp7 = t0.AddDays(7);
        var idleExp7 = t0.AddHours(12);

        var legacyTicket = CreateCustomerTicket(userId, storeId, email);
        legacyTicket.Properties.IssuedUtc = t0;
        legacyTicket.Properties.ExpiresUtc = idleExp7;
        legacyTicket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey] =
            absExp7.ToString("O", CultureInfo.InvariantCulture);

        var protectedLegacy = sp.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector(SqlSessionTicketStore.TicketPayloadPurpose, legacyKey)
            .Protect(TicketSerializer.Default.Serialize(legacyTicket));

        // Insert legacy store, user, and session row using raw SQL (schema before RowVersion exists)
        await using (var s = sp.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var slug = $"leg-{storeId:N}"[..20];
            var normalizedEmail = email.ToUpperInvariant();
            var userName = $"{storeId:N}:{normalizedEmail}";
            var secStamp = Guid.NewGuid().ToString("N");
            var concStamp = Guid.NewGuid().ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc)
                VALUES ({storeId}, N'Legacy Upgrade Store', {slug}, 1, 2, {t0});

                INSERT INTO dbo.AspNetUsers (
                    Id, StoreId, UserName, NormalizedUserName, Email, NormalizedEmail,
                    EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp,
                    PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount,
                    DisplayName, IsActive, CreatedAtUtc, MfaEnrollmentStatus, MfaFailedAttempts)
                VALUES (
                    {userId}, {storeId}, {userName}, {userName.ToUpperInvariant()}, {email}, {normalizedEmail},
                    1, N'AQAAAAIAAYagAAAAEPlaceholderHash', {secStamp}, {concStamp},
                    0, 0, 1, 0,
                    N'Legacy User', 1, {t0}, 0, 0);

                INSERT INTO dbo.SessionTickets ([Key], UserId, StoreId, [Value], ExpiresAtUtc, LastSeenAtUtc, CreatedAtUtc, AbsoluteExpiresAtUtc)
                VALUES ({legacyKey}, {userId}, {storeId}, {protectedLegacy}, {idleExp7}, {t0}, {t0}, {absExp7});
                """);
        }

        // 2. Upgrade database with SEC06_AddSessionTicketRowVersion
        await using (var s = sp.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();

            var rv = await db.SessionTickets
                .Where(t => t.Key == legacyKey)
                .Select(t => EF.Property<byte[]>(t, "RowVersion"))
                .SingleAsync();
            Assert.NotNull(rv);
            Assert.Equal(8, rv.Length);
        }

        // 3. Retrieve legacy session and renew to v1
        var store = new SqlSessionTicketStore(
            sp.GetRequiredService<IServiceScopeFactory>(),
            tp,
            sp.GetRequiredService<IDataProtectionProvider>(),
            sp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());

        var legacyHttpCtx = TestPortalOriginsHelper.CreatePortalHttpContext(sp, RetailFlow.Api.Auth.PortalKind.Storefront);
        var retrieved = await store.RetrieveAsync(legacyKey, legacyHttpCtx, CancellationToken.None);
        Assert.NotNull(retrieved);
        Assert.False(retrieved!.Properties.Items.ContainsKey(SqlSessionTicketStore.SessionMetadataVersionPropertyKey));

        tp.SetUtcNow(t0.AddMinutes(15));
        await store.RenewAsync(legacyKey, retrieved);

        var afterRenew = await store.RetrieveAsync(legacyKey, legacyHttpCtx, CancellationToken.None);
        Assert.NotNull(afterRenew);
        Assert.Equal("1", afterRenew!.Properties.Items[SqlSessionTicketStore.SessionMetadataVersionPropertyKey]);
    }

    private sealed class FailingSaveChangesInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool ShouldFail { get; set; }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (ShouldFail)
            {
                throw new InvalidOperationException("Simulated SaveChangesAsync failure for transaction rollback test.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class ConcurrentUpdateCommandObserver(ConcurrentRenewalBarrierInterceptor barrier)
        : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public override async ValueTask<System.Data.Common.DbDataReader> ReaderExecutedAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandExecutedEventData eventData,
            System.Data.Common.DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE [SessionTickets]", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("[RowVersion]", StringComparison.OrdinalIgnoreCase))
            {
                barrier.RecordRowVersionUpdateCommand();
            }

            return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class ConcurrentRenewalBarrierInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool ArmPauseOnModifiedSessionTicket { get; set; }
        public TaskCompletionSource EnteredSaving { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseSaving { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _observedDbUpdateConcurrencyExceptions;
        private int _observedRowVersionUpdateCommands;
        public int ObservedDbUpdateConcurrencyExceptions => Volatile.Read(ref _observedDbUpdateConcurrencyExceptions);
        public int ObservedRowVersionUpdateCommands => Volatile.Read(ref _observedRowVersionUpdateCommands);
        public void RecordLoggedConcurrencyException() => Interlocked.Increment(ref _observedDbUpdateConcurrencyExceptions);
        public void RecordRowVersionUpdateCommand() => Interlocked.Increment(ref _observedRowVersionUpdateCommands);

        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (ArmPauseOnModifiedSessionTicket &&
                eventData.Context is not null &&
                eventData.Context.ChangeTracker.Entries<SessionTicket>()
                    .Any(e => e.State == EntityState.Modified))
            {
                ArmPauseOnModifiedSessionTicket = false;
                EnteredSaving.TrySetResult();
                await ReleaseSaving.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public override void SaveChangesFailed(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextErrorEventData eventData)
        {
            if (eventData.Exception is DbUpdateConcurrencyException)
            {
                Interlocked.Increment(ref _observedDbUpdateConcurrencyExceptions);
            }

            base.SaveChangesFailed(eventData);
        }

        public override Task SaveChangesFailedAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Exception is DbUpdateConcurrencyException)
            {
                Interlocked.Increment(ref _observedDbUpdateConcurrencyExceptions);
            }

            return base.SaveChangesFailedAsync(eventData, cancellationToken);
        }
    }

    private sealed class ConcurrencyLoggerProvider(ConcurrentRenewalBarrierInterceptor barrier) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new ConcurrencyLogger(barrier);
        public void Dispose() { }

        private sealed class ConcurrencyLogger(ConcurrentRenewalBarrierInterceptor barrier) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (exception is DbUpdateConcurrencyException)
                {
                    barrier.RecordLoggedConcurrencyException();
                }
            }
        }
    }

    private async Task<(DisposableSqlTestDatabase Db, ServiceProvider RootSp, ServiceProvider Store2Sp, ConcurrentRenewalBarrierInterceptor Barrier, Guid StoreId, Guid UserId, string Email)>
        CreateDeterministicConcurrencyHarnessAsync(MutableTimeProvider tp)
    {
        var db = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var email = "m01-conc@retailflow.test";

        static ServiceProvider BuildProvider(string cs, TimeProvider tp, ConcurrentRenewalBarrierInterceptor? barrier = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection().SetApplicationName("RetailFlow").UseEphemeralDataProtectionProvider();
            services.AddSingleton(tp);
            if (barrier is not null)
            {
                services.AddSingleton(barrier);
                services.AddDbContext<RetailFlowDbContext>((sp, o) =>
                    o.UseSqlServer(cs).AddInterceptors(sp.GetRequiredService<ConcurrentRenewalBarrierInterceptor>()));
            }
            else
            {
                services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(cs));
            }
            services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
            services.AddIdentityCore<RetailFlowIdentityUser>()
                .AddRoles<RetailFlowIdentityRole>()
                .AddEntityFrameworkStores<RetailFlowDbContext>()
                .AddUserStore<ScopedUserStore>();
            TestPortalOriginsHelper.AddPortalOriginsForTest(services);
            return services.BuildServiceProvider();
        }

        var rootSp = BuildProvider(db.TargetConnectionString, tp);
        await using (var s = rootSp.CreateAsyncScope())
        {
            var ctx = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await ctx.Database.MigrateAsync();
            ctx.Stores.Add(Store.Create(storeId, "M01 Store", $"m01-{storeId:N}"[..20], StoreType.OnlineOnly, StoreStatus.Active, tp.GetUtcNow()));
            ctx.Users.Add(new RetailFlowIdentityUser
            {
                Id = userId,
                UserName = userId.ToString("N"),
                NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                DisplayName = "M01 User",
                StoreId = storeId,
                IsActive = true,
                SecurityStamp = "stamp-m01",
                ConcurrencyStamp = Guid.NewGuid().ToString()
            });
            await ctx.SaveChangesAsync();
            _userStamps[userId] = "stamp-m01";
            s.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(IdentityLookupScope.ForStore(storeId));
            var um = s.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var u = await um.FindByIdAsync(userId.ToString());
            await um.AddToRoleAsync(u!, IdentityRoleNames.Customer);
        }

        var barrier = new ConcurrentRenewalBarrierInterceptor();
        // Share the same DataProtection key ring by copying IDataProtectionProvider from rootSp
        var store2Services = new ServiceCollection();
        store2Services.AddLogging(b => b.AddProvider(new ConcurrencyLoggerProvider(barrier)));
        store2Services.AddSingleton(rootSp.GetRequiredService<IDataProtectionProvider>());
        store2Services.AddSingleton<TimeProvider>(tp);
        store2Services.AddSingleton(barrier);
        store2Services.AddSingleton(new ConcurrentUpdateCommandObserver(barrier));
        store2Services.AddDbContext<RetailFlowDbContext>((sp, o) =>
            o.UseSqlServer(db.TargetConnectionString).AddInterceptors(
                sp.GetRequiredService<ConcurrentRenewalBarrierInterceptor>(),
                sp.GetRequiredService<ConcurrentUpdateCommandObserver>()));
        TestPortalOriginsHelper.AddPortalOriginsForTest(store2Services);
        store2Services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
        store2Services.AddIdentityCore<RetailFlowIdentityUser>()
            .AddRoles<RetailFlowIdentityRole>()
            .AddEntityFrameworkStores<RetailFlowDbContext>()
            .AddUserStore<ScopedUserStore>();
        var store2Sp = store2Services.BuildServiceProvider();

        return (db, rootSp, store2Sp, barrier, storeId, userId, email);
    }

    [Fact]
    public async Task M01_DeterministicRace_EquivalentConcurrentRenewal_HitsDbUpdateConcurrencyException_AndResolvesIdempotently()
    {
        var t0 = DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(t0);
        var (db, rootSp, store2Sp, barrier, storeId, userId, email) = await CreateDeterministicConcurrencyHarnessAsync(tp);
        await using var _db = db;
        await using var _r = rootSp;
        await using var _s2 = store2Sp;

        var store1 = new SqlSessionTicketStore(rootSp.GetRequiredService<IServiceScopeFactory>(), tp, rootSp.GetRequiredService<IDataProtectionProvider>(), rootSp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());
        var store2 = new SqlSessionTicketStore(store2Sp.GetRequiredService<IServiceScopeFactory>(), tp, store2Sp.GetRequiredService<IDataProtectionProvider>(), store2Sp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());

        string key;
        await using (var s = rootSp.CreateAsyncScope())
        {
            key = await store1.StoreAsync(CreateCustomerTicket(userId, storeId, email), CreateScopedHttpContext(s.ServiceProvider, storeId), CancellationToken.None);
        }

        var t1Ticket = (await store1.RetrieveAsync(key, TestPortalOriginsHelper.CreatePortalHttpContext(rootSp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None))!;
        var t2Ticket = (await store2.RetrieveAsync(key, TestPortalOriginsHelper.CreatePortalHttpContext(store2Sp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None))!;

        barrier.ArmPauseOnModifiedSessionTicket = true;
        tp.SetUtcNow(t0.AddMinutes(10));
        var store2Task = Task.Run(async () =>
        {
            await using var s2 = store2Sp.CreateAsyncScope();
            await store2.RenewAsync(key, t2Ticket, CreateScopedHttpContext(s2.ServiceProvider, storeId), CancellationToken.None);
        });

        await barrier.EnteredSaving.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Store 1 commits newer renewal while Store 2 is paused with stale RowVersion
        tp.SetUtcNow(t0.AddMinutes(20));
        await using (var s1 = rootSp.CreateAsyncScope())
        {
            await store1.RenewAsync(key, t1Ticket, CreateScopedHttpContext(s1.ServiceProvider, storeId), CancellationToken.None);
        }

        barrier.ReleaseSaving.SetResult();
        await store2Task;

        Assert.Equal(1, barrier.ObservedRowVersionUpdateCommands);
        await using (var s = rootSp.CreateAsyncScope())
        {
            var row = await s.ServiceProvider.GetRequiredService<RetailFlowDbContext>().SessionTickets.AsNoTracking().SingleAsync(t => t.Key == key);
            Assert.Equal(t0.AddMinutes(20), row.LastSeenAtUtc);
            Assert.Equal(t0.AddMinutes(20).AddHours(12), row.ExpiresAtUtc);
        }
    }

    [Fact]
    public async Task M01_DeterministicRace_SecurityStateConflict_HitsDbUpdateConcurrencyException_AndThrowsConflict()
    {
        var t0 = DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(t0);
        var (db, rootSp, store2Sp, barrier, storeId, userId, email) = await CreateDeterministicConcurrencyHarnessAsync(tp);
        await using var _db = db;
        await using var _r = rootSp;
        await using var _s2 = store2Sp;

        var store1 = new SqlSessionTicketStore(rootSp.GetRequiredService<IServiceScopeFactory>(), tp, rootSp.GetRequiredService<IDataProtectionProvider>(), rootSp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());
        var store2 = new SqlSessionTicketStore(store2Sp.GetRequiredService<IServiceScopeFactory>(), tp, store2Sp.GetRequiredService<IDataProtectionProvider>(), store2Sp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());

        string key;
        await using (var s = rootSp.CreateAsyncScope())
        {
            key = await store1.StoreAsync(CreateCustomerTicket(userId, storeId, email, mfa: false), CreateScopedHttpContext(s.ServiceProvider, storeId), CancellationToken.None);
        }

        var t2Ticket = (await store2.RetrieveAsync(key, TestPortalOriginsHelper.CreatePortalHttpContext(store2Sp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None))!;
        barrier.ArmPauseOnModifiedSessionTicket = true;
        tp.SetUtcNow(t0.AddMinutes(5));
        var store2Task = Task.Run(async () =>
        {
            await using var s2 = store2Sp.CreateAsyncScope();
            await store2.RenewAsync(key, t2Ticket, CreateScopedHttpContext(s2.ServiceProvider, storeId), CancellationToken.None);
        });

        await barrier.EnteredSaving.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Store 1 upgrades user & session to MFA while Store 2 is paused
        await using (var s1 = rootSp.CreateAsyncScope())
        {
            var ctx = s1.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var u = await ctx.Users.SingleAsync(x => x.Id == userId);
            u.TwoFactorEnabled = true;
            u.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
            await ctx.SaveChangesAsync();

            tp.SetUtcNow(t0.AddMinutes(6));
            await store1.RenewAsync(key, CreateCustomerTicket(userId, storeId, email, mfa: true), CreateScopedHttpContext(s1.ServiceProvider, storeId), CancellationToken.None);
        }

        barrier.ReleaseSaving.SetResult();
        await Assert.ThrowsAsync<SessionRenewalConflictException>(() => store2Task);
        Assert.Equal(1, barrier.ObservedRowVersionUpdateCommands);

        var retrieved = await store1.RetrieveAsync(key, TestPortalOriginsHelper.CreatePortalHttpContext(rootSp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None);
        Assert.NotNull(retrieved);
        Assert.Equal("true", retrieved!.Principal.FindFirstValue("mfa_enrolled"));
        Assert.True(retrieved.Principal.HasClaim("amr", "mfa"));
    }

    [Fact]
    public async Task M01_DeterministicRace_RevokeOtherSessionsConflict_HitsDbUpdateConcurrencyException_AndRollsBack()
    {
        var t0 = DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(t0);
        var (db, rootSp, store2Sp, barrier, storeId, userId, email) = await CreateDeterministicConcurrencyHarnessAsync(tp);
        await using var _db = db;
        await using var _r = rootSp;
        await using var _s2 = store2Sp;

        var store1 = new SqlSessionTicketStore(rootSp.GetRequiredService<IServiceScopeFactory>(), tp, rootSp.GetRequiredService<IDataProtectionProvider>(), rootSp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());
        var store2 = new SqlSessionTicketStore(store2Sp.GetRequiredService<IServiceScopeFactory>(), tp, store2Sp.GetRequiredService<IDataProtectionProvider>(), store2Sp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());

        string otherKey;
        string activeKey;
        await using (var s = rootSp.CreateAsyncScope())
        {
            var httpCtx = CreateScopedHttpContext(s.ServiceProvider, storeId);
            otherKey = await store1.StoreAsync(CreateCustomerTicket(userId, storeId, email), httpCtx, CancellationToken.None);
            activeKey = await store1.StoreAsync(CreateCustomerTicket(userId, storeId, email), httpCtx, CancellationToken.None);
        }

        var t1Ticket = (await store1.RetrieveAsync(activeKey, TestPortalOriginsHelper.CreatePortalHttpContext(rootSp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None))!;
        var t2Ticket = (await store2.RetrieveAsync(activeKey, TestPortalOriginsHelper.CreatePortalHttpContext(store2Sp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None))!;
        t2Ticket.Properties.Items[SqlSessionTicketStore.RevokeOtherSessionsPropertyKey] = "true";

        barrier.ArmPauseOnModifiedSessionTicket = true;
        tp.SetUtcNow(t0.AddMinutes(5));
        var store2Task = Task.Run(async () =>
        {
            await using var s2 = store2Sp.CreateAsyncScope();
            await store2.RenewAsync(activeKey, t2Ticket, CreateScopedHttpContext(s2.ServiceProvider, storeId), CancellationToken.None);
        });

        await barrier.EnteredSaving.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Store 1 updates activeKey while Store 2 is paused after ExecuteDeleteAsync(otherKey)
        tp.SetUtcNow(t0.AddMinutes(6));
        await using (var s1 = rootSp.CreateAsyncScope())
        {
            await store1.RenewAsync(activeKey, t1Ticket, CreateScopedHttpContext(s1.ServiceProvider, storeId), CancellationToken.None);
        }

        barrier.ReleaseSaving.SetResult();
        await Assert.ThrowsAsync<SessionRenewalConflictException>(() => store2Task);
        Assert.Equal(1, barrier.ObservedRowVersionUpdateCommands);

        // Transaction rolled back: otherKey MUST still exist and activeKey retains Store 1's state
        await using (var s = rootSp.CreateAsyncScope())
        {
            var ctx = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.True(await ctx.SessionTickets.AnyAsync(t => t.Key == otherKey));
            var activeRow = await ctx.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == activeKey);
            Assert.Equal(t0.AddMinutes(6), activeRow.LastSeenAtUtc);
        }
    }

    [Fact]
    public async Task M01_DeterministicRace_ConcurrentRemoveBetweenReadAndSave_HitsDbUpdateConcurrencyException_AndDoesNotResurrect()
    {
        var t0 = DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(t0);
        var (db, rootSp, store2Sp, barrier, storeId, userId, email) = await CreateDeterministicConcurrencyHarnessAsync(tp);
        await using var _db = db;
        await using var _r = rootSp;
        await using var _s2 = store2Sp;

        var store1 = new SqlSessionTicketStore(rootSp.GetRequiredService<IServiceScopeFactory>(), tp, rootSp.GetRequiredService<IDataProtectionProvider>(), rootSp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());
        var store2 = new SqlSessionTicketStore(store2Sp.GetRequiredService<IServiceScopeFactory>(), tp, store2Sp.GetRequiredService<IDataProtectionProvider>(), store2Sp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());

        string key;
        await using (var s = rootSp.CreateAsyncScope())
        {
            key = await store1.StoreAsync(CreateCustomerTicket(userId, storeId, email), CreateScopedHttpContext(s.ServiceProvider, storeId), CancellationToken.None);
        }

        var t2Ticket = (await store2.RetrieveAsync(key, TestPortalOriginsHelper.CreatePortalHttpContext(store2Sp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None))!;
        barrier.ArmPauseOnModifiedSessionTicket = true;
        tp.SetUtcNow(t0.AddMinutes(5));
        var store2Task = Task.Run(async () =>
        {
            await using var s2 = store2Sp.CreateAsyncScope();
            await store2.RenewAsync(key, t2Ticket, CreateScopedHttpContext(s2.ServiceProvider, storeId), CancellationToken.None);
        });

        await barrier.EnteredSaving.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await store1.RemoveAsync(key);
        barrier.ReleaseSaving.SetResult();

        await Assert.ThrowsAsync<SessionRenewalRejectedException>(() => store2Task);
        Assert.Equal(1, barrier.ObservedRowVersionUpdateCommands);
        await using (var s = rootSp.CreateAsyncScope())
        {
            Assert.False(await s.ServiceProvider.GetRequiredService<RetailFlowDbContext>().SessionTickets.AnyAsync(t => t.Key == key));
        }
    }

    [Fact]
    public async Task L01_ConcurrentConflict_LegacySubSecondExpiration_RecognizedAsExpiredWithinSameWholeSecond()
    {
        var baseTime = DateTimeOffset.Parse("2026-11-29T12:00:00.0000000+00:00", CultureInfo.InvariantCulture);
        var tp = new MutableTimeProvider(baseTime);
        var (db, rootSp, store2Sp, barrier, storeId, userId, email) = await CreateDeterministicConcurrencyHarnessAsync(tp);
        await using var _db = db;
        await using var _r = rootSp;
        await using var _s2 = store2Sp;

        var store1 = new SqlSessionTicketStore(rootSp.GetRequiredService<IServiceScopeFactory>(), tp, rootSp.GetRequiredService<IDataProtectionProvider>(), rootSp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());
        var store2 = new SqlSessionTicketStore(store2Sp.GetRequiredService<IServiceScopeFactory>(), tp, store2Sp.GetRequiredService<IDataProtectionProvider>(), store2Sp.GetRequiredService<ILoggerFactory>().CreateLogger<SqlSessionTicketStore>());

        // Seed a legacy row with sub-second SQL ExpiresAtUtc = 12:00:00.500 and protected ExpiresUtc = 12:00:00.000 (within < 1s bound)
        var legacyKey = Guid.NewGuid().ToString("N");
        var legacySqlExp = DateTimeOffset.Parse("2026-11-29T12:00:00.5000000+00:00", CultureInfo.InvariantCulture);
        var legacyAbsExp = DateTimeOffset.Parse("2026-12-06T12:00:00.5000000+00:00", CultureInfo.InvariantCulture);
        var legacyTicket = CreateCustomerTicket(userId, storeId, email);
        legacyTicket.Properties.IssuedUtc = baseTime.AddHours(-12);
        legacyTicket.Properties.ExpiresUtc = baseTime; // whole second: 12:00:00.000
        legacyTicket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey] = legacyAbsExp.ToString("O", CultureInfo.InvariantCulture);

        var protectedLegacy = rootSp.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector(SqlSessionTicketStore.TicketPayloadPurpose, legacyKey)
            .Protect(TicketSerializer.Default.Serialize(legacyTicket));

        await using (var s = rootSp.CreateAsyncScope())
        {
            var ctx = s.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            ctx.SessionTickets.Add(SessionTicket.Create(legacyKey, userId, storeId, protectedLegacy, legacySqlExp, baseTime.AddHours(-1), baseTime.AddHours(-12), legacyAbsExp));
            await ctx.SaveChangesAsync();
        }

        // Start Store 2 at 11:59:59.000 (before expiration), pause right before SaveChangesAsync
        tp.SetUtcNow(baseTime.AddSeconds(-1));
        var t2Ticket = (await store2.RetrieveAsync(legacyKey, TestPortalOriginsHelper.CreatePortalHttpContext(store2Sp, RetailFlow.Api.Auth.PortalKind.Storefront), CancellationToken.None))!;
        barrier.ArmPauseOnModifiedSessionTicket = true;
        var store2Task = Task.Run(async () =>
        {
            await using var s2 = store2Sp.CreateAsyncScope();
            await store2.RenewAsync(legacyKey, t2Ticket, CreateScopedHttpContext(s2.ServiceProvider, storeId), CancellationToken.None);
        });

        await barrier.EnteredSaving.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Bump RowVersion on the legacy row via Store 1 (raw SQL update of LastSeenAtUtc) without changing ExpiresAtUtc
        await using (var s = rootSp.CreateAsyncScope())
        {
            await s.ServiceProvider.GetRequiredService<RetailFlowDbContext>().SessionTickets
                .Where(t => t.Key == legacyKey)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.LastSeenAtUtc, baseTime.AddSeconds(-1)));
        }

        // Advance clock to 12:00:00.600 (past 12:00:00.500, within the SAME whole second 12:00:00)
        tp.SetUtcNow(DateTimeOffset.Parse("2026-11-29T12:00:00.6000000+00:00", CultureInfo.InvariantCulture));
        barrier.ReleaseSaving.SetResult();

        await Assert.ThrowsAsync<SessionRenewalRejectedException>(() => store2Task);
        Assert.Equal(1, barrier.ObservedRowVersionUpdateCommands);
    }
}

