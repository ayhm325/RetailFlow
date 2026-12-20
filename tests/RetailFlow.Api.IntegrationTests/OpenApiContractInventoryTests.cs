using System.Net;
using System.Text.Json;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Verifies OpenAPI contract availability and critical route inventory (R-13).
/// </summary>
public sealed class OpenApiContractInventoryTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public OpenApiContractInventoryTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task OpenApiDocument_ContainsCoreApiRouteInventory_AndExpectedHttpMethods_InDevelopment()
    {
        using var client = _fixture.CreateHttpsClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.TryGetProperty("paths", out var paths));

        var expectedOperations = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["/api/stores/{slug}/auth/login"] = ["post"],
            ["/api/stores/{slug}/auth/register"] = ["post"],
            ["/api/stores/{slug}/auth/confirm-email"] = ["post"],
            ["/api/stores/{slug}/auth/resend-confirmation"] = ["post"],
            ["/api/stores/{slug}/auth/logout"] = ["post"],
            ["/api/stores/{slug}/auth/me"] = ["get"],
            ["/api/stores/{slug}/auth/mfa/enroll/setup"] = ["post"],
            ["/api/stores/{slug}/auth/mfa/verify"] = ["post"],
            ["/api/platform/auth/login"] = ["post"],
            ["/api/webhooks/email/brevo"] = ["post"],
            ["/api/stores/{slug}/catalog/products"] = ["get"],
            ["/api/stores/{slug}/cart"] = ["get"],
            ["/api/stores/{slug}/checkout"] = ["post"],
            ["/api/stores/{slug}/checkout/resolve"] = ["post"],
            ["/api/stores/{slug}/merchant/orders"] = ["get"],
            ["/api/stores/{slug}/merchant/products"] = ["get", "post"],
            ["/api/platform/stores"] = ["get", "post"]
        };

        foreach (var (path, methods) in expectedOperations)
        {
            Assert.True(paths.TryGetProperty(path, out var pathItem), $"Expected OpenAPI path '{path}' to be present.");
            foreach (var method in methods)
            {
                Assert.True(
                    pathItem.TryGetProperty(method, out _),
                    $"Expected HTTP method '{method.ToUpperInvariant()}' on OpenAPI path '{path}'.");
            }
        }

        // Verify POST /api/stores/{slug}/checkout/resolve exposes a typed 200 OK JSON schema (AC-25)
        var resolvePost = paths.GetProperty("/api/stores/{slug}/checkout/resolve").GetProperty("post");
        var resolve200 = resolvePost.GetProperty("responses").GetProperty("200");
        var resolveSchema = resolve200.GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.True(
            resolveSchema.TryGetProperty("$ref", out var refProp) ||
            resolveSchema.TryGetProperty("properties", out _),
            "Expected POST /api/stores/{slug}/checkout/resolve 200 response schema to be typed.");
        if (resolveSchema.TryGetProperty("$ref", out refProp))
        {
            Assert.Contains("CheckoutResolutionResult", refProp.GetString(), StringComparison.Ordinal);
            var schemaName = refProp.GetString()!.Split('/').Last();
            var componentSchema = doc.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schemaName);
            var props = componentSchema.GetProperty("properties");
            Assert.True(props.TryGetProperty("status", out _));
            Assert.True(props.TryGetProperty("order", out _));
            Assert.True(props.TryGetProperty("detail", out _));
        }
        else
        {
            var props = resolveSchema.GetProperty("properties");
            Assert.True(props.TryGetProperty("status", out _));
            Assert.True(props.TryGetProperty("order", out _));
            Assert.True(props.TryGetProperty("detail", out _));
        }
    }
}
