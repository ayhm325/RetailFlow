using System.Net;
using System.Net.Http.Json;
using System.Text;

using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class AnonymousAuthCsrfAndContentTypeTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public AnonymousAuthCsrfAndContentTypeTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AnonymousAuthRoutes_RejectNonJsonContentTypes_AndCrossOriginLoginCsrf()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), $"CSRF Auth Store {suffix}", $"csrf-auth-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        var company = MerchantAccount.Create(Guid.NewGuid(), $"CSRF Company {suffix}", DateTimeOffset.UtcNow, slug: $"csrf-co-{suffix}");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.MerchantAccounts.Add(company);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            var jsonOnlyStoreRoutes = new[]
            {
                $"/api/stores/{store.Slug}/auth/login",
                $"/api/stores/{store.Slug}/auth/register",
                $"/api/stores/{store.Slug}/auth/forgot-password",
                $"/api/stores/{store.Slug}/auth/reset-password",
                $"/api/stores/{store.Slug}/auth/confirm-email",
                $"/api/stores/{store.Slug}/auth/resend-confirmation",
                $"/api/stores/{store.Slug}/merchant/auth/accept-invitation",
                $"/api/stores/{store.Slug}/merchant/auth/mfa/enroll/verify",
                $"/api/stores/{store.Slug}/merchant/auth/mfa/verify",
                $"/api/stores/{store.Slug}/auth/mfa/enroll/verify",
                $"/api/stores/{store.Slug}/auth/mfa/verify"
            };

            var jsonOnlyPlatformRoutes = new[]
            {
                "/api/platform/auth/login",
                "/api/platform/auth/forgot-password",
                "/api/platform/auth/reset-password",
                "/api/platform/auth/confirm-email",
                "/api/platform/auth/resend-confirmation"
            };

            foreach (var route in jsonOnlyStoreRoutes.Concat(jsonOnlyPlatformRoutes))
            {
                // 1. application/x-www-form-urlencoded -> rejected (415 or 404 via routing) without executing handler
                using var formContent = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["email"] = "attacker@example.com",
                    ["password"] = "Password123456789!"
                });
                using var formResponse = await client.PostAsync(route, formContent);
                Assert.True(
                    formResponse.StatusCode is HttpStatusCode.UnsupportedMediaType or HttpStatusCode.NotFound,
                    $"Route {route} (form-urlencoded) returned {(int)formResponse.StatusCode} {formResponse.StatusCode}");

                // 2. text/plain (CORS-safelisted content type) -> rejected (415 or 404)
                using var textContent = new StringContent("{\"email\":\"a@b.com\"}", Encoding.UTF8, "text/plain");
                using var textResponse = await client.PostAsync(route, textContent);
                Assert.True(
                    textResponse.StatusCode is HttpStatusCode.UnsupportedMediaType or HttpStatusCode.NotFound,
                    $"Route {route} (text/plain) returned {(int)textResponse.StatusCode} {textResponse.StatusCode}");

                // 3. multipart/form-data -> rejected (415 or 404)
                using var multipart = new MultipartFormDataContent
                {
                    { new StringContent("attacker@example.com"), "email" }
                };
                using var multipartResponse = await client.PostAsync(route, multipart);
                Assert.True(
                    multipartResponse.StatusCode is HttpStatusCode.UnsupportedMediaType or HttpStatusCode.NotFound,
                    $"Route {route} (multipart/form-data) returned {(int)multipartResponse.StatusCode} {multipartResponse.StatusCode}");
            }

            // 4. Cross-origin Login-CSRF / anonymous state-changing requests -> 403 ProblemDetails
            var crossOriginRoutes = new (string Route, object? Body)[]
            {
                ($"/api/stores/{store.Slug}/auth/login", new LoginCommand("nobody@example.com", "Str0ngPassphrase!1")),
                ($"/api/stores/{store.Slug}/auth/register", new RegisterCustomerCommand("nobody@example.com", "Name", "Str0ngPassphrase!1")),
                ($"/api/stores/{store.Slug}/auth/forgot-password", new ForgotPasswordCommand("nobody@example.com")),
                ($"/api/stores/{store.Slug}/auth/mfa/enroll/setup", null),
                ($"/api/stores/{store.Slug}/auth/mfa/cancel", null),
                ($"/api/stores/{store.Slug}/merchant/auth/accept-invitation", new { }),
                ($"/api/stores/{store.Slug}/merchant/auth/mfa/enroll/setup", null),
                ($"/api/stores/{store.Slug}/merchant/auth/mfa/cancel", null),
                ($"/api/stores/{store.Slug}/merchant/auth/mfa/verify", new { }),
                ($"/api/companies/{company.Slug}/auth/login", new LoginCommand("nobody@example.com", "Str0ngPassphrase!1")),
                ("/api/platform/auth/login", new LoginCommand("nobody@example.com", "Str0ngPassphrase!1"))
            };

            foreach (var (route, body) in crossOriginRoutes)
            {
                using var evilOriginReq = new HttpRequestMessage(HttpMethod.Post, route);
                evilOriginReq.Headers.Add("X-CSRF", "1");
                evilOriginReq.Headers.Add("Origin", "https://evil.example");
                if (body is not null)
                {
                    evilOriginReq.Content = JsonContent.Create(body);
                }

                using var evilOriginResp = await client.SendAsync(evilOriginReq);
                Assert.Equal(HttpStatusCode.Forbidden, evilOriginResp.StatusCode);
                Assert.Equal("application/problem+json", evilOriginResp.Content.Headers.ContentType?.MediaType);

                using var crossSiteReq = new HttpRequestMessage(HttpMethod.Post, route);
                crossSiteReq.Headers.Add("X-CSRF", "1");
                crossSiteReq.Headers.Add("Sec-Fetch-Site", "cross-site");
                if (body is not null)
                {
                    crossSiteReq.Content = JsonContent.Create(body);
                }

                using var crossSiteResp = await client.SendAsync(crossSiteReq);
                Assert.Equal(HttpStatusCode.Forbidden, crossSiteResp.StatusCode);
                Assert.Equal("application/problem+json", crossSiteResp.Content.Headers.ContentType?.MediaType);
            }

            // A sibling portal is same-site at the registrable-domain level, but not same-origin.
            using (var siblingPortalRequest = new HttpRequestMessage(
                       HttpMethod.Post,
                       $"/api/stores/{store.Slug}/merchant/auth/accept-invitation"))
            {
                siblingPortalRequest.Headers.Add("X-CSRF", "1");
                siblingPortalRequest.Headers.Add("Origin", "https://company.retailflow.test");
                siblingPortalRequest.Headers.Add("Sec-Fetch-Site", "same-site");
                siblingPortalRequest.Content = JsonContent.Create(new { });
                using var siblingPortalResponse = await client.SendAsync(siblingPortalRequest);
                Assert.Equal(HttpStatusCode.Forbidden, siblingPortalResponse.StatusCode);
            }

            // 5. Bodyless cookie-bearing MFA challenge endpoints require X-CSRF: 1
            foreach (var route in new[]
            {
                $"/api/stores/{store.Slug}/auth/mfa/enroll/setup",
                $"/api/stores/{store.Slug}/auth/mfa/cancel",
                $"/api/stores/{store.Slug}/merchant/auth/mfa/enroll/setup",
                $"/api/stores/{store.Slug}/merchant/auth/mfa/cancel"
            })
            {
                using var missingCsrfReq = new HttpRequestMessage(HttpMethod.Post, route);
                using var missingCsrfResp = await client.SendAsync(missingCsrfReq);
                Assert.Equal(HttpStatusCode.Forbidden, missingCsrfResp.StatusCode);
                Assert.Equal("application/problem+json", missingCsrfResp.Content.Headers.ContentType?.MediaType);
            }
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.MerchantAccounts.Where(a => a.Id == company.Id).ExecuteDeleteAsync();
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }
}
