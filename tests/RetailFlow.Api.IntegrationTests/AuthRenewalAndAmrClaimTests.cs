using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Auth;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class AuthRenewalAndAmrClaimTests
{
    [Fact]
    public async Task CheckSlidingExpiration_SuppressesRenewal_WhenScopeIsMissingOrMismatched()
    {
        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();
        var scopeAccessor = new IdentityLookupScopeAccessor();
        var events = CreateCookieEvents(scopeAccessor);

        var storeAPrincipal = new ClaimsPrincipal(
            new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim("store_id", storeA.ToString())],
                IdentityConstants.ApplicationScheme));

        // 1. Unscoped (public) request -> suppress renewal
        scopeAccessor.Clear();
        var ctxNull = CreateSlidingContext(storeAPrincipal);
        await events.CheckSlidingExpiration(ctxNull);
        Assert.False(ctxNull.ShouldRenew);

        // 2. Store B scope with Store A cookie -> suppress renewal (RF-AUTH-01)
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeB));
        var ctxCrossStore = CreateSlidingContext(storeAPrincipal);
        await events.CheckSlidingExpiration(ctxCrossStore);
        Assert.False(ctxCrossStore.ShouldRenew);

        // 3. Platform scope with Store A cookie -> suppress renewal
        scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
        var ctxPlatformMismatch = CreateSlidingContext(storeAPrincipal);
        await events.CheckSlidingExpiration(ctxPlatformMismatch);
        Assert.False(ctxPlatformMismatch.ShouldRenew);

        // 4. Matching Store A scope -> preserve renewal
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA));
        var ctxMatch = CreateSlidingContext(storeAPrincipal);
        await events.CheckSlidingExpiration(ctxMatch);
        Assert.True(ctxMatch.ShouldRenew);
    }

    [Fact]
    public async Task ScopedRoleStore_RejectsAmrClaimMutation()
    {
        using var db = CreateUnopenedDbContext();
        var store = new ScopedRoleStore(db, Options.Create(new IdentityOptions()));
        var role = new RetailFlowIdentityRole { Id = Guid.NewGuid(), Name = "Customer", NormalizedName = "CUSTOMER" };

        var addEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.AddClaimAsync(role, new Claim("amr", "mfa")));
        Assert.Contains("amr", addEx.Message, StringComparison.OrdinalIgnoreCase);

        var removeEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.RemoveClaimAsync(role, new Claim("AMR", "mfa")));
        Assert.Contains("amr", removeEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ScopedUserStore_RejectsAmrClaimMutation()
    {
        using var db = CreateUnopenedDbContext();
        var scopeAccessor = new IdentityLookupScopeAccessor();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(Guid.NewGuid()));
        var store = new ScopedUserStore(
            db,
            scopeAccessor,
            new EphemeralDataProtectionProvider(),
            Options.Create(new IdentityOptions()));
        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = scopeAccessor.Current!.StoreId,
            UserName = "user",
            Email = "user@example.test"
        };

        var addEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.AddClaimsAsync(user, [new Claim("amr", "mfa")]));
        Assert.Contains("amr", addEx.Message, StringComparison.OrdinalIgnoreCase);

        var removeEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.RemoveClaimsAsync(user, [new Claim("AMR", "mfa")]));
        Assert.Contains("amr", removeEx.Message, StringComparison.OrdinalIgnoreCase);

        var replaceEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.ReplaceClaimAsync(user, new Claim("custom", "1"), new Claim("amr", "mfa")));
        Assert.Contains("amr", replaceEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RetailFlowClaimsPrincipalFactory_StripsPersistedAmrClaims()
    {
        var identityOptions = Options.Create(new IdentityOptions());
        var userStore = new StubUserClaimStore(
            [new Claim("amr", "mfa"), new Claim("AMR", "pwd"), new Claim("custom", "keep")]);
        var roleStore = new StubRoleStore();
        using var userManager = new UserManager<RetailFlowIdentityUser>(
            userStore,
            identityOptions,
            new PasswordHasher<RetailFlowIdentityUser>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            services: null!,
            NullLogger<UserManager<RetailFlowIdentityUser>>.Instance);
        using var roleManager = new RoleManager<RetailFlowIdentityRole>(
            roleStore,
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            NullLogger<RoleManager<RetailFlowIdentityRole>>.Instance);

        var factory = new RetailFlowClaimsPrincipalFactory(userManager, roleManager, identityOptions);
        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = Guid.NewGuid(),
            UserName = "user-name",
            DisplayName = "Test User",
            Email = "user@example.test",
            TwoFactorEnabled = true,
            MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled
        };

        var principal = await factory.CreateAsync(user);

        Assert.Empty(principal.FindAll(c => string.Equals(c.Type, "amr", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal("keep", principal.FindFirstValue("custom"));
        Assert.Equal("true", principal.FindFirstValue("mfa_enrolled"));
    }

    private sealed class StubUserClaimStore(IList<Claim> claims)
        : IUserClaimStore<RetailFlowIdentityUser>, IUserRoleStore<RetailFlowIdentityUser>
    {
        public Task<IList<Claim>> GetClaimsAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(claims);
        public Task AddClaimsAsync(RetailFlowIdentityUser user, IEnumerable<Claim> newClaims, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task ReplaceClaimAsync(RetailFlowIdentityUser user, Claim claim, Claim newClaim, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RemoveClaimsAsync(RetailFlowIdentityUser user, IEnumerable<Claim> removeClaims, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IList<RetailFlowIdentityUser>> GetUsersForClaimAsync(Claim claim, CancellationToken cancellationToken) =>
            Task.FromResult<IList<RetailFlowIdentityUser>>([]);
        public Task AddToRoleAsync(RetailFlowIdentityUser user, string roleName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RemoveFromRoleAsync(RetailFlowIdentityUser user, string roleName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IList<string>> GetRolesAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult<IList<string>>([]);
        public Task<bool> IsInRoleAsync(RetailFlowIdentityUser user, string roleName, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task<IList<RetailFlowIdentityUser>> GetUsersInRoleAsync(string roleName, CancellationToken cancellationToken) =>
            Task.FromResult<IList<RetailFlowIdentityUser>>([]);
        public Task<string> GetUserIdAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(user.Id.ToString());
        public Task<string?> GetUserNameAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(user.UserName);
        public Task SetUserNameAsync(RetailFlowIdentityUser user, string? userName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<string?> GetNormalizedUserNameAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(user.NormalizedUserName);
        public Task SetNormalizedUserNameAsync(RetailFlowIdentityUser user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IdentityResult> CreateAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> UpdateAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> DeleteAsync(RetailFlowIdentityUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<RetailFlowIdentityUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) => Task.FromResult<RetailFlowIdentityUser?>(null);
        public Task<RetailFlowIdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => Task.FromResult<RetailFlowIdentityUser?>(null);
        public void Dispose() { }
    }

    private sealed class StubRoleStore : IRoleStore<RetailFlowIdentityRole>
    {
        public Task<IdentityResult> CreateAsync(RetailFlowIdentityRole role, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> UpdateAsync(RetailFlowIdentityRole role, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> DeleteAsync(RetailFlowIdentityRole role, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<string> GetRoleIdAsync(RetailFlowIdentityRole role, CancellationToken cancellationToken) => Task.FromResult(role.Id.ToString());
        public Task<string?> GetRoleNameAsync(RetailFlowIdentityRole role, CancellationToken cancellationToken) => Task.FromResult(role.Name);
        public Task SetRoleNameAsync(RetailFlowIdentityRole role, string? roleName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<string?> GetNormalizedRoleNameAsync(RetailFlowIdentityRole role, CancellationToken cancellationToken) => Task.FromResult(role.NormalizedName);
        public Task SetNormalizedRoleNameAsync(RetailFlowIdentityRole role, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<RetailFlowIdentityRole?> FindByIdAsync(string roleId, CancellationToken cancellationToken) => Task.FromResult<RetailFlowIdentityRole?>(null);
        public Task<RetailFlowIdentityRole?> FindByNameAsync(string normalizedRoleName, CancellationToken cancellationToken) => Task.FromResult<RetailFlowIdentityRole?>(null);
        public void Dispose() { }
    }

    private static RetailFlowDbContext CreateUnopenedDbContext() =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer("Server=unused;Database=Unused;Encrypt=True;")
            .Options);

    private static RetailFlowCookieEvents CreateCookieEvents(IIdentityLookupScopeAccessor scopeAccessor) =>
        new(
            null!,
            null!,
            scopeAccessor,
            Options.Create(new PlatformSecurityOptions()),
            TimeProvider.System,
            NullLogger<RetailFlowCookieEvents>.Instance,
            Options.Create(new PortalOriginsOptions()),
            new Microsoft.Extensions.Hosting.Internal.HostingEnvironment
            {
                EnvironmentName = Microsoft.Extensions.Hosting.Environments.Development
            });

    private static CookieSlidingExpirationContext CreateSlidingContext(ClaimsPrincipal principal)
    {
        var httpContext = new DefaultHttpContext();
        var scheme = new AuthenticationScheme(
            IdentityConstants.ApplicationScheme,
            IdentityConstants.ApplicationScheme,
            typeof(RetailFlowCookieAuthenticationHandler));
        var ticket = new AuthenticationTicket(
            principal,
            new AuthenticationProperties(),
            IdentityConstants.ApplicationScheme);
        return new CookieSlidingExpirationContext(
            httpContext,
            scheme,
            new CookieAuthenticationOptions(),
            ticket,
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(6))
        {
            ShouldRenew = true
        };
    }
}
