using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace RetailFlow.Api.IntegrationTests;

[Trait("Category", "PublishArtifact")]
public sealed class PublishedArtifactIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public PublishedArtifactIntegrationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task PublishedArtifact_ServesSpaAssetsAndPreservesHostRoutingAndSecurityHeaders()
    {
        var publishDirectory = Environment.GetEnvironmentVariable("RETAILFLOW_PUBLISH_DIRECTORY");
        Assert.False(string.IsNullOrWhiteSpace(publishDirectory), "RETAILFLOW_PUBLISH_DIRECTORY must point to the assembled Product Host publish directory.");

        var publishRoot = Path.GetFullPath(publishDirectory!);
        var webRoot = Path.Combine(publishRoot, "wwwroot");
        var indexPath = Path.Combine(webRoot, "index.html");

        Assert.True(Directory.Exists(webRoot), $"Published web root was not found: {webRoot}");
        Assert.True(File.Exists(indexPath), $"Published SPA index was not found: {indexPath}");

        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Production);
                builder.UseWebRoot(webRoot);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformSecurity:RequireAdminMfa"] = "true",
                        ["PlatformSecurity:RequireMerchantMfa"] = "true",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            });

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false
            });

        using var rootRequest = new HttpRequestMessage(HttpMethod.Get, "/");
        rootRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        using var rootResponse = await client.SendAsync(rootRequest);
        var html = await rootResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, rootResponse.StatusCode);
        Assert.Equal("text/html", rootResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", rootResponse.Headers.CacheControl?.ToString());

        Assert.True(
            rootResponse.Headers.TryGetValues("Content-Security-Policy", out var cspValues),
            "The Product Host must keep its Content-Security-Policy response header.");
        var csp = Assert.Single(cspValues!);
        var nonceMatch = Regex.Match(csp, "'nonce-([^']+)'", RegexOptions.CultureInvariant);
        Assert.True(nonceMatch.Success, "The response CSP must contain a per-response nonce.");

        var nonceMeta = Regex.Match(
            html,
            "<meta\\s+name=\"csp-nonce\"\\s+content=\"([^\"]+)\"",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Assert.True(nonceMeta.Success, "The SPA index must receive the Product Host CSP nonce metadata.");
        Assert.Equal(nonceMatch.Groups[1].Value, nonceMeta.Groups[1].Value);

        var referencedAssets = ExtractLocalAssetUrls(html);
        Assert.NotEmpty(referencedAssets);

        foreach (var assetUrl in referencedAssets)
        {
            using var assetResponse = await client.GetAsync(assetUrl);
            Assert.Equal(HttpStatusCode.OK, assetResponse.StatusCode);
            Assert.NotEqual("text/html", assetResponse.Content.Headers.ContentType?.MediaType);

            var extension = Path.GetExtension(new Uri(client.BaseAddress!, assetUrl).AbsolutePath).ToLowerInvariant();
            var mediaType = assetResponse.Content.Headers.ContentType?.MediaType;
            if (extension == ".js" || extension == ".mjs")
            {
                Assert.True(mediaType is "text/javascript" or "application/javascript", $"Unexpected JavaScript content type: {mediaType}");
            }
            else if (extension == ".css")
            {
                Assert.Equal("text/css", mediaType);
            }
        }

        await AssertPublicAssetAsync(client, "/favicon.svg", "image/svg+xml");
        await AssertPublicAssetAsync(client, "/brand/nexacore/logo-compact.svg", "image/svg+xml");
        await AssertPublicAssetAsync(client, "/images/nexacore/hero-banner.webp", "image/webp");

        using var deepLinkRequest = new HttpRequestMessage(HttpMethod.Get, "/store-a/catalog");
        deepLinkRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        using var deepLinkResponse = await client.SendAsync(deepLinkRequest);
        var deepLinkHtml = await deepLinkResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, deepLinkResponse.StatusCode);
        Assert.Equal("text/html", deepLinkResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", deepLinkResponse.Headers.CacheControl?.ToString());
        Assert.Contains("id=\"root\"", deepLinkHtml, StringComparison.Ordinal);

        using var missingAssetRequest = new HttpRequestMessage(HttpMethod.Get, "/assets/__publish_artifact_missing__.js");
        missingAssetRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        using var missingAssetResponse = await client.SendAsync(missingAssetRequest);
        Assert.Equal(HttpStatusCode.NotFound, missingAssetResponse.StatusCode);
        Assert.NotEqual("text/html", missingAssetResponse.Content.Headers.ContentType?.MediaType);

        using var apiRequest = new HttpRequestMessage(HttpMethod.Get, "/api/__publish_artifact_missing__");
        apiRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        using var apiResponse = await client.SendAsync(apiRequest);
        Assert.Equal(HttpStatusCode.NotFound, apiResponse.StatusCode);
        Assert.NotEqual("text/html", apiResponse.Content.Headers.ContentType?.MediaType);

        using var healthRequest = new HttpRequestMessage(HttpMethod.Get, "/health/__publish_artifact_missing__");
        healthRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        using var healthResponse = await client.SendAsync(healthRequest);
        Assert.Equal(HttpStatusCode.NotFound, healthResponse.StatusCode);
        Assert.NotEqual("text/html", healthResponse.Content.Headers.ContentType?.MediaType);
    }

    private static async Task AssertPublicAssetAsync(HttpClient client, string path, string expectedMediaType)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedMediaType, response.Content.Headers.ContentType?.MediaType);
    }

    private static IReadOnlyCollection<string> ExtractLocalAssetUrls(string html)
    {
        var urls = new List<string>();
        var tagMatches = Regex.Matches(html, @"(?is)<(?<element>script|link)\b[^>]*>");

        foreach (Match tagMatch in tagMatches)
        {
            var element = tagMatch.Groups["element"].Value;
            var attributeName = string.Equals(element, "script", StringComparison.OrdinalIgnoreCase)
                ? "src"
                : "href";
            var attributePattern = "(?is)(?:^|\\s)" + attributeName + "\\s*=\\s*(?:\"(?<double>[^\"]*)\"|'(?<single>[^']*)')";
            var attributeMatch = Regex.Match(tagMatch.Value, attributePattern);

            if (!attributeMatch.Success)
            {
                continue;
            }

            var url = attributeMatch.Groups["double"].Success
                ? attributeMatch.Groups["double"].Value
                : attributeMatch.Groups["single"].Value;

            if (string.IsNullOrWhiteSpace(url) ||
                url.StartsWith("//", StringComparison.Ordinal) ||
                Regex.IsMatch(url, @"^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.CultureInvariant))
            {
                continue;
            }

            urls.Add(url);
        }

        return urls;
    }
}
