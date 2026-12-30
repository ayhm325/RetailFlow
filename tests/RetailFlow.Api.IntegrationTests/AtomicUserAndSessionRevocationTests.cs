using System.Data.Common;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using RetailFlow.Api.Auth;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class AtomicUserAndSessionRevocationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public AtomicUserAndSessionRevocationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class CapturingSecurityEmailSender : IRetailFlowEmailSender
    {
        public int SecurityNotificationsSent { get; private set; }

        public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken)
        {
            SecurityNotificationsSent++;
            return Task.CompletedTask;
        }
    }

    private sealed class FailOnSessionTicketDeleteInterceptor : DbCommandInterceptor
    {
        private int _triggered;
        public int TriggerCount => Volatile.Read(ref _triggered);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("DELETE", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("SessionTickets", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref _triggered, 1) == 0)
            {
                throw new InvalidOperationException("Simulated SessionTickets deletion failure.");
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class CancelOnSessionTicketDeleteInterceptor(CancellationTokenSource cts) : DbCommandInterceptor
    {
        private int _triggered;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("DELETE", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("SessionTickets", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref _triggered, 1) == 0)
            {
                cts.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class StoreAsyncPauseBeforeTicketInsertInterceptor : DbCommandInterceptor
    {
        public TaskCompletionSource ReachedInsertTx { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseInsert { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _triggered;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [SessionTickets]", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref _triggered, 1) == 0)
            {
                ReachedInsertTx.TrySetResult();
                await ReleaseInsert.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [SessionTickets]", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref _triggered, 1) == 0)
            {
                ReachedInsertTx.TrySetResult();
                await ReleaseInsert.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private WebApplicationFactory<Program> CreateFactory(
        DbCommandInterceptor? interceptor = null,
        IRetailFlowEmailSender? emailSender = null)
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
                    if (emailSender is not null)
                    {
                        services.RemoveAll<IRetailFlowEmailSender>();
                        services.AddSingleton(emailSender);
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

    private static void PrepareScope(IServiceProvider sp, Guid storeId)
    {
        sp.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(IdentityLookupScope.ForStore(storeId));
        sp.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            RequestServices = sp
        };
    }

    private static async Task<(Guid StoreId, Guid UserId, string Email, string SecurityStamp, string PasswordHash)> CreateCustomerWithSessionAsync(
        WebApplicationFactory<Program> factory,
        string password)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var email = $"atomic-{suffix}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var store = Store.Create(storeId, $"Atomic Store {suffix}", $"atomic-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        PrepareScope(scope.ServiceProvider, storeId);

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
            DisplayName = "Atomic Customer",
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var create = await userManager.CreateAsync(user, password);
        Assert.True(create.Succeeded);
        var addRole = await userManager.AddToRoleAsync(user, IdentityRoleNames.Customer);
        Assert.True(addRole.Succeeded);

        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var login = await auth.SignInStoreUserAsync(storeId, new LoginCommand(email, password), CancellationToken.None);
        Assert.Equal(AuthSignInOutcome.Succeeded, login.Outcome);

        var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.True(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));

        return (storeId, userId, email, persisted.SecurityStamp!, persisted.PasswordHash!);
    }

    [Fact]
    public async Task DeactivateUser_WhenSessionDeletionFails_RollsBackUserAndPreservesSessions()
    {
        const string password = "Str0ng!AtomicPassword#2026";
        using var setupFactory = CreateFactory();
        var (storeId, userId, _, originalStamp, _) = await CreateCustomerWithSessionAsync(setupFactory, password);

        var failInterceptor = new FailOnSessionTicketDeleteInterceptor();
        using var testFactory = CreateFactory(failInterceptor);

        await using (var scope = testFactory.Services.CreateAsyncScope())
        {
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = (RetailFlow.Infrastructure.Identity.AuthService)scope.ServiceProvider.GetRequiredService<IAuthService>();
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => auth.DeactivateUserAsync(userId, CancellationToken.None));
        }

        Assert.Equal(1, failInterceptor.TriggerCount);

        await using var verifyScope = setupFactory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.True(persisted.IsActive);
        Assert.Equal(originalStamp, persisted.SecurityStamp);
        Assert.True(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));
    }

    [Fact]
    public async Task ResetPassword_WhenSessionDeletionFails_RollsBackPasswordAndDoesNotSendEmail()
    {
        const string oldPassword = "Old!AtomicPassword#2026";
        const string newPassword = "New!AtomicPassword#2026";
        using var setupFactory = CreateFactory();
        var (storeId, userId, email, originalStamp, originalHash) = await CreateCustomerWithSessionAsync(setupFactory, oldPassword);

        string resetToken;
        await using (var tokenScope = setupFactory.Services.CreateAsyncScope())
        {
            PrepareScope(tokenScope.ServiceProvider, storeId);
            var um = tokenScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var u = await um.FindByIdAsync(userId.ToString());
            resetToken = await um.GeneratePasswordResetTokenAsync(u!);
        }

        var emailSender = new CapturingSecurityEmailSender();
        var failInterceptor = new FailOnSessionTicketDeleteInterceptor();
        using var testFactory = CreateFactory(failInterceptor, emailSender);

        await using (var scope = testFactory.Services.CreateAsyncScope())
        {
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => auth.ResetPasswordAsync(new ResetPasswordCommand(email, resetToken, newPassword), CancellationToken.None));
        }

        Assert.Equal(1, failInterceptor.TriggerCount);
        Assert.Equal(0, emailSender.SecurityNotificationsSent);

        await using var verifyScope = setupFactory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.Equal(originalHash, persisted.PasswordHash);
        Assert.Equal(originalStamp, persisted.SecurityStamp);
        Assert.True(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));
    }

    [Fact]
    public async Task DeactivateUser_WhenCancelledDuringSessionDeletion_RollsBackAtomically()
    {
        const string password = "Str0ng!AtomicPassword#2026";
        using var setupFactory = CreateFactory();
        var (storeId, userId, _, originalStamp, _) = await CreateCustomerWithSessionAsync(setupFactory, password);

        using var cts = new CancellationTokenSource();
        var cancelInterceptor = new CancelOnSessionTicketDeleteInterceptor(cts);
        using var testFactory = CreateFactory(cancelInterceptor);

        await using (var scope = testFactory.Services.CreateAsyncScope())
        {
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = (RetailFlow.Infrastructure.Identity.AuthService)scope.ServiceProvider.GetRequiredService<IAuthService>();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => auth.DeactivateUserAsync(userId, cts.Token));
        }

        await using var verifyScope = setupFactory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.True(persisted.IsActive);
        Assert.Equal(originalStamp, persisted.SecurityStamp);
        Assert.True(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));
    }

    [Fact]
    public async Task DeactivateUser_And_ResetPassword_Success_RevokeAllSessionsAtomically()
    {
        const string oldPassword = "Old!AtomicPassword#2026";
        const string newPassword = "New!AtomicPassword#2026";
        var emailSender = new CapturingSecurityEmailSender();
        using var factory = CreateFactory(emailSender: emailSender);
        var (storeId, userId, email, originalStamp, _) = await CreateCustomerWithSessionAsync(factory, oldPassword);

        await using (var resetScope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(resetScope.ServiceProvider, storeId);
            var um = resetScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var u = await um.FindByIdAsync(userId.ToString());
            var token = await um.GeneratePasswordResetTokenAsync(u!);
            var auth = resetScope.ServiceProvider.GetRequiredService<IAuthService>();

            Assert.True(await auth.ResetPasswordAsync(new ResetPasswordCommand(email, token, newPassword), CancellationToken.None));
        }

        Assert.Equal(1, emailSender.SecurityNotificationsSent);

        await using (var checkScope = factory.Services.CreateAsyncScope())
        {
            PrepareScope(checkScope.ServiceProvider, storeId);
            var db = checkScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var afterReset = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
            Assert.NotEqual(originalStamp, afterReset.SecurityStamp);
            Assert.False(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));

            // Re-login with new password creates a new session, then DeactivateUserAsync revokes it
            var auth = checkScope.ServiceProvider.GetRequiredService<IAuthService>();
            var relogin = await auth.SignInStoreUserAsync(storeId, new LoginCommand(email, newPassword), CancellationToken.None);
            Assert.Equal(AuthSignInOutcome.Succeeded, relogin.Outcome);
            Assert.True(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));

            Assert.True(await ((RetailFlow.Infrastructure.Identity.AuthService)auth).DeactivateUserAsync(userId, CancellationToken.None));
            var afterDeactivate = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
            Assert.False(afterDeactivate.IsActive);
            Assert.False(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));
        }
    }

    [Fact]
    public async Task ConcurrentStoreAsync_Vs_DeactivateUser_NeverLeavesOrphanedSession()
    {
        const string password = "Str0ng!AtomicPassword#2026";
        using var setupFactory = CreateFactory();
        var (storeId, userId, email, _, _) = await CreateCustomerWithSessionAsync(setupFactory, password);

        // Remove initial session so we isolate the concurrent login's StoreAsync insert
        await using (var cleanScope = setupFactory.Services.CreateAsyncScope())
        {
            var cleanDb = cleanScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await cleanDb.SessionTickets.Where(t => t.UserId == userId).ExecuteDeleteAsync();
        }

        // Capture a valid ClaimsPrincipal before deactivation
        AuthenticationTicket validTicket;
        await using (var ticketScope = setupFactory.Services.CreateAsyncScope())
        {
            PrepareScope(ticketScope.ServiceProvider, storeId);
            var um = ticketScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var signInManager = ticketScope.ServiceProvider.GetRequiredService<SignInManager<RetailFlowIdentityUser>>();
            var user = await um.FindByEmailAsync(email);
            var principal = await signInManager.CreateUserPrincipalAsync(user!);
            validTicket = new AuthenticationTicket(principal, new AuthenticationProperties { IsPersistent = true }, IdentityConstants.ApplicationScheme);
        }

        // Pause StoreAsync right before INSERT INTO [SessionTickets] (simulating post-precheck race)
        var pauseInterceptor = new StoreAsyncPauseBeforeTicketInsertInterceptor();
        using var storeFactory = CreateFactory(pauseInterceptor);

        var storeTask = Task.Run(async () =>
        {
            await using var scope = storeFactory.Services.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, storeId);
            var httpContext = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext!;
            var ticketStore = (SqlSessionTicketStore)scope.ServiceProvider.GetRequiredService<ITicketStore>();
            return await ticketStore.StoreAsync(validTicket, httpContext, CancellationToken.None);
        });

        await pauseInterceptor.ReachedInsertTx.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Now run DeactivateUserAsync concurrently in another factory/scope while StoreAsync is mid-flight
        var deactivateTask = Task.Run(async () =>
        {
            await using var scope = setupFactory.Services.CreateAsyncScope();
            PrepareScope(scope.ServiceProvider, storeId);
            var auth = (RetailFlow.Infrastructure.Identity.AuthService)scope.ServiceProvider.GetRequiredService<IAuthService>();
            return await auth.DeactivateUserAsync(userId, CancellationToken.None);
        });

        // Give DeactivateUserAsync a moment to contend on the lock or complete if unserialized, then release StoreAsync
        pauseInterceptor.ReleaseInsert.TrySetResult();

        var deactivated = await deactivateTask;
        Assert.True(deactivated);

        try
        {
            await storeTask;
        }
        catch (InvalidOperationException)
        {
            // Expected when StoreAsync detects deactivated user / rotated SecurityStamp inside its locked transaction.
        }

        await using var verifyScope = setupFactory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var persisted = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.False(persisted.IsActive);
        Assert.False(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));
    }

    [Fact]
    public async Task ConcurrentStoreAsync_Vs_ResetPassword_NeverLeavesStaleSession()
    {
        const string oldPassword = "Old!AtomicPassword#2026";
        const string newPassword = "New!AtomicPassword#2026";
        using var setupFactory = CreateFactory();
        var (storeId, userId, email, _, _) = await CreateCustomerWithSessionAsync(setupFactory, oldPassword);

        await using (var cleanScope = setupFactory.Services.CreateAsyncScope())
        {
            var cleanDb = cleanScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await cleanDb.SessionTickets.Where(t => t.UserId == userId).ExecuteDeleteAsync();
        }

        string resetToken;
        AuthenticationTicket staleTicket;
        await using (var prepScope = setupFactory.Services.CreateAsyncScope())
        {
            PrepareScope(prepScope.ServiceProvider, storeId);
            var um = prepScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var signInManager = prepScope.ServiceProvider.GetRequiredService<SignInManager<RetailFlowIdentityUser>>();
            var user = await um.FindByEmailAsync(email);
            resetToken = await um.GeneratePasswordResetTokenAsync(user!);
            var principal = await signInManager.CreateUserPrincipalAsync(user!);
            staleTicket = new AuthenticationTicket(principal, new AuthenticationProperties { IsPersistent = true }, IdentityConstants.ApplicationScheme);
        }

        // Reset password first (rotating SecurityStamp), then attempt StoreAsync with the stale ticket
        await using (var resetScope = setupFactory.Services.CreateAsyncScope())
        {
            PrepareScope(resetScope.ServiceProvider, storeId);
            var auth = resetScope.ServiceProvider.GetRequiredService<IAuthService>();
            Assert.True(await auth.ResetPasswordAsync(new ResetPasswordCommand(email, resetToken, newPassword), CancellationToken.None));
        }

        await using (var storeScope = setupFactory.Services.CreateAsyncScope())
        {
            PrepareScope(storeScope.ServiceProvider, storeId);
            var httpContext = storeScope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext!;
            var ticketStore = (SqlSessionTicketStore)storeScope.ServiceProvider.GetRequiredService<ITicketStore>();
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => ticketStore.StoreAsync(staleTicket, httpContext, CancellationToken.None));
        }

        await using var verifyScope = setupFactory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        Assert.False(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.UserId == userId));
    }
}
