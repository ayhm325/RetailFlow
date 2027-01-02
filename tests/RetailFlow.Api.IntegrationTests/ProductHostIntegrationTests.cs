using System.Net;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ProductHostIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private const string ProductionHost = TestPortalOriginsHelper.StorefrontHost;
    private readonly CatalogSqlTestFixture _fixture;

    public ProductHostIntegrationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task DevelopmentHost_StartsAndServesLiveReadyAndOpenApi()
    {
        await using var factory = CreateDevelopmentFactory();
        using var client = CreateHttpsClient(factory, "localhost");

        using var liveResponse = await client.GetAsync("/health/live");
        var liveBody = await liveResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);
        Assert.Equal("Healthy", liveBody);
        AssertNoInternalLeakage(liveBody);

        using var readyResponse = await client.GetAsync("/health/ready");
        var readyBody = await readyResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, readyResponse.StatusCode);
        Assert.Equal("Healthy", readyBody);
        AssertNoInternalLeakage(readyBody);

        using var healthDetailsResponse = await client.GetAsync("/health/ready/details");
        Assert.Equal(HttpStatusCode.Unauthorized, healthDetailsResponse.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var conn = db.Database.GetDbConnection();
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT DB_NAME();";
            var activeDbName = Convert.ToString(await cmd.ExecuteScalarAsync());
            Assert.Equal(_fixture.OwnedDatabaseForTest!.DatabaseName, activeDbName);
            Assert.NotEqual("RetailFlowProduct", activeDbName);
        }

        using var openApiResponse = await client.GetAsync("/openapi/v1.json");
        var openApiBody = await openApiResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);
        Assert.Contains("\"openapi\"", openApiBody, StringComparison.Ordinal);
    }

    [Fact]
    public void ProductionHost_WithMissingAllowedHosts_FailsStartup()
    {
        using var factory = CreateProductionFactory(allowedHosts: null);

        var exception = Assert.ThrowsAny<Exception>(() =>
        {
            using var _ = factory.CreateClient();
        });

        Assert.Contains("AllowedHosts", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ProductionHost_WithWildcardAllowedHosts_FailsStartup()
    {
        using var factory = CreateProductionFactory(allowedHosts: "*");

        var exception = Assert.ThrowsAny<Exception>(() =>
        {
            using var _ = factory.CreateClient();
        });

        Assert.Contains("AllowedHosts", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("[::]")]
    [InlineData("retail.example.com;0.0.0.0")]
    [InlineData("retail.example.com;[::]")]
    [InlineData("   ")]
    [InlineData(".example.com")]
    public void ProductionHost_WithUnsafeOrEmptyAllowedHosts_FailsStartup(string allowedHosts)
    {
        using var factory = CreateProductionFactory(allowedHosts);

        var exception = Assert.ThrowsAny<Exception>(() =>
        {
            using var _ = factory.CreateClient();
        });

        Assert.Contains("AllowedHosts", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("0.0.0.0")]
    [InlineData("[::]")]
    [InlineData("staging.example.com;0.0.0.0")]
    [InlineData("staging.example.com;[::]")]
    public void StagingHost_WithWildcardOrUnsafeAllowedHosts_FailsStartup(string allowedHosts)
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Staging);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
                        ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
                        ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    values["AllowedHosts"] = allowedHosts;
                    config.AddInMemoryCollection(values);
                });
            });

        var exception = Assert.ThrowsAny<Exception>(() =>
        {
            using var _ = factory.CreateClient();
        });

        Assert.Contains("AllowedHosts", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductionHost_AcceptsConfiguredHost_RejectsDisallowedHost_AndDisablesOpenApi()
    {
        await using var factory = CreateProductionFactory(ProductionHost);

        using var allowedClient = CreateHttpsClient(factory, ProductionHost);
        using var liveResponse = await allowedClient.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);

        using var openApiResponse = await allowedClient.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.NotFound, openApiResponse.StatusCode);

        using var disallowedClient = CreateHttpsClient(factory, "evil.example.com");
        using var rejectedResponse = await disallowedClient.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.BadRequest, rejectedResponse.StatusCode);
    }

    [Fact]
    public void ProductionHost_RejectsForwardedHeadersEnabledWithoutTrustedProxyAllowlist()
    {
        using var factory = CreateProductionFactory(
            ProductionHost,
            new Dictionary<string, string?>
            {
                ["ForwardedHeaders:Enabled"] = "true"
            });

        var exception = Assert.Throws<OptionsValidationException>(() =>
        {
            using var _ = factory.CreateClient();
        });

        Assert.Contains("KnownProxies or KnownNetworks", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ProductionHost_RejectsAutomaticForwardedHeadersTrustOverride()
    {
        using var factory = CreateProductionFactory(
            ProductionHost,
            new Dictionary<string, string?>
            {
                ["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "true"
            });

        var exception = Assert.Throws<OptionsValidationException>(() =>
        {
            using var _ = factory.CreateClient();
        });

        Assert.Contains("Automatic forwarded-header trust is disabled", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductionHost_WhenForwardedHeadersEnabled_AcceptsXForwardedProtoFromConfiguredProxy()
    {
        await using var factory = CreateProductionFactory(
            ProductionHost,
            new Dictionary<string, string?>
            {
                ["ForwardedHeaders:Enabled"] = "true",
                ["ForwardedHeaders:KnownProxies:0"] = "127.0.0.1"
            });

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri($"http://{ProductionHost}"),
                AllowAutoRedirect = false
            });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ProductionHost_WhenHttpsRedirectionDisabledForReverseProxy_ServesHttpHealthLiveWithoutRedirect()
    {
        await using var factory = CreateProductionFactory(
            ProductionHost,
            new Dictionary<string, string?>
            {
                ["HttpsRedirection:Enabled"] = "false",
                ["ForwardedHeaders:Enabled"] = "true",
                ["ForwardedHeaders:KnownProxies:0"] = "172.28.0.10"
            });

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri($"http://{ProductionHost}"),
                AllowAutoRedirect = false
            });

        using var response = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void ProductionHost_RejectsInvalidForwardedHeadersProxyEntry()
    {
        using var factory = CreateProductionFactory(
            ProductionHost,
            new Dictionary<string, string?>
            {
                ["ForwardedHeaders:Enabled"] = "true",
                ["ForwardedHeaders:KnownProxies:0"] = "not-an-ip"
            });

        var exception = Assert.Throws<OptionsValidationException>(() =>
        {
            using var _ = factory.CreateClient();
        });

        Assert.Contains("invalid IP", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProductionHost_ReturnsProblemDetailsWithoutStackTrace_OnUnhandledException()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
                builder.ConfigureServices(services =>
                {
                    services.AddSingleton<IStartupFilter>(
                        new ThrowingWebRootStartupFilter());
                });
            });

        using var client = CreateHttpsClient(factory, ProductionHost);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/store-a/catalog");
        request.Headers.Add("Accept", "application/json, text/html");

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("Sensitive internal failure", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ThrowingFileProvider", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StaticFilesAndSpaFallback_WorkWhenIndexExists_AndKeepApiRoutesAs404()
    {
        var webRoot = CreateTempWebRoot(withIndexHtml: true, withStaticAsset: true);

        try
        {
            await using var factory = CreateDevelopmentFactory(webRoot);
            using var client = CreateHttpsClient(factory, "localhost");

            // 1. Existing static asset is served.
            using var assetResponse = await client.GetAsync("/app.js");
            var assetBody = await assetResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, assetResponse.StatusCode);
            Assert.Contains("retailflow-static-asset", assetBody, StringComparison.Ordinal);

            // 2. SPA fallback serves index.html for client navigation routes and sets Vary: Accept.
            using var spaRequest = new HttpRequestMessage(HttpMethod.Get, "/store-a/catalog");
            spaRequest.Headers.Add("Accept", "text/html");

            using var spaResponse = await client.SendAsync(spaRequest);
            var spaBody = await spaResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, spaResponse.StatusCode);
            Assert.Equal("text/html", spaResponse.Content.Headers.ContentType?.MediaType);
            Assert.Contains("Accept", spaResponse.Headers.Vary, StringComparer.OrdinalIgnoreCase);
            Assert.Contains("retailflow-test-spa", spaBody, StringComparison.Ordinal);

            // 2b. HEAD request for SPA route succeeds with text/html and empty body.
            using var headRequest = new HttpRequestMessage(HttpMethod.Head, "/store-a/catalog");
            headRequest.Headers.Add("Accept", "text/html");

            using var headResponse = await client.SendAsync(headRequest);
            var headBody = await headResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, headResponse.StatusCode);
            Assert.Equal("text/html", headResponse.Content.Headers.ContentType?.MediaType);
            Assert.Contains("Accept", headResponse.Headers.Vary, StringComparer.OrdinalIgnoreCase);
            Assert.Empty(headBody);

            // 3. Unknown /api route must return 404, never index.html.
            using var apiRequest = new HttpRequestMessage(HttpMethod.Get, "/api/not-existing");
            apiRequest.Headers.Add("Accept", "text/html");

            using var apiResponse = await client.SendAsync(apiRequest);
            var apiBody = await apiResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.NotFound, apiResponse.StatusCode);
            Assert.DoesNotContain("retailflow-test-spa", apiBody, StringComparison.Ordinal);

            // 4. Unknown /health route must return 404, never index.html.
            using var healthResponse = await client.GetAsync("/health/not-existing");
            Assert.Equal(HttpStatusCode.NotFound, healthResponse.StatusCode);

            // 5. Missing static asset must return 404, never index.html.
            using var missingAssetRequest = new HttpRequestMessage(HttpMethod.Get, "/assets/missing.js");
            missingAssetRequest.Headers.Add("Accept", "text/html");
            using var missingAssetResponse = await client.SendAsync(missingAssetRequest);
            Assert.Equal(HttpStatusCode.NotFound, missingAssetResponse.StatusCode);

            // 6. Non-browser requests (no Accept or Accept: application/json) must not receive index.html.
            using var noAcceptResponse = await client.GetAsync("/store-a/catalog");
            Assert.Equal(HttpStatusCode.NotFound, noAcceptResponse.StatusCode);

            using var jsonAcceptRequest = new HttpRequestMessage(HttpMethod.Get, "/store-a/catalog");
            jsonAcceptRequest.Headers.Add("Accept", "application/json");
            using var jsonAcceptResponse = await client.SendAsync(jsonAcceptRequest);
            Assert.Equal(HttpStatusCode.NotFound, jsonAcceptResponse.StatusCode);

            // 7. Non-GET/HEAD requests must not receive index.html.
            using var postRequest = new HttpRequestMessage(HttpMethod.Post, "/store-a/catalog");
            postRequest.Headers.Add("Accept", "text/html");
            using var postResponse = await client.SendAsync(postRequest);
            Assert.Equal(HttpStatusCode.NotFound, postResponse.StatusCode);
        }
        finally
        {
            DeleteTempDirectory(webRoot);
        }
    }

    [Theory]
    [InlineData("text/html", HttpStatusCode.OK)]
    [InlineData("text/html;q=1", HttpStatusCode.OK)]
    [InlineData("text/html;q=0.5", HttpStatusCode.OK)]
    [InlineData("text/html;q=0", HttpStatusCode.NotFound)]
    [InlineData("application/json, text/html;q=0", HttpStatusCode.NotFound)]
    [InlineData("application/json, text/html;q=0, */*;q=1", HttpStatusCode.NotFound)]
    [InlineData("text/html;q=0, text/html;q=0.8", HttpStatusCode.NotFound)]
    [InlineData("application/json", HttpStatusCode.NotFound)]
    [InlineData("*/*", HttpStatusCode.NotFound)]
    [InlineData("invalid/media/type;;;", HttpStatusCode.NotFound)]
    [InlineData("text/html;q=notanumber", HttpStatusCode.NotFound)]
    public async Task SpaFallback_RespectsTypedAcceptHeaderQualityNegotiation(
        string acceptHeader,
        HttpStatusCode expectedStatus)
    {
        var webRoot = CreateTempWebRoot(withIndexHtml: true, withStaticAsset: false);

        try
        {
            await using var factory = CreateDevelopmentFactory(webRoot);
            using var client = CreateHttpsClient(factory, "localhost");

            using var request = new HttpRequestMessage(HttpMethod.Get, "/store-a/catalog");
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);

            using var response = await client.SendAsync(request);
            Assert.Equal(expectedStatus, response.StatusCode);

            if (expectedStatus == HttpStatusCode.OK)
            {
                Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
                Assert.Contains("Accept", response.Headers.Vary, StringComparer.OrdinalIgnoreCase);
            }
        }
        finally
        {
            DeleteTempDirectory(webRoot);
        }
    }

    [Fact]
    public async Task HostStartsCleanly_WhenIndexHtmlIsAbsent()
    {
        var webRoot = CreateTempWebRoot(withIndexHtml: false, withStaticAsset: false);

        try
        {
            await using var factory = CreateDevelopmentFactory(webRoot);
            using var client = CreateHttpsClient(factory, "localhost");

            using var liveResponse = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);

            using var missingSpaResponse = await client.GetAsync("/store-a/catalog");
            Assert.Equal(HttpStatusCode.NotFound, missingSpaResponse.StatusCode);
        }
        finally
        {
            DeleteTempDirectory(webRoot);
        }
    }

    private WebApplicationFactory<Program> CreateDevelopmentFactory(
        string? webRootPath = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString
                    });
                });
                if (webRootPath is not null)
                {
                    builder.UseWebRoot(webRootPath);
                }
            });
    }

    private WebApplicationFactory<Program> CreateProductionFactory(
        string? allowedHosts,
        IReadOnlyDictionary<string, string?>? additionalSettings = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    if (allowedHosts is null)
                    {
                        values.Remove("AllowedHosts");
                    }
                    else if (!string.Equals(allowedHosts, ProductionHost, StringComparison.Ordinal))
                    {
                        values["AllowedHosts"] = allowedHosts;
                    }

                    if (additionalSettings is not null)
                    {
                        foreach (var setting in additionalSettings)
                        {
                            values[setting.Key] = setting.Value;
                        }
                    }

                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            });
    }

    private static HttpClient CreateHttpsClient(
        WebApplicationFactory<Program> factory,
        string host)
    {
        return factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri($"https://{host}"),
                AllowAutoRedirect = false
            });
    }

    private static void AssertNoInternalLeakage(string body)
    {
        Assert.DoesNotContain("ConnectionStrings", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ASPNETCORE_", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.OrdinalIgnoreCase);
    }

    private static string CreateTempWebRoot(
        bool withIndexHtml,
        bool withStaticAsset)
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "RetailFlow.ProductHostTests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(path);

        if (withIndexHtml)
        {
            File.WriteAllText(
                Path.Combine(path, "index.html"),
                "<!doctype html><html><body>retailflow-test-spa</body></html>");
        }

        if (withStaticAsset)
        {
            File.WriteAllText(
                Path.Combine(path, "app.js"),
                "console.log('retailflow-static-asset');");
        }

        return path;
    }

    [Fact]
    public async Task SpaIndexAndFallback_InjectPerRequestCspNonce_WithoutUnsafeInline()
    {
        var tempWebRoot = CreateTempWebRoot(withIndexHtml: true, withStaticAsset: false);

        try
        {
            await using var factory = CreateDevelopmentFactory(tempWebRoot);
            using var client = CreateHttpsClient(factory, "localhost");

            using var req1 = new HttpRequestMessage(HttpMethod.Get, "/");
            req1.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("text/html"));
            using var resp1 = await client.SendAsync(req1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
            Assert.Equal("no-store", resp1.Headers.CacheControl?.ToString());
            var csp1 = resp1.Headers.GetValues("Content-Security-Policy").Single();
            Assert.DoesNotContain("unsafe-inline", csp1, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("img-src 'self' data: https:;", csp1, StringComparison.Ordinal);
            Assert.Contains("style-src 'self' 'nonce-", csp1, StringComparison.Ordinal);
            var html1 = await resp1.Content.ReadAsStringAsync();
            var match1 = System.Text.RegularExpressions.Regex.Match(html1, "<meta name=\"csp-nonce\" content=\"([^\"]+)\"");
            Assert.True(match1.Success);
            Assert.Contains($"'nonce-{match1.Groups[1].Value}'", csp1, StringComparison.Ordinal);

            using var req2 = new HttpRequestMessage(HttpMethod.Get, "/s/cedar/merchant/products");
            req2.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("text/html"));
            using var resp2 = await client.SendAsync(req2);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            var csp2 = resp2.Headers.GetValues("Content-Security-Policy").Single();
            var html2 = await resp2.Content.ReadAsStringAsync();
            var match2 = System.Text.RegularExpressions.Regex.Match(html2, "<meta name=\"csp-nonce\" content=\"([^\"]+)\"");
            Assert.True(match2.Success);
            Assert.Contains($"'nonce-{match2.Groups[1].Value}'", csp2, StringComparison.Ordinal);
            Assert.NotEqual(match1.Groups[1].Value, match2.Groups[1].Value);
        }
        finally
        {
            DeleteTempDirectory(tempWebRoot);
        }
    }

    [Fact]
    public async Task HashedAssets_EmitImmutableCacheControl_WhileIndexRemainsNoStore()
    {
        var tempWebRoot = CreateTempWebRoot(withIndexHtml: true, withStaticAsset: false);
        var assetsDir = Path.Combine(tempWebRoot, "assets");
        Directory.CreateDirectory(assetsDir);
        File.WriteAllText(Path.Combine(assetsDir, "index-abc12345.js"), "console.log('hashed-asset');");

        try
        {
            await using var factory = CreateDevelopmentFactory(tempWebRoot);
            using var client = CreateHttpsClient(factory, "localhost");

            using var assetResp = await client.GetAsync("/assets/index-abc12345.js");
            Assert.Equal(HttpStatusCode.OK, assetResp.StatusCode);
            Assert.Equal("public, max-age=31536000, immutable", assetResp.Headers.CacheControl?.ToString());

            using var indexReq = new HttpRequestMessage(HttpMethod.Get, "/");
            indexReq.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("text/html"));
            using var indexResp = await client.SendAsync(indexReq);
            Assert.Equal(HttpStatusCode.OK, indexResp.StatusCode);
            Assert.Equal("no-store", indexResp.Headers.CacheControl?.ToString());
        }
        finally
        {
            DeleteTempDirectory(tempWebRoot);
        }
    }

    private static void DeleteTempDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private sealed class ThrowingWebRootStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                var env = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>();
                env.WebRootFileProvider = new ThrowingFileProvider("index.html");
                next(app);
            };
        }
    }

    private sealed class ThrowingFileProvider : IFileProvider
    {
        private readonly string _triggerPath;

        public ThrowingFileProvider(string triggerPath)
        {
            _triggerPath = triggerPath;
        }

        public IDirectoryContents GetDirectoryContents(string subpath)
            => NotFoundDirectoryContents.Singleton;

        public IFileInfo GetFileInfo(string subpath)
        {
            if (string.Equals(subpath, _triggerPath, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Sensitive internal failure");
            }

            return new NotFoundFileInfo(subpath);
        }

        public IChangeToken Watch(string filter)
            => NullChangeToken.Singleton;
    }
}
