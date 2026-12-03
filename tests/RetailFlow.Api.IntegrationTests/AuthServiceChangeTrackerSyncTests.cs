using System.Data.Common;
using System.Security.Cryptography;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class AuthServiceChangeTrackerSyncTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public AuthServiceChangeTrackerSyncTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class MfaFailureBarrierInterceptor : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;
        private int _totalMfaUpdates;
        private int _zeroRowUpdates;

        public int TotalMfaUpdates => Volatile.Read(ref _totalMfaUpdates);
        public int ZeroRowUpdates => Volatile.Read(ref _zeroRowUpdates);

        private static bool IsMfaFailureUpdate(DbCommand command) =>
            command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("AspNetUsers", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("MfaFailedAttempts", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("ConcurrencyStamp", StringComparison.OrdinalIgnoreCase) &&
            !command.CommandText.Contains("LastUsedTotpTimeStep", StringComparison.OrdinalIgnoreCase);

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (IsMfaFailureUpdate(command))
            {
                Interlocked.Increment(ref _totalMfaUpdates);
                var arrival = Interlocked.Increment(ref _arrivals);
                if (arrival == 1)
                {
                    await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
                }
                else if (arrival == 2)
                {
                    _bothArrived.TrySetResult();
                }
            }

            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            if (IsMfaFailureUpdate(command) && result == 0)
            {
                Interlocked.Increment(ref _zeroRowUpdates);
            }

            return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class CompetingPasswordChangeInterceptor(
        string connectionString,
        Guid userId,
        string newHash,
        string newStamp) : DbCommandInterceptor
    {
        private int _triggered;
        private int _zeroRowConcurrencyUpdates;

        public int TriggerCount => Volatile.Read(ref _triggered);
        public int ZeroRowConcurrencyUpdates => Volatile.Read(ref _zeroRowConcurrencyUpdates);

        private static bool IsRoleLookup(DbCommand command) =>
            command.CommandText.Contains("SELECT", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("AspNetUserRoles", StringComparison.OrdinalIgnoreCase);

        private static bool IsUserConcurrencyUpdate(DbCommand command) =>
            command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("AspNetUsers", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("ConcurrencyStamp", StringComparison.OrdinalIgnoreCase);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (IsRoleLookup(command) && Interlocked.Exchange(ref _triggered, 1) == 0)
            {
                await using var competingDb = new RetailFlowDbContext(
                    new DbContextOptionsBuilder<RetailFlowDbContext>()
                        .UseSqlServer(connectionString)
                        .Options);

                var updated = await competingDb.Users
                    .Where(u => u.Id == userId)
                    .ExecuteUpdateAsync(
                        s => s
                            .SetProperty(u => u.PasswordHash, newHash)
                            .SetProperty(u => u.ConcurrencyStamp, newStamp),
                        cancellationToken);
                Assert.Equal(1, updated);
            }

            return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (IsUserConcurrencyUpdate(command) && !result.HasRows)
            {
                Interlocked.Increment(ref _zeroRowConcurrencyUpdates);
            }

            return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            if (IsUserConcurrencyUpdate(command) && result == 0)
            {
                Interlocked.Increment(ref _zeroRowConcurrencyUpdates);
            }

            return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private WebApplicationFactory<Program> CreateFactory(
        TimeProvider? timeProvider = null,
        DbCommandInterceptor? interceptor = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:AuthPermitLimit"] = "100"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
                builder.ConfigureTestServices(services =>
                {
                    if (timeProvider is not null)
                    {
                        services.AddSingleton(timeProvider);
                    }

                    if (interceptor is not null)
                    {
                        services.RemoveAll<RetailFlowDbContext>();
                        services.RemoveAll<DbContextOptions>();
                        services.RemoveAll<DbContextOptions<RetailFlowDbContext>>();
                        services.RemoveAll<IDbContextOptionsConfiguration<RetailFlowDbContext>>();
                        services.AddDbContext<RetailFlowDbContext>(options =>
                            options.UseSqlServer(_fixture.ConnectionString).AddInterceptors(interceptor));
                    }
                });
            });
    }

    private async Task<(Guid StoreId, Guid UserId, string Email)> CreateStoreAndCustomerAsync(
        WebApplicationFactory<Program> factory,
        string password,
        string? overridePasswordHash = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var email = $"sync-{suffix}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var store = Store.Create(
            storeId,
            $"Sync Store {suffix}",
            $"sync-store-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        if (!await roleManager.RoleExistsAsync(IdentityRoleNames.Customer))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.CustomerRoleId,
                Name = IdentityRoleNames.Customer,
                NormalizedName = IdentityRoleNames.Customer.ToUpperInvariant()
            });
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = "Sync Test Customer",
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var create = await userManager.CreateAsync(user, password);
        Assert.True(create.Succeeded);
        var addRole = await userManager.AddToRoleAsync(user, IdentityRoleNames.Customer);
        Assert.True(addRole.Succeeded);

        if (overridePasswordHash is not null)
        {
            await db.Users
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, overridePasswordHash));
        }

        return (storeId, userId, email);
    }

    private static void PrepareScope(IServiceProvider sp, Guid storeId)
    {
        sp.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(IdentityLookupScope.ForStore(storeId));
        sp.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            RequestServices = sp
        };
    }

    private static string CreateLegacyV1Hash(string password, int iterations = 310_000)
    {
        var salt = new byte[16];
        RandomNumberGenerator.Fill(salt);
        var derived = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
        return $"v1.{iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(derived)}";
    }

    private static async Task<(string Secret, string[] RecoveryCodes)> EnrollTwoFactorAsync(
        WebApplicationFactory<Program> factory,
        Guid storeId,
        Guid userId,
        string password,
        MutableTimeProvider timeProvider)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var setup = await auth.BeginTwoFactorSetupAsync(
            userId,
            "RetailFlow",
            new BeginTwoFactorSetupCommand(password),
            CancellationToken.None);
        Assert.NotNull(setup);

        var secret = setup!.SharedKey.Replace(" ", string.Empty, StringComparison.Ordinal);
        var code = TotpCryptoHelper.ComputeTotpForTime(secret, timeProvider.GetUtcNow()).ToString("D6");
        var recovery = await auth.EnableTwoFactorAsync(userId, new EnableTwoFactorCommand(code), CancellationToken.None);
        Assert.NotNull(recovery);
        Assert.Equal(10, recovery!.RecoveryCodes.Count);

        return (secret, recovery.RecoveryCodes.ToArray());
    }

    [Fact]
    public async Task TotpReplayProtection_RejectsSameTimeStep_AndSynchronizesChangeTracker()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory(time);
        const string password = "Str0ng!SyncPassword#2026";
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(factory, password);
        var (secret, _) = await EnrollTwoFactorAsync(factory, storeId, userId, password, time);

        time.Advance(TimeSpan.FromSeconds(30));
        var code = TotpCryptoHelper.ComputeTotpForTime(secret, time.GetUtcNow()).ToString("D6");

        // First sign-in with TOTP succeeds, claims the time-step, and rotates ConcurrencyStamp
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            var stampBefore = await db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.ConcurrencyStamp)
                .SingleAsync();

            var result = await auth.SignInStoreUserAsync(storeId, new LoginCommand(email, password, code), CancellationToken.None);
            Assert.Equal(AuthSignInOutcome.Succeeded, result.Outcome);

            var entry = Assert.Single(db.ChangeTracker.Entries<RetailFlowIdentityUser>());
            Assert.Equal(EntityState.Unchanged, entry.State);
            Assert.False(entry.Property(u => u.LastUsedTotpTimeStep).IsModified);
            Assert.False(entry.Property(u => u.ConcurrencyStamp).IsModified);
            Assert.Equal(entry.Property(u => u.LastUsedTotpTimeStep).CurrentValue, entry.Property(u => u.LastUsedTotpTimeStep).OriginalValue);
            Assert.Equal(entry.Property(u => u.ConcurrencyStamp).CurrentValue, entry.Property(u => u.ConcurrencyStamp).OriginalValue);
            Assert.NotEqual(stampBefore, entry.Property(u => u.ConcurrencyStamp).CurrentValue);
            Assert.NotNull(entry.Property(u => u.LastUsedTotpTimeStep).CurrentValue);
        }

        // Replay in the same time-step is rejected
        await using (var replayScope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(replayScope.ServiceProvider, storeId);
            var auth = replayScope.ServiceProvider.GetRequiredService<IAuthService>();

            var replayResult = await auth.SignInStoreUserAsync(storeId, new LoginCommand(email, password, code), CancellationToken.None);
            Assert.Equal(AuthSignInOutcome.RequiresTwoFactor, replayResult.Outcome);
        }
    }

    [Fact]
    public async Task MfaFailureCounter_PersistsAndLocksOut_WithoutLeavingDirtyChangeTracker()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory(time);
        const string password = "Str0ng!SyncPassword#2026";
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(factory, password);
        await EnrollTwoFactorAsync(factory, storeId, userId, password, time);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            var result = await auth.SignInStoreUserAsync(storeId, new LoginCommand(email, password, "000000"), CancellationToken.None);
            Assert.Equal(attempt < 5 ? AuthSignInOutcome.RequiresTwoFactor : AuthSignInOutcome.LockedOut, result.Outcome);

            var entry = Assert.Single(db.ChangeTracker.Entries<RetailFlowIdentityUser>());
            Assert.Equal(EntityState.Unchanged, entry.State);
            Assert.False(entry.Property(u => u.MfaFailedAttempts).IsModified);
            Assert.False(entry.Property(u => u.MfaLockoutEndUtc).IsModified);
            Assert.Equal(attempt, entry.Property(u => u.MfaFailedAttempts).OriginalValue);
        }

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.Equal(5, persisted.MfaFailedAttempts);
        Assert.NotNull(persisted.MfaLockoutEndUtc);
    }

    [Fact]
    public async Task TransparentPasswordRehash_FollowedByRecoveryCodeRedeem_UpgradesHashAndKeepsTrackerClean()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory(time);
        const string password = "Legacy!SyncPassword#2026";
        var legacyHash = CreateLegacyV1Hash(password);

        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(factory, password, legacyHash);
        var (_, recoveryCodes) = await EnrollTwoFactorAsync(factory, storeId, userId, password, time);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            // Triggers PersistTransparentRehashIfNeededAsync (ExecuteUpdateAsync) AND RedeemTwoFactorRecoveryCodeAsync (SaveChangesAsync)
            var result = await auth.SignInStoreUserAsync(
                storeId,
                new LoginCommand(email, password, RecoveryCode: recoveryCodes[0]),
                CancellationToken.None);

            Assert.Equal(AuthSignInOutcome.Succeeded, result.Outcome);

            var entry = Assert.Single(db.ChangeTracker.Entries<RetailFlowIdentityUser>());
            Assert.Equal(EntityState.Unchanged, entry.State);
            Assert.False(entry.Property(u => u.PasswordHash).IsModified);
            Assert.StartsWith("AQAAAA", entry.Property(u => u.PasswordHash).CurrentValue, StringComparison.Ordinal);
            Assert.Equal(entry.Property(u => u.PasswordHash).CurrentValue, entry.Property(u => u.PasswordHash).OriginalValue);
        }

        // Verify upgraded hash persisted in SQL Server and recovery code was consumed
        await using (var checkScope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(checkScope.ServiceProvider, storeId);
            var db = checkScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var auth = checkScope.ServiceProvider.GetRequiredService<IAuthService>();

            var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
            Assert.StartsWith("AQAAAA", persisted.PasswordHash, StringComparison.Ordinal);

            var reuseRecovery = await auth.SignInStoreUserAsync(
                storeId,
                new LoginCommand(email, password, RecoveryCode: recoveryCodes[0]),
                CancellationToken.None);
            Assert.Equal(AuthSignInOutcome.RequiresTwoFactor, reuseRecovery.Outcome);
        }
    }

    [Fact]
    public async Task TwoFactorEnrollmentAndRegeneration_KeepChangeTrackerSynchronized()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory(time);
        const string password = "Str0ng!SyncPassword#2026";
        var (storeId, userId, _) = await CreateStoreAndCustomerAsync(factory, password);
        var (secret, _) = await EnrollTwoFactorAsync(factory, storeId, userId, password, time);

        time.Advance(TimeSpan.FromSeconds(30));
        var nextCode = TotpCryptoHelper.ComputeTotpForTime(secret, time.GetUtcNow()).ToString("D6");

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(IdentityLookupScope.ForStore(storeId));
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var regenerated = await auth.RegenerateRecoveryCodesAsync(
            userId,
            new RegenerateRecoveryCodesCommand(nextCode),
            CancellationToken.None);
        Assert.NotNull(regenerated);

        var entry = Assert.Single(db.ChangeTracker.Entries<RetailFlowIdentityUser>());
        Assert.Equal(EntityState.Unchanged, entry.State);
        Assert.False(entry.Property(u => u.LastUsedTotpTimeStep).IsModified);
        Assert.False(entry.Property(u => u.MfaFailedAttempts).IsModified);
        Assert.False(entry.Property(u => u.MfaLockoutEndUtc).IsModified);
        Assert.Equal(entry.Property(u => u.LastUsedTotpTimeStep).CurrentValue, entry.Property(u => u.LastUsedTotpTimeStep).OriginalValue);
    }

    [Fact]
    public async Task ConcurrentTotpReplay_AllowsOnlyOneSuccess()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory(time);
        const string password = "Str0ng!SyncPassword#2026";
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(factory, password);
        var (secret, _) = await EnrollTwoFactorAsync(factory, storeId, userId, password, time);

        time.Advance(TimeSpan.FromSeconds(30));
        var code = TotpCryptoHelper.ComputeTotpForTime(secret, time.GetUtcNow()).ToString("D6");

        async Task<AuthSignInResult> AttemptAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            return await auth.SignInStoreUserAsync(storeId, new LoginCommand(email, password, code), CancellationToken.None);
        }

        var results = await Task.WhenAll(AttemptAsync(), AttemptAsync());
        Assert.Equal(1, results.Count(r => r.Outcome == AuthSignInOutcome.Succeeded));
        Assert.Equal(1, results.Count(r => r.Outcome == AuthSignInOutcome.RequiresTwoFactor));
    }

    [Fact]
    public async Task ConcurrentLegacyRehash_TwoParallelLogins_UpgradeHashCleanly()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.Zero));
        const string password = "Legacy!SyncPassword#2026";
        var legacyHash = CreateLegacyV1Hash(password);

        using var factory = CreateFactory(time);
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(factory, password);
        await EnrollTwoFactorAsync(factory, storeId, userId, password, time);

        await using (var prepScope = factory.Services.CreateAsyncScope())
        {
            var prepDb = prepScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await prepDb.Users
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, legacyHash));
        }

        async Task<AuthSignInResult> LoginAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            var result = await auth.SignInStoreUserAsync(
                storeId,
                new LoginCommand(email, password),
                CancellationToken.None);

            Assert.All(db.ChangeTracker.Entries<RetailFlowIdentityUser>(), entry =>
            {
                Assert.Equal(EntityState.Unchanged, entry.State);
                Assert.False(entry.Property(u => u.PasswordHash).IsModified);
            });
            return result;
        }

        var results = await Task.WhenAll(LoginAsync(), LoginAsync());
        Assert.Contains(results, r => r.Outcome == AuthSignInOutcome.RequiresTwoFactor);
        Assert.All(results, r => Assert.True(r.Outcome is AuthSignInOutcome.RequiresTwoFactor or AuthSignInOutcome.Failed));

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.StartsWith("AQAAAA", persisted.PasswordHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StaleUserManagerUpdate_FailsSafely_AfterCompetingExecuteUpdateAsync_AndDoesNotRestoreSupersededHash()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
        const string password = "Legacy!SyncPassword#2026";
        var legacyHash = CreateLegacyV1Hash(password);

        using var factory = CreateFactory(time);
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(factory, password);
        var (_, recoveryCodes) = await EnrollTwoFactorAsync(factory, storeId, userId, password, time);

        await using (var prepScope = factory.Services.CreateAsyncScope())
        {
            var prepDb = prepScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await prepDb.Users
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, legacyHash));
        }

        // Scope 1 loads tracked user with legacyHash and old ConcurrencyStamp
        await using var staleScope = factory.Services.CreateAsyncScope();
        PrepareScope(staleScope.ServiceProvider, storeId);
        var staleUserManager = staleScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var staleUser = await staleUserManager.FindByIdAsync(userId.ToString());
        Assert.NotNull(staleUser);
        Assert.Equal(legacyHash, staleUser!.PasswordHash);

        // Scope 2 runs transparent rehash via ExecuteUpdateAsync, rotating ConcurrencyStamp
        await using (var competingScope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(competingScope.ServiceProvider, storeId);
            var auth = competingScope.ServiceProvider.GetRequiredService<IAuthService>();
            var loginResult = await auth.SignInStoreUserAsync(
                storeId,
                new LoginCommand(email, password),
                CancellationToken.None);
            Assert.Equal(AuthSignInOutcome.RequiresTwoFactor, loginResult.Outcome);
        }

        // Stale UserManager operation in Scope 1 must fail with ConcurrencyFailure and NOT restore legacyHash
        var redeemResult = await staleUserManager.RedeemTwoFactorRecoveryCodeAsync(staleUser, recoveryCodes[0]);
        Assert.False(redeemResult.Succeeded);
        Assert.Contains(redeemResult.Errors, e => string.Equals(e.Code, "ConcurrencyFailure", StringComparison.Ordinal));

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.StartsWith("AQAAAA", persisted.PasswordHash, StringComparison.Ordinal);
        Assert.NotEqual(legacyHash, persisted.PasswordHash);
    }

    [Fact]
    public async Task ConcurrentMfaFailures_DoNotLoseIncrements()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 19, 0, 0, TimeSpan.Zero));
        const string password = "Str0ng!SyncPassword#2026";

        using var setupFactory = CreateFactory(time);
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(setupFactory, password);
        await EnrollTwoFactorAsync(setupFactory, storeId, userId, password, time);

        // Seed 3 prior failures so 2 concurrent failures reach the MaxMfaFailedAttempts (5) lockout threshold.
        await using (var seedScope = setupFactory.Services.CreateAsyncScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await seedDb.Users
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.MfaFailedAttempts, 3));
        }

        var barrierInterceptor = new MfaFailureBarrierInterceptor();
        using var factory1 = CreateFactory(time, barrierInterceptor);
        using var factory2 = CreateFactory(time, barrierInterceptor);

        async Task<AuthSignInResult> FailMfaAsync(WebApplicationFactory<Program> targetFactory)
        {
            await using var scope = targetFactory.Services.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            return await auth.SignInStoreUserAsync(
                storeId,
                new LoginCommand(email, password, "000000"),
                CancellationToken.None);
        }

        var results = await Task.WhenAll(FailMfaAsync(factory1), FailMfaAsync(factory2));

        // Both requests overlapped on the exact same ConcurrencyStamp: 1 succeeded on first try, 1 got 0 rows and retried.
        Assert.Equal(1, barrierInterceptor.ZeroRowUpdates);
        Assert.Equal(3, barrierInterceptor.TotalMfaUpdates);
        Assert.Contains(results, r => r.Outcome == AuthSignInOutcome.LockedOut);

        await using var verifyScope = setupFactory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.Equal(5, persisted.MfaFailedAttempts);
        Assert.Equal(time.GetUtcNow().Add(TimeSpan.FromMinutes(15)), persisted.MfaLockoutEndUtc);
    }

    [Fact]
    public async Task PasswordRehash_ConcurrentChange_FailsClosed()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero));
        const string legacyPassword = "Legacy!SyncPassword#2026";
        var legacyHash = CreateLegacyV1Hash(legacyPassword);

        using var setupFactory = CreateFactory(time);
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(setupFactory, legacyPassword);
        var (_, recoveryCodes) = await EnrollTwoFactorAsync(setupFactory, storeId, userId, legacyPassword, time);

        await using (var prepScope = setupFactory.Services.CreateAsyncScope())
        {
            var prepDb = prepScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await prepDb.Users
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, legacyHash));
        }

        var competingHash = new RetailFlowPasswordHasher().HashPassword(
            new RetailFlowIdentityUser { Id = userId },
            "Newer!CompetingPassword#2026");
        var competingStamp = Guid.NewGuid().ToString();
        var interceptor = new CompetingPasswordChangeInterceptor(
            _fixture.ConnectionString,
            userId,
            competingHash,
            competingStamp);

        // Pre-load a stale tracked user in an independent scope before Request B changes PasswordHash & ConcurrencyStamp
        await using var staleScope = setupFactory.Services.CreateAsyncScope();
        PrepareScope(staleScope.ServiceProvider, storeId);
        var staleUserManager = staleScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var staleTrackedUser = await staleUserManager.FindByIdAsync(userId.ToString());
        Assert.NotNull(staleTrackedUser);
        Assert.Equal(legacyHash, staleTrackedUser!.PasswordHash);

        using var testFactory = CreateFactory(time, interceptor);
        await using var scope = testFactory.Services.CreateAsyncScope();
        PrepareScope(scope.ServiceProvider, storeId);
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();

        var result = await auth.SignInStoreUserAsync(
            storeId,
            new LoginCommand(email, legacyPassword, RecoveryCode: recoveryCodes[0]),
            CancellationToken.None);

        Assert.Equal(1, interceptor.TriggerCount);
        Assert.True(interceptor.ZeroRowConcurrencyUpdates >= 1);
        Assert.Equal(AuthSignInOutcome.Failed, result.Outcome);
        Assert.Null(result.User);

        // Verify Request B's newer hash & stamp remain untouched and stale tracked UserManager cannot overwrite them
        var staleUpdate = await staleUserManager.RedeemTwoFactorRecoveryCodeAsync(staleTrackedUser, recoveryCodes[0]);
        Assert.False(staleUpdate.Succeeded);
        Assert.Contains(staleUpdate.Errors, e => string.Equals(e.Code, "ConcurrencyFailure", StringComparison.Ordinal));

        await using var verifyScope = setupFactory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.Equal(competingHash, persisted.PasswordHash);
        Assert.Equal(competingStamp, persisted.ConcurrencyStamp);
        Assert.False(await verifyDb.SessionTickets.AnyAsync(t => t.UserId == userId));
    }

    [Fact]
    public async Task NormalLegacyPasswordRehash_UpgradesHashAndSucceeds()
    {
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 1, 21, 0, 0, TimeSpan.Zero));
        const string legacyPassword = "Legacy!SyncPassword#2026";
        var legacyHash = CreateLegacyV1Hash(legacyPassword);

        using var factory = CreateFactory(time);
        var (storeId, userId, email) = await CreateStoreAndCustomerAsync(factory, legacyPassword, legacyHash);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            var result = await auth.SignInStoreUserAsync(
                storeId,
                new LoginCommand(email, legacyPassword),
                CancellationToken.None);

            Assert.Equal(AuthSignInOutcome.Succeeded, result.Outcome);

            var entry = Assert.Single(db.ChangeTracker.Entries<RetailFlowIdentityUser>());
            Assert.Equal(EntityState.Unchanged, entry.State);
            Assert.False(entry.Property(u => u.PasswordHash).IsModified);
            Assert.StartsWith("AQAAAA", entry.Property(u => u.PasswordHash).CurrentValue, StringComparison.Ordinal);
        }

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.StartsWith("AQAAAA", persisted.PasswordHash, StringComparison.Ordinal);
        Assert.True(await verifyDb.SessionTickets.AnyAsync(t => t.UserId == userId));
    }
}
