using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class PlatformAdminAndInvitationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public PlatformAdminAndInvitationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class CapturingInvitationEmailSender : IRetailFlowEmailSender
    {
        public ConcurrentQueue<(string ToEmail, string StoreName, string Link)> Invitations { get; } = new();

        public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendMerchantInvitationAsync(string toEmail, string storeName, string invitationLink, CancellationToken cancellationToken)
        {
            Invitations.Enqueue((toEmail, storeName, invitationLink));
            return Task.CompletedTask;
        }
    }

    private WebApplicationFactory<Program> CreateFactory(
        IRetailFlowEmailSender sender,
        Dictionary<string, string?>? extraConfig = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["PlatformSecurity:RequireMerchantMfa"] = "false",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
                    };

                    if (extraConfig is not null)
                    {
                        foreach (var kvp in extraConfig)
                        {
                            values[kvp.Key] = kvp.Value;
                        }
                    }

                    config.AddInMemoryCollection(values);
                });

                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IRetailFlowEmailSender>();
                    services.AddSingleton<IRetailFlowEmailSender>(sender);
                });
            });
    }

    private static HttpRequestMessage WithCsrf(HttpMethod method, string url, object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Add("X-CSRF", "1");
        if (body is not null)
        {
            req.Content = JsonContent.Create(body);
        }

        return req;
    }

    private static async Task<Guid> CreateAndLoginPlatformAdminAsync(
        IServiceProvider rootServices,
        HttpClient adminClient,
        string email)
    {
        var adminId = Guid.NewGuid();
        using (var scope = rootServices.CreateAsyncScope())
        {
            var accessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            accessor.SetCurrent(IdentityLookupScope.ForPlatform());
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole { Name = IdentityRoleNames.PlatformAdmin });
            }

            var admin = new RetailFlowIdentityUser
            {
                Id = adminId,
                UserName = adminId.ToString("N"),
                Email = email,
                DisplayName = "Platform Admin",
                StoreId = null,
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            Assert.True((await userManager.CreateAsync(admin, "Adm1nPassphrase!99")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, null, email);
        }

        using var loginResp = await adminClient.SendAsync(WithCsrf(
            HttpMethod.Post,
            "/api/platform/auth/login",
            new LoginCommand(email, "Adm1nPassphrase!99")));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        return adminId;
    }

    [Fact]
    public async Task PlatformReadEndpoints_EnforcePlatformAdminAuth_AndSupportFilteringSortingPagination()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var adminClient = _fixture.CreateHttpsClient();
        using var anonClient = _fixture.CreateHttpsClient();
        using var customerClient = _fixture.CreateHttpsClient();

        using var scope = _fixture.CreateAsyncScope();
        var adminId = await CreateAndLoginPlatformAdminAsync(
            scope.ServiceProvider,
            adminClient,
            $"plat-read-{suffix}@example.com");

        Guid? storeAId = null;
        Guid? storeBId = null;

        try
        {
            // 1. Unauthenticated -> 401
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/platform/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/platform/stores")).StatusCode);

            // 2. Create Store A (Active) & Store B (PendingApproval)
            using var createAResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                "/api/platform/stores",
                new CreateStoreCommand($"Alpha Read {suffix}", $"alpha-{suffix}", StoreType.Physical, "JOD", "Asia/Amman", true, false)));
            Assert.Equal(HttpStatusCode.Created, createAResp.StatusCode);
            var storeA = (await createAResp.Content.ReadFromJsonAsync<PlatformStoreDto>())!;
            storeAId = storeA.Id;

            using var approveResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{storeA.Id}/approve"));
            Assert.Equal(HttpStatusCode.NoContent, approveResp.StatusCode);

            using var createBResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                "/api/platform/stores",
                new CreateStoreCommand($"Beta Pending {suffix}", $"beta-{suffix}", StoreType.OnlineOnly, "USD", "UTC", true, false)));
            Assert.Equal(HttpStatusCode.Created, createBResp.StatusCode);
            var storeB = (await createBResp.Content.ReadFromJsonAsync<PlatformStoreDto>())!;
            storeBId = storeB.Id;

            // 3. Customer -> 403 Forbidden on Platform read routes
            customerClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                _fixture,
                customerClient,
                storeA.Slug,
                storeA.Id,
                $"cust-plat-{suffix}@example.com",
                "Customer",
                "CustPassphrase!1");
            Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync("/api/platform/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync("/api/platform/stores")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync($"/api/platform/stores/{storeA.Id}")).StatusCode);

            // 4. Overview & Filtered Store Listing
            var overview = await adminClient.GetFromJsonAsync<PlatformOverviewDto>("/api/platform/overview");
            Assert.NotNull(overview);
            Assert.True(overview.TotalStores >= 2);
            Assert.True(overview.ActiveStores >= 1);
            Assert.True(overview.PendingApprovalStores >= 1);

            var filtered = await adminClient.GetFromJsonAsync<PagedPlatformStoresDto>(
                $"/api/platform/stores?search={Uri.EscapeDataString(suffix)}&status={(int)StoreStatus.Active}&sort=name_asc&page=1&pageSize=10");
            Assert.NotNull(filtered);
            var single = Assert.Single(filtered.Items);
            Assert.Equal(storeA.Id, single.Id);

            // Invalid pagination -> 400
            Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.GetAsync("/api/platform/stores?page=0&pageSize=10")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.GetAsync("/api/platform/stores?page=1&pageSize=999")).StatusCode);

            // 5. Store Details without leaking secrets
            var details = await adminClient.GetFromJsonAsync<PlatformStoreDetailsDto>($"/api/platform/stores/{storeA.Id}");
            Assert.NotNull(details);
            Assert.Equal(storeA.Slug, details.Slug);
            Assert.Equal("Asia/Amman", details.TimeZoneId);

            var rawDetails = await adminClient.GetStringAsync($"/api/platform/stores/{storeA.Id}");
            Assert.DoesNotContain("passwordHash", rawDetails, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("securityStamp", rawDetails, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("tokenHash", rawDetails, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(new[] { storeAId, storeBId }.Where(x => x.HasValue).Select(x => x!.Value).ToArray());
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task LegacyMerchantOwnerInvitationEndpoints_Return410Gone()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sender = new CapturingInvitationEmailSender();
        using var factory = CreateFactory(sender);
        Assert.Same(sender, factory.Services.GetRequiredService<IRetailFlowEmailSender>());
        var clientOptions = new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        };

        using var adminClient = factory.CreateClient(clientOptions);
        using var merchantClient = factory.CreateClient(clientOptions);
        using var merchantClient2 = factory.CreateClient(clientOptions);

        var adminId = await CreateAndLoginPlatformAdminAsync(
            factory.Services,
            adminClient,
            $"plat-inv-{suffix}@example.com");

        Guid? storeAId = null;
        Guid? storeBId = null;

        try
        {
            using var createAResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                "/api/platform/stores",
                new CreateStoreCommand($"Invite Store A {suffix}", $"inv-a-{suffix}", StoreType.Physical, "JOD", "Asia/Amman", true, false)));
            var storeA = (await createAResp.Content.ReadFromJsonAsync<PlatformStoreDto>())!;
            storeAId = storeA.Id;

            using var createBResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                "/api/platform/stores",
                new CreateStoreCommand($"Invite Store B {suffix}", $"inv-b-{suffix}", StoreType.Physical, "JOD", "Asia/Amman", true, false)));
            var storeB = (await createBResp.Content.ReadFromJsonAsync<PlatformStoreDto>())!;
            storeBId = storeB.Id;

            await adminClient.SendAsync(WithCsrf(HttpMethod.Post, $"/api/platform/stores/{storeB.Id}/approve"));

            // IA-09 (2026-12-30 Owner Decision): Legacy store-level Merchant Owner invitation POST/Resend return 410 Gone with no-store.
            using var pendingInviteResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{storeA.Id}/invitations",
                new CreateMerchantInvitationCommand($"owner-a-{suffix}@example.com")));
            Assert.Equal(HttpStatusCode.Gone, pendingInviteResp.StatusCode);
            Assert.True(pendingInviteResp.Headers.CacheControl?.NoStore);
            var pendingBody = await pendingInviteResp.Content.ReadAsStringAsync();
            Assert.Contains("LEGACY_MERCHANT_OWNER_INVITATION_DISABLED", pendingBody, StringComparison.Ordinal);

            // Approve Store A — legacy POST/Resend must remain 410 Gone even for Active stores.
            await adminClient.SendAsync(WithCsrf(HttpMethod.Post, $"/api/platform/stores/{storeA.Id}/approve"));

            var invitedEmail = $"owner-a-{suffix}@example.com";
            using var inviteResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{storeA.Id}/invitations",
                new CreateMerchantInvitationCommand(invitedEmail)));
            Assert.Equal(HttpStatusCode.Gone, inviteResp.StatusCode);
            Assert.True(inviteResp.Headers.CacheControl?.NoStore);
            var inviteRaw = await inviteResp.Content.ReadAsStringAsync();
            Assert.Contains("LEGACY_MERCHANT_OWNER_INVITATION_DISABLED", inviteRaw, StringComparison.Ordinal);

            using var resendResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{storeA.Id}/invitations/{Guid.NewGuid()}/resend"));
            Assert.Equal(HttpStatusCode.Gone, resendResp.StatusCode);
            Assert.True(resendResp.Headers.CacheControl?.NoStore);
            Assert.Contains("LEGACY_MERCHANT_OWNER_INVITATION_DISABLED", await resendResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            // Verify no legacy invitation or user was created.
            using (var scope = factory.Services.CreateScope())
            {
                var verifyDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                Assert.Equal(0, await verifyDb.MerchantInvitations.AsNoTracking().CountAsync(i => i.StoreId == storeA.Id));
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(new[] { storeAId, storeBId }.Where(x => x.HasValue).Select(x => x!.Value).ToArray());
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task LegacyDirectMerchantOwnerEndpoint_Returns410Gone_WhenDisabled()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sender = new CapturingInvitationEmailSender();
        using var factory = CreateFactory(
            sender,
            new Dictionary<string, string?>
            {
                ["PlatformSecurity:AllowLegacyDirectMerchantCreation"] = "false"
            });

        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });

        var adminId = await CreateAndLoginPlatformAdminAsync(
            factory.Services,
            adminClient,
            $"plat-legacy-{suffix}@example.com");

        Guid? storeId = null;
        try
        {
            using var createResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                "/api/platform/stores",
                new CreateStoreCommand($"Legacy Guard {suffix}", $"legacy-guard-{suffix}", StoreType.Physical, "JOD", "Asia/Amman", true, false)));
            var store = (await createResp.Content.ReadFromJsonAsync<PlatformStoreDto>())!;
            storeId = store.Id;

            using var legacyResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{store.Id}/merchant-owner",
                new CreateMerchantUserCommand($"legacy-{suffix}@example.com", "Legacy", "ValidMerchPass!12345")));
            Assert.Equal(HttpStatusCode.Gone, legacyResp.StatusCode);
            Assert.Contains("no-store", legacyResp.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            var legacyBody = await legacyResp.Content.ReadAsStringAsync();
            Assert.Contains("LEGACY_DIRECT_OWNER_CREATION_DISABLED", legacyBody, StringComparison.Ordinal);
        }
        finally
        {
            if (storeId.HasValue)
            {
                await _fixture.DeleteStoresAsync(storeId.Value);
            }
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }
}
