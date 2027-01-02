using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.Auth;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class SqlSessionTicketStoreIdentityScopeTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;
    private readonly Dictionary<Guid, string> _userStamps = new();

    public SqlSessionTicketStoreIdentityScopeTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    // --- Valid issuance (1-5) ---

    [Fact]
    public async Task StoreAsync_ActiveCustomerUnderMatchingStoreScope_PersistsTicketWithCustomerLifetime()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? issuedKey = null;

        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"cust-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.Customer)]);

            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            var ticket = CreateTicket(principal);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));

            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
            issuedKey = await ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);

            Assert.False(string.IsNullOrWhiteSpace(issuedKey));
            Assert.NotNull(ticket.Properties.IssuedUtc);
            Assert.NotNull(ticket.Properties.ExpiresUtc);
            var issuedAt = ticket.Properties.IssuedUtc!.Value;
            Assert.True(Math.Abs((ticket.Properties.ExpiresUtc!.Value - issuedAt.AddHours(12)).TotalSeconds) < 1.5);
            var absExp = DateTimeOffset.Parse(
                ticket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey]!,
                CultureInfo.InvariantCulture);
            Assert.True(Math.Abs((absExp - issuedAt.AddDays(7)).TotalSeconds) < 1.5);

            await using var db = _fixture.CreateDbContext();
            var persisted = await db.SessionTickets.SingleAsync(t => t.Key == issuedKey);
            Assert.Equal(userId, persisted.UserId);
            Assert.Equal(storeId, persisted.StoreId);
            Assert.Equal(TimeSpan.FromDays(7) - TimeSpan.FromHours(12), persisted.AbsoluteExpiresAtUtc - persisted.ExpiresAtUtc);
        }
        finally
        {
            await CleanupAsync([userId], [storeId], issuedKey);
        }
    }

    [Fact]
    public async Task StoreAsync_ActiveMerchantOwnerUnderMatchingStoreScope_PersistsTicketWithMerchantLifetime()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? issuedKey = null;

        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"merchant-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.MerchantOwner)]);

            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.MerchantOwner)], mfaEnrolled: "false");
            var ticket = CreateTicket(principal);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));

            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
            issuedKey = await ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);

            var issuedAt = ticket.Properties.IssuedUtc!.Value;
            Assert.True(Math.Abs((ticket.Properties.ExpiresUtc!.Value - issuedAt.AddHours(4)).TotalSeconds) < 1.5);
            var absExp = DateTimeOffset.Parse(
                ticket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey]!,
                CultureInfo.InvariantCulture);
            Assert.True(Math.Abs((absExp - issuedAt.AddHours(24)).TotalSeconds) < 1.5);

            await using var db = _fixture.CreateDbContext();
            var persisted = await db.SessionTickets.SingleAsync(t => t.Key == issuedKey);
            Assert.Equal(userId, persisted.UserId);
            Assert.Equal(storeId, persisted.StoreId);
            Assert.Equal(TimeSpan.FromHours(24) - TimeSpan.FromHours(4), persisted.AbsoluteExpiresAtUtc - persisted.ExpiresAtUtc);
        }
        finally
        {
            await CleanupAsync([userId], [storeId], issuedKey);
        }
    }

    [Fact]
    public async Task StoreAsync_ActivePlatformAdminUnderPlatformScope_PersistsTicketWithPlatformLifetime()
    {
        Guid userId = Guid.Empty;
        string? issuedKey = null;

        try
        {
            userId = await CreateUserAsync(
                storeId: null,
                $"padmin-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.PlatformAdmin)],
                identityCategory: IdentityCategory.PlatformAdmin);

            var principal = BuildPrincipal(userId, storeId: null, [nameof(AppRole.PlatformAdmin)], mfaEnrolled: "false");
            var ticket = CreateTicket(principal);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForPlatform());

            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
            issuedKey = await ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);

            var issuedAt = ticket.Properties.IssuedUtc!.Value;
            Assert.True(Math.Abs((ticket.Properties.ExpiresUtc!.Value - issuedAt.AddHours(1)).TotalSeconds) < 1.5);
            var absExp = DateTimeOffset.Parse(
                ticket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey]!,
                CultureInfo.InvariantCulture);
            Assert.True(Math.Abs((absExp - issuedAt.AddHours(8)).TotalSeconds) < 1.5);

            await using var db = _fixture.CreateDbContext();
            var persisted = await db.SessionTickets.SingleAsync(t => t.Key == issuedKey);
            Assert.Equal(userId, persisted.UserId);
            Assert.Null(persisted.StoreId);
            Assert.Equal(TimeSpan.FromHours(8) - TimeSpan.FromHours(1), persisted.AbsoluteExpiresAtUtc - persisted.ExpiresAtUtc);
        }
        finally
        {
            await CleanupAsync([userId], [], issuedKey);
        }
    }

    // Legacy Compatibility (pre-ADR-024): retained solely to verify existing session-lifetime
    // precedence behavior for pre-existing dual-role identities. This MUST NOT be treated as
    // evidence that new accounts may combine Customer and MerchantOwner capabilities.
    [Fact]
    public async Task StoreAsync_StoreUserWithCustomerAndMerchantOwner_PreservesMerchantOwnerLifetimePriority()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? issuedKey = null;

        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"dual-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.Customer), nameof(AppRole.MerchantOwner)],
                seedRolesDirectlyInDb: true,
                identityCategory: IdentityCategory.StoreManager);

            var principal = BuildPrincipal(
                userId,
                storeId,
                [nameof(AppRole.Customer), nameof(AppRole.MerchantOwner)],
                mfaEnrolled: "false");
            var ticket = CreateTicket(principal);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));

            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
            issuedKey = await ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);

            var issuedAt = ticket.Properties.IssuedUtc!.Value;
            Assert.True(Math.Abs((ticket.Properties.ExpiresUtc!.Value - issuedAt.AddHours(4)).TotalSeconds) < 1.5);
            var absExp = DateTimeOffset.Parse(
                ticket.Properties.Items[SqlSessionTicketStore.AbsoluteExpirationPropertyKey]!,
                CultureInfo.InvariantCulture);
            Assert.True(Math.Abs((absExp - issuedAt.AddHours(24)).TotalSeconds) < 1.5);

            await using var db = _fixture.CreateDbContext();
            var persisted = await db.SessionTickets.SingleAsync(t => t.Key == issuedKey);
            Assert.Equal(TimeSpan.FromHours(24) - TimeSpan.FromHours(4), persisted.AbsoluteExpiresAtUtc - persisted.ExpiresAtUtc);
        }
        finally
        {
            await CleanupAsync([userId], [storeId], issuedKey);
        }
    }

    [Fact]
    public async Task StoreAsync_ValidMfaEnrolledUserWithAmrMfa_PersistsTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? issuedKey = null;

        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"mfa-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.MerchantOwner)],
                twoFactorEnabled: true,
                mfaStatus: MfaEnrollmentStatus.Enabled);

            var principal = BuildPrincipal(
                userId,
                storeId,
                [nameof(AppRole.MerchantOwner)],
                mfaEnrolled: "true",
                amrMfaCount: 1);
            var ticket = CreateTicket(principal);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));

            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
            issuedKey = await ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);

            await using var db = _fixture.CreateDbContext();
            Assert.Equal(1, await db.SessionTickets.CountAsync(t => t.Key == issuedKey && t.UserId == userId));
        }
        finally
        {
            await CleanupAsync([userId], [storeId], issuedKey);
        }
    }

    // --- Invalid identity (6-11) ---

    [Fact]
    public async Task StoreAsync_MissingUserIdClaim_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        try
        {
            var principal = BuildPrincipal(userId: null, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), Guid.Empty);
        }
        finally
        {
            await CleanupAsync([], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_MalformedUserIdClaim_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        try
        {
            var principal = BuildPrincipalWithRawUserId("not-a-guid", storeId, [nameof(AppRole.Customer)], "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), Guid.Empty);
        }
        finally
        {
            await CleanupAsync([], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_EmptyGuidUserIdClaim_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        try
        {
            var principal = BuildPrincipal(Guid.Empty, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), Guid.Empty);
        }
        finally
        {
            await CleanupAsync([], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_DuplicateUserIdClaims_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"dupuid-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(ClaimTypes.NameIdentifier, userId.ToString()));

            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_NonExistentUser_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        var missingUserId = Guid.NewGuid();
        try
        {
            var principal = BuildPrincipal(missingUserId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), missingUserId);
        }
        finally
        {
            await CleanupAsync([], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_InactiveUser_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"inactive-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.Customer)],
                isActive: false);

            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- Tenant isolation (12-18) ---

    [Fact]
    public async Task StoreAsync_MissingIdentityLookupScope_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"noscope-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, scopeOverride: null, userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_SystemProvisioningScope_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"sysprov-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForSystemProvisioning(), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_StoreAUserUnderStoreBScope_FailsClosedAndDoesNotPersistTicket()
    {
        var storeA = await CreateStoreAsync();
        var storeB = await CreateStoreAsync();
        Guid userId = Guid.Empty;

        try
        {
            userId = await CreateUserAsync(
                storeId: storeA,
                email: $"storea-{Guid.NewGuid():N}@test.local",
                roles: [nameof(AppRole.Customer)]);

            var principal = BuildPrincipal(
                userId,
                storeA,
                roles: [nameof(AppRole.Customer)],
                mfaEnrolled: "false");

            var ticket = CreateTicket(principal);

            await using var scope = _fixture.CreateAsyncScope();
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeB));

            var httpContext = CreateHttpContext(scope.ServiceProvider);
            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => ticketStore.StoreAsync(ticket, httpContext, CancellationToken.None));

            await using var db = _fixture.CreateDbContext();
            var persistedCount = await db.SessionTickets.CountAsync(t => t.UserId == userId);
            Assert.Equal(0, persistedCount);
        }
        finally
        {
            await CleanupAsync([userId], [storeA, storeB]);
        }
    }

    [Fact]
    public async Task StoreAsync_StoreClaimMismatchWithPersistedStoreId_FailsClosedAndDoesNotPersistTicket()
    {
        var storeA = await CreateStoreAsync();
        var storeB = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeA, $"mismatch-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeB, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeA), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeA, storeB]);
        }
    }

    [Fact]
    public async Task StoreAsync_PlatformUserUnderStoreScope_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(null, $"platinstore-{Guid.NewGuid():N}@test.local", [nameof(AppRole.PlatformAdmin)], identityCategory: IdentityCategory.PlatformAdmin);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.PlatformAdmin)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_StoreUserUnderPlatformScope_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"storeinplat-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForPlatform(), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_PlatformPrincipalContainingStoreClaim_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(null, $"platstoreclaim-{Guid.NewGuid():N}@test.local", [nameof(AppRole.PlatformAdmin)], identityCategory: IdentityCategory.PlatformAdmin);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.PlatformAdmin)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForPlatform(), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- Role validation (19-24) ---

    [Fact]
    public async Task StoreAsync_EmptyRoleSet_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"noroles-{Guid.NewGuid():N}@test.local", []);
            var principal = BuildPrincipal(userId, storeId, [], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_UnsupportedRole_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"unsupported-{Guid.NewGuid():N}@test.local",
                ["UnsupportedRole"],
                seedRolesDirectlyInDb: true);
            var principal = BuildPrincipal(userId, storeId, ["UnsupportedRole"], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_PrincipalRoleClaimsDifferFromPersistedRoles_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"rolemismatch-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.MerchantOwner)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_DuplicateRoleClaims_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"duprole-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(
                userId,
                storeId,
                [nameof(AppRole.Customer), nameof(AppRole.Customer)],
                mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_PlatformAdminMixedWithStoreRoles_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"mixedrole-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.PlatformAdmin), nameof(AppRole.Customer)],
                seedRolesDirectlyInDb: true,
                identityCategory: IdentityCategory.PlatformAdmin);
            var principal = BuildPrincipal(
                userId,
                storeId,
                [nameof(AppRole.PlatformAdmin), nameof(AppRole.Customer)],
                mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_StoreRolesUnderPlatformScope_FailsClosedAndDoesNotPersistTicket()
    {
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(
                null,
                $"storeonplat-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.Customer)],
                seedRolesDirectlyInDb: true);
            var principal = BuildPrincipal(userId, null, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForPlatform(), userId);
        }
        finally
        {
            await CleanupAsync([userId], []);
        }
    }

    // --- MFA validation (25-29) ---

    [Fact]
    public async Task StoreAsync_MissingMfaEnrolledClaim_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"nomfa-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: null);
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_DuplicateMfaEnrolledClaim_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"dupmfa-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim("mfa_enrolled", "false"));
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_MfaEnrolledClaimDiffersFromPersistedState_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"mfamismatch-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "true");
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_AmrMfaWhenUserNotEnrolled_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"amrunenrolled-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false", amrMfaCount: 1);
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task StoreAsync_DuplicateAmrMfaClaims_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(
                storeId,
                $"dupamr-{Guid.NewGuid():N}@test.local",
                [nameof(AppRole.MerchantOwner)],
                twoFactorEnabled: true,
                mfaStatus: MfaEnrollmentStatus.Enabled);

            var principal = BuildPrincipal(
                userId,
                storeId,
                [nameof(AppRole.MerchantOwner)],
                mfaEnrolled: "true",
                amrMfaCount: 2);
            await AssertRejectedStoreIssuanceAsync(principal, IdentityLookupScope.ForStore(storeId), userId);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- Legacy contextless method (30) ---

    [Fact]
    public async Task StoreAsync_ContextlessLegacyOverload_FailsClosedAndDoesNotPersistTicket()
    {
        var storeId = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        try
        {
            userId = await CreateUserAsync(storeId, $"legacy-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            var principal = BuildPrincipal(userId, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false");
            var ticket = CreateTicket(principal);

            await using var scope = _fixture.CreateAsyncScope();
            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();

            await Assert.ThrowsAsync<InvalidOperationException>(() => ticketStore.StoreAsync(ticket));

            await using var db = _fixture.CreateDbContext();
            Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == userId));
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    // --- WP-01B: Session key rotation & RenewAsync immutable ownership (31-35) ---

    [Fact]
    public async Task AccountSwitching_SameStore_RequiresExplicitLogout_AndRotatesSessionKey()
    {
        var storeId = await CreateStoreAsync();
        var slug = await GetStoreSlugAsync(storeId);
        Guid userA = Guid.Empty;
        Guid userB = Guid.Empty;

        try
        {
            var emailA = $"switcha-{Guid.NewGuid():N}@test.local";
            var emailB = $"switchb-{Guid.NewGuid():N}@test.local";
            var uncreatedEmailC = $"switchc-{Guid.NewGuid():N}@test.local";
            userA = await CreateUserAsync(storeId, emailA, [nameof(AppRole.Customer)]);
            userB = await CreateUserAsync(storeId, emailB, [nameof(AppRole.MerchantOwner)]);

            using var client = _fixture.CreateHttpsClient();
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var loginA = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(emailA, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, loginA.StatusCode);

            string keyA;
            await using (var db = _fixture.CreateDbContext())
            {
                keyA = await db.SessionTickets.Where(t => t.UserId == userA).Select(t => t.Key).SingleAsync();
            }

            // 1. Login as Account B while Account A's cookie is present -> 409 Conflict
            using var conflictLoginB = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(emailB, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.Conflict, conflictLoginB.StatusCode);
            Assert.Equal("application/problem+json", conflictLoginB.Content.Headers.ContentType?.MediaType);

            // 2. Register as Account C while Account A's cookie is present -> 409 Conflict, user C not created
            using var conflictRegisterC = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/register",
                new RegisterCustomerCommand(uncreatedEmailC, "Blocked User C", "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.Conflict, conflictRegisterC.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.True(await db.SessionTickets.AnyAsync(t => t.Key == keyA && t.UserId == userA));
                Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == userB));
                Assert.False(await db.Users.AnyAsync(u => u.Email == uncreatedEmailC));
            }

            // 3. Explicit logout of Account A -> deletes server-side SessionTicket
            using var logoutA = await client.PostAsync($"/api/stores/{slug}/auth/logout", content: null);
            Assert.Equal(HttpStatusCode.NoContent, logoutA.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.False(await db.SessionTickets.AnyAsync(t => t.Key == keyA));
            }

            // 4. Separate HTTP request logs in Account B -> succeeds with a new SessionTicket key
            using var loginB = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/auth/login",
                new LoginCommand(emailB, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, loginB.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                var ticketB = await db.SessionTickets.SingleAsync(t => t.UserId == userB);
                Assert.NotEqual(keyA, ticketB.Key);
                Assert.Equal(storeId, ticketB.StoreId);
                Assert.Equal(TimeSpan.FromHours(24) - TimeSpan.FromHours(4), ticketB.AbsoluteExpiresAtUtc - ticketB.ExpiresAtUtc);
            }

            using var meB = await client.GetAsync($"/api/stores/{slug}/merchant/auth/me");
            Assert.Equal(HttpStatusCode.OK, meB.StatusCode);
            var meJson = await meB.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal(userB, meJson.GetProperty("userId").GetGuid());
            Assert.Equal(storeId, meJson.GetProperty("storeId").GetGuid());
            Assert.Equal(nameof(AppRole.MerchantOwner), meJson.GetProperty("role").GetString());
        }
        finally
        {
            await CleanupAsync([userA, userB], [storeId]);
        }
    }

    [Fact]
    public async Task AccountSwitching_CrossStore_RequiresOriginalStoreLogout_AndPreservesTenantBoundary()
    {
        var storeA = await CreateStoreAsync();
        var storeB = await CreateStoreAsync();
        var slugA = await GetStoreSlugAsync(storeA);
        var slugB = await GetStoreSlugAsync(storeB);
        Guid userA = Guid.Empty;
        Guid userB = Guid.Empty;

        try
        {
            var emailA = $"crossa-{Guid.NewGuid():N}@test.local";
            var emailB = $"crossb-{Guid.NewGuid():N}@test.local";
            userA = await CreateUserAsync(storeA, emailA, [nameof(AppRole.Customer)]);
            userB = await CreateUserAsync(storeB, emailB, [nameof(AppRole.MerchantOwner)]);

            using var client = _fixture.CreateHttpsClient();
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var loginA = await client.PostAsJsonAsync(
                $"/api/stores/{slugA}/auth/login",
                new LoginCommand(emailA, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, loginA.StatusCode);

            string keyA;
            await using (var db = _fixture.CreateDbContext())
            {
                keyA = await db.SessionTickets.Where(t => t.UserId == userA).Select(t => t.Key).SingleAsync();
            }

            // Cross-store login attempt on Store B while Store A cookie is present -> 409 Conflict
            using var conflictLoginB = await client.PostAsJsonAsync(
                $"/api/stores/{slugB}/auth/login",
                new LoginCommand(emailB, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.Conflict, conflictLoginB.StatusCode);

            // Cross-store logout attempt on Store B is blocked with 403 Forbidden by TenantClaimMatchEndpointFilter
            using var forbiddenLogoutB = await client.PostAsync($"/api/stores/{slugB}/auth/logout", content: null);
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenLogoutB.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.True(await db.SessionTickets.AnyAsync(t => t.Key == keyA && t.UserId == userA));
                Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == userB));
            }

            // Logout on Store A succeeds -> removes keyA
            using var logoutA = await client.PostAsync($"/api/stores/{slugA}/auth/logout", content: null);
            Assert.Equal(HttpStatusCode.NoContent, logoutA.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.False(await db.SessionTickets.AnyAsync(t => t.Key == keyA));
            }

            // Now Store B login succeeds with a fresh SessionTicket
            using var loginB = await client.PostAsJsonAsync(
                $"/api/stores/{slugB}/merchant/auth/login",
                new LoginCommand(emailB, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, loginB.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                var ticketB = await db.SessionTickets.SingleAsync(t => t.UserId == userB);
                Assert.NotEqual(keyA, ticketB.Key);
                Assert.Equal(storeB, ticketB.StoreId);
            }
        }
        finally
        {
            await CleanupAsync([userA, userB], [storeA, storeB]);
        }
    }

    [Fact]
    public async Task AccountSwitching_CustomerToPlatformAdmin_RequiresExplicitLogout_AndEnforces8HourAbsoluteLifetime()
    {
        var storeId = await CreateStoreAsync();
        var slug = await GetStoreSlugAsync(storeId);
        Guid customerId = Guid.Empty;
        Guid adminId = Guid.Empty;

        try
        {
            var custEmail = $"cust2plat-{Guid.NewGuid():N}@test.local";
            var adminEmail = $"platadmin-{Guid.NewGuid():N}@test.local";
            customerId = await CreateUserAsync(storeId, custEmail, [nameof(AppRole.Customer)]);
            adminId = await CreateUserAsync(null, adminEmail, [nameof(AppRole.PlatformAdmin)], identityCategory: IdentityCategory.PlatformAdmin);

            using var client = _fixture.CreateHttpsClient();
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var loginCust = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(custEmail, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, loginCust.StatusCode);

            string custKey;
            await using (var db = _fixture.CreateDbContext())
            {
                custKey = await db.SessionTickets.Where(t => t.UserId == customerId).Select(t => t.Key).SingleAsync();
            }

            using var conflictAdmin = await client.PostAsJsonAsync(
                "/api/platform/auth/login",
                new LoginCommand(adminEmail, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.Conflict, conflictAdmin.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.True(await db.SessionTickets.AnyAsync(t => t.Key == custKey));
                Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == adminId));
            }

            using var logoutCust = await client.PostAsync($"/api/stores/{slug}/auth/logout", content: null);
            Assert.Equal(HttpStatusCode.NoContent, logoutCust.StatusCode);

            using var loginAdmin = await client.PostAsJsonAsync(
                "/api/platform/auth/login",
                new LoginCommand(adminEmail, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, loginAdmin.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.False(await db.SessionTickets.AnyAsync(t => t.Key == custKey));
                var adminTicket = await db.SessionTickets.SingleAsync(t => t.UserId == adminId);
                Assert.NotEqual(custKey, adminTicket.Key);
                Assert.Null(adminTicket.StoreId);
                Assert.True(adminTicket.AbsoluteExpiresAtUtc <= adminTicket.CreatedAtUtc.AddHours(8).AddSeconds(1));
                Assert.Equal(TimeSpan.FromHours(8) - TimeSpan.FromHours(1), adminTicket.AbsoluteExpiresAtUtc - adminTicket.ExpiresAtUtc);
            }
        }
        finally
        {
            await CleanupAsync([customerId, adminId], [storeId]);
        }
    }

    [Fact]
    public async Task EnableTwoFactor_WhenSignedIn_UpgradesActiveSessionToMfa_AndRevokesOtherSessions()
    {
        var storeId = await CreateStoreAsync();
        var slug = await GetStoreSlugAsync(storeId);
        Guid userId = Guid.Empty;

        try
        {
            var email = $"stepup-{Guid.NewGuid():N}@test.local";
            userId = await CreateUserAsync(storeId, email, [nameof(AppRole.Customer)]);

            using var otherClient = _fixture.CreateHttpsClient();
            otherClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var otherLogin = await otherClient.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(email, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, otherLogin.StatusCode);

            using var client = _fixture.CreateHttpsClient();
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(email, "Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.Equal(2, await db.SessionTickets.CountAsync(t => t.UserId == userId));
            }

            using var setupResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/2fa/setup",
                new BeginTwoFactorSetupCommand("Wp01!StrongPass#2026"));
            Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);
            var setupDto = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>();
            var uri = new Uri(setupDto!.AuthenticatorUri);
            var secret = System.Web.HttpUtility.ParseQueryString(uri.Query)["secret"]!;
            var code = TotpCryptoHelper.ComputeTotpForTime(secret, DateTimeOffset.UtcNow).ToString("D6");

            using var enableResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/2fa/enable",
                new EnableTwoFactorCommand(code));
            Assert.Equal(HttpStatusCode.OK, enableResp.StatusCode);

            string remainingKey;
            await using (var db = _fixture.CreateDbContext())
            {
                var remaining = await db.SessionTickets.SingleAsync(t => t.UserId == userId);
                remainingKey = remaining.Key;
                Assert.Null(TicketSerializer.Default.Deserialize(remaining.Value));
            }

            await using (var scope = _fixture.CreateAsyncScope())
            {
                var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
                var ticket = await ticketStore.RetrieveAsync(
                    remainingKey,
                    TestPortalOriginsHelper.CreatePortalHttpContext(scope.ServiceProvider, RetailFlow.Api.Auth.PortalKind.Storefront),
                    CancellationToken.None);
                Assert.NotNull(ticket);
                Assert.Equal("true", ticket!.Principal.FindFirstValue("mfa_enrolled"));
                Assert.True(ticket.Principal.HasClaim("amr", "mfa"));
            }

            // Other session was revoked; active MFA-upgraded session remains valid
            using var otherMe = await otherClient.GetAsync($"/api/stores/{slug}/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, otherMe.StatusCode);
            using var activeMe = await client.GetAsync($"/api/stores/{slug}/auth/me");
            Assert.Equal(HttpStatusCode.OK, activeMe.StatusCode);
        }
        finally
        {
            await CleanupAsync([userId], [storeId]);
        }
    }

    [Fact]
    public async Task RenewAsync_DifferentUserId_FailsClosedAndPreservesExistingOwnership()
    {
        var storeId = await CreateStoreAsync();
        Guid userA = Guid.Empty;
        Guid userB = Guid.Empty;
        string? keyA = null;

        try
        {
            userA = await CreateUserAsync(storeId, $"renA-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);
            userB = await CreateUserAsync(storeId, $"renB-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));
            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();

            var ticketA = CreateTicket(BuildPrincipal(userA, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false"));
            keyA = await ticketStore.StoreAsync(ticketA, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);

            var ticketB = CreateTicket(BuildPrincipal(userB, storeId, [nameof(AppRole.Customer)], mfaEnrolled: "false"));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => ticketStore.RenewAsync(keyA, ticketB, CreateHttpContext(scope.ServiceProvider), CancellationToken.None));

            await using var db = _fixture.CreateDbContext();
            var persisted = await db.SessionTickets.SingleAsync(t => t.Key == keyA);
            Assert.Equal(userA, persisted.UserId);
            Assert.Equal(storeId, persisted.StoreId);
        }
        finally
        {
            await CleanupAsync([userA, userB], [storeId], keyA);
        }
    }

    [Fact]
    public async Task RenewAsync_DifferentStoreId_FailsClosedAndPreservesExistingOwnership()
    {
        var storeA = await CreateStoreAsync();
        var storeB = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? keyA = null;

        try
        {
            userId = await CreateUserAsync(storeA, $"renstore-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);

            await using var scope = _fixture.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeA));
            var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();

            var ticketA = CreateTicket(BuildPrincipal(userId, storeA, [nameof(AppRole.Customer)], mfaEnrolled: "false"));
            keyA = await ticketStore.StoreAsync(ticketA, CreateHttpContext(scope.ServiceProvider), CancellationToken.None);

            var ticketWithStoreB = CreateTicket(BuildPrincipal(userId, storeB, [nameof(AppRole.Customer)], mfaEnrolled: "false"));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => ticketStore.RenewAsync(keyA, ticketWithStoreB, CreateHttpContext(scope.ServiceProvider), CancellationToken.None));

            await using var db = _fixture.CreateDbContext();
            var persisted = await db.SessionTickets.SingleAsync(t => t.Key == keyA);
            Assert.Equal(userId, persisted.UserId);
            Assert.Equal(storeA, persisted.StoreId);
        }
        finally
        {
            await CleanupAsync([userId], [storeA, storeB], keyA);
        }
    }

    [Fact]
    public async Task RenewAsync_CrossTenantScope_FailsClosed()
    {
        var storeA = await CreateStoreAsync();
        var storeB = await CreateStoreAsync();
        Guid userId = Guid.Empty;
        string? keyA = null;

        try
        {
            userId = await CreateUserAsync(storeA, $"rencross-{Guid.NewGuid():N}@test.local", [nameof(AppRole.Customer)]);

            await using var scopeA = _fixture.CreateAsyncScope();
            scopeA.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeA));
            var ticketStore = scopeA.ServiceProvider.GetRequiredService<ITicketStore>();

            var ticketA = CreateTicket(BuildPrincipal(userId, storeA, [nameof(AppRole.Customer)], mfaEnrolled: "false"));
            keyA = await ticketStore.StoreAsync(ticketA, CreateHttpContext(scopeA.ServiceProvider), CancellationToken.None);

            await using var scopeB = _fixture.CreateAsyncScope();
            scopeB.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeB));

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => ticketStore.RenewAsync(keyA, ticketA, CreateHttpContext(scopeB.ServiceProvider), CancellationToken.None));
        }
        finally
        {
            await CleanupAsync([userId], [storeA, storeB], keyA);
        }
    }

    private async Task<string> GetStoreSlugAsync(Guid storeId)
    {
        await using var db = _fixture.CreateDbContext();
        return await db.Stores.Where(s => s.Id == storeId).Select(s => s.Slug).SingleAsync();
    }

    // --- Helpers ---

    private async Task AssertRejectedStoreIssuanceAsync(
        ClaimsPrincipal principal,
        IdentityLookupScope? scopeOverride,
        Guid userIdToCheck)
    {
        var ticket = CreateTicket(principal);

        await using var scope = _fixture.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        if (scopeOverride is not null)
        {
            scopeAccessor.SetCurrent(scopeOverride);
        }
        else
        {
            scopeAccessor.Clear();
        }

        var ticketStore = scope.ServiceProvider.GetRequiredService<ITicketStore>();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ticketStore.StoreAsync(ticket, CreateHttpContext(scope.ServiceProvider), CancellationToken.None));

        if (userIdToCheck != Guid.Empty)
        {
            await using var db = _fixture.CreateDbContext();
            Assert.Equal(0, await db.SessionTickets.CountAsync(t => t.UserId == userIdToCheck));
        }
    }

    private static DefaultHttpContext CreateHttpContext(IServiceProvider requestServices) =>
        new() { RequestServices = requestServices };

    private static AuthenticationTicket CreateTicket(ClaimsPrincipal principal) =>
        new(principal, new AuthenticationProperties(), CookieAuthenticationDefaults.AuthenticationScheme);

    private async Task<Guid> CreateStoreAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        await using var scope = _fixture.CreateAsyncScope();
        var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(scope.ServiceProvider);
        var store = await platform.CreateStoreAsync(
            new CreateStoreCommand($"WP01 Store {suffix}", $"wp01-{suffix}", StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
            CancellationToken.None);
        Assert.True(await platform.ApproveStoreAsync(store.Id, CancellationToken.None));
        return store.Id;
    }

    private async Task<Guid> CreateUserAsync(
        Guid? storeId,
        string email,
        IReadOnlyList<string> roles,
        bool isActive = true,
        bool twoFactorEnabled = false,
        MfaEnrollmentStatus mfaStatus = MfaEnrollmentStatus.NotEnrolled,
        bool seedRolesDirectlyInDb = false,
        IdentityCategory? identityCategory = null)
    {
        var effectiveCategory = identityCategory ?? (
            !storeId.HasValue
                ? IdentityCategory.PlatformAdmin
                : roles.Contains(IdentityRoleNames.MerchantOwner, StringComparer.OrdinalIgnoreCase)
                    ? IdentityCategory.StoreManager
                    : IdentityCategory.Customer);
        await using var scope = _fixture.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(storeId.HasValue
            ? IdentityLookupScope.ForStore(storeId.Value)
            : IdentityLookupScope.ForPlatform());

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var roleResult = await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = Guid.NewGuid(),
                    Name = role,
                    NormalizedName = role.ToUpperInvariant()
                });
                Assert.True(roleResult.Succeeded, string.Join("; ", roleResult.Errors.Select(e => e.Description)));
            }
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            IdentityCategory = effectiveCategory,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = "WP01 Test User",
            IsActive = isActive,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            TwoFactorEnabled = twoFactorEnabled,
            MfaEnrollmentStatus = mfaStatus
        };

        var createResult = await userManager.CreateAsync(user, "Wp01!StrongPass#2026");
        Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(e => e.Description)));
        _userStamps[user.Id] = (await userManager.GetSecurityStampAsync(user))!;

        if (roles.Count > 0)
        {
            if (seedRolesDirectlyInDb)
            {
                await using var db = _fixture.CreateDbContext();
                var normalizedRoles = roles.Select(r => r.ToUpperInvariant()).ToArray();
                var roleEntities = await db.Roles
                    .Where(r => normalizedRoles.Contains(r.NormalizedName))
                    .ToListAsync();
                foreach (var roleEntity in roleEntities)
                {
                    db.UserRoles.Add(new IdentityUserRole<Guid>
                    {
                        UserId = user.Id,
                        RoleId = roleEntity.Id
                    });
                }
                await db.SaveChangesAsync();
            }
            else
            {
                var addRoleResult = await userManager.AddToRolesAsync(user, roles);
                Assert.True(addRoleResult.Succeeded, string.Join("; ", addRoleResult.Errors.Select(e => e.Description)));
            }
        }

        return user.Id;
    }

    private ClaimsPrincipal BuildPrincipal(
        Guid? userId,
        Guid? storeId,
        IReadOnlyList<string> roles,
        string? mfaEnrolled,
        int amrMfaCount = 0) =>
        BuildPrincipalWithRawUserId(userId?.ToString(), storeId, roles, mfaEnrolled, amrMfaCount);

    private ClaimsPrincipal BuildPrincipalWithRawUserId(
        string? rawUserId,
        Guid? storeId,
        IReadOnlyList<string> roles,
        string? mfaEnrolled,
        int amrMfaCount = 0)
    {
        var claims = new List<Claim>();
        if (rawUserId is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, rawUserId));
            if (Guid.TryParse(rawUserId, out var parsedId) && _userStamps.TryGetValue(parsedId, out var stamp))
            {
                claims.Add(new Claim("AspNet.Identity.SecurityStamp", stamp));
            }
        }

        if (storeId.HasValue)
        {
            claims.Add(new Claim("store_id", storeId.Value.ToString()));
        }

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var portalClaim = roles.Contains(nameof(AppRole.PlatformAdmin), StringComparer.Ordinal)
            ? "platform"
            : roles.Contains(nameof(AppRole.MerchantOwner), StringComparer.Ordinal)
                ? "merchant"
                : "storefront";
        claims.Add(new Claim("rf:portal", portalClaim));

        if (mfaEnrolled is not null)
        {
            claims.Add(new Claim("mfa_enrolled", mfaEnrolled));
        }

        for (var i = 0; i < amrMfaCount; i++)
        {
            claims.Add(new Claim("amr", "mfa"));
        }

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    private async Task CleanupAsync(
        IEnumerable<Guid> userIds,
        IEnumerable<Guid> storeIds,
        params string?[] ticketKeys)
    {
        var validKeys = ticketKeys.Where(k => !string.IsNullOrWhiteSpace(k)).Cast<string>().Distinct().ToArray();
        var validUserIds = userIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        var validStoreIds = storeIds.Where(id => id != Guid.Empty).Distinct().ToArray();

        await using var db = _fixture.CreateDbContext();
        if (validKeys.Length > 0)
        {
            await db.SessionTickets.Where(t => validKeys.Contains(t.Key)).ExecuteDeleteAsync();
        }

        if (validUserIds.Length > 0)
        {
            await db.SessionTickets.Where(t => validUserIds.Contains(t.UserId)).ExecuteDeleteAsync();
            await db.Users.Where(u => validUserIds.Contains(u.Id)).ExecuteDeleteAsync();
        }

        if (validStoreIds.Length > 0)
        {
            await _fixture.DeleteStoresAsync(validStoreIds);
        }
    }
}
