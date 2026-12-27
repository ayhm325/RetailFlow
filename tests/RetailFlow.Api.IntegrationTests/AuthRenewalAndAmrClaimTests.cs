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
            NullLogger<RetailFlowCookieEvents>.Instance);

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
