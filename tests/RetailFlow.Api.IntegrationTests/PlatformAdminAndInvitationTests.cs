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
    public async Task MerchantInvitation_FullLifecycle_OutboxFragment_Replay_CrossTenant_And_Concurrency()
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

            // 1. Cannot invite while Store A is PendingApproval -> 409
            using var pendingInviteResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{storeA.Id}/invitations",
                new CreateMerchantInvitationCommand($"owner-a-{suffix}@example.com")));
            Assert.Equal(HttpStatusCode.Conflict, pendingInviteResp.StatusCode);

            // Approve Store A
            await adminClient.SendAsync(WithCsrf(HttpMethod.Post, $"/api/platform/stores/{storeA.Id}/approve"));

            // 2. Invite Merchant on Active Store A -> 201 + no token leaked in DTO
            var invitedEmail = $"owner-a-{suffix}@example.com";
            using var inviteResp = await adminClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{storeA.Id}/invitations",
                new CreateMerchantInvitationCommand(invitedEmail)));
            Assert.Equal(HttpStatusCode.Created, inviteResp.StatusCode);
            var inviteRaw = await inviteResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("token", inviteRaw, StringComparison.OrdinalIgnoreCase);

            // 3. Process EmailOutbox -> sends #token= fragment (never ?token=) and clears ProtectedDeliveryToken
            // EmailOutboxBackgroundService may already claim/process the message before the manual call.
            using (var scope = factory.Services.CreateScope())
            {
                var processor = scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>();
                var deadline = DateTime.UtcNow.AddSeconds(20);
                while (!sender.Invitations.Any(x => x.ToEmail == invitedEmail) && DateTime.UtcNow < deadline)
                {
                    await processor.ProcessDueBatchAsync(CancellationToken.None);
                    if (!sender.Invitations.Any(x => x.ToEmail == invitedEmail))
                    {
                        await Task.Delay(25);
                    }
                }
            }

            var delivered = Assert.Single(sender.Invitations, x => x.ToEmail == invitedEmail);
            Assert.Contains("#token=", delivered.Link, StringComparison.Ordinal);
            Assert.DoesNotContain("?token=", delivered.Link, StringComparison.Ordinal);

            var tokenMatch = Regex.Match(delivered.Link, @"#token=([^&]+)");
            Assert.True(tokenMatch.Success);
            var rawToken = Uri.UnescapeDataString(tokenMatch.Groups[1].Value);

            await using (var db = _fixture.CreateDbContext())
            {
                var dbInv = await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.StoreId == storeA.Id);
                Assert.Null(dbInv.ProtectedDeliveryToken);
                Assert.Equal(MerchantInvitationStatus.Pending, dbInv.Status);
            }

            // 4. Cross-store acceptance rejected (Store A token used on Store B)
            using var crossStoreResp = await merchantClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{storeB.Slug}/auth/accept-invitation",
                new AcceptMerchantInvitationCommand(rawToken, "Cross Tenant", "ValidMerchPass!12345")));
            Assert.Equal(HttpStatusCode.BadRequest, crossStoreResp.StatusCode);

            // 5. Concurrent acceptance -> at most 1 succeeds (RowVersion concurrency guard)
            var t1 = merchantClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{storeA.Slug}/auth/accept-invitation",
                new AcceptMerchantInvitationCommand(rawToken, "Owner One", "ValidMerchPass!12345")));
            var t2 = merchantClient2.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{storeA.Slug}/auth/accept-invitation",
                new AcceptMerchantInvitationCommand(rawToken, "Owner Two", "ValidMerchPass!12345")));
            var results = await Task.WhenAll(t1, t2);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(results, r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest);

            // 6. Replay accepted invitation -> 409 Conflict
            using var replayResp = await merchantClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{storeA.Slug}/auth/accept-invitation",
                new AcceptMerchantInvitationCommand(rawToken, "Replay", "ValidMerchPass!12345")));
            Assert.Equal(HttpStatusCode.Conflict, replayResp.StatusCode);

            // 7. Merchant can authenticate into Store A and access Merchant Workspace
            using var loginResp = await merchantClient.SendAsync(WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{storeA.Slug}/auth/login",
                new LoginCommand(invitedEmail, "ValidMerchPass!12345")));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await merchantClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/orders")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await merchantClient.GetAsync($"/api/stores/{storeB.Slug}/merchant/orders")).StatusCode);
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
