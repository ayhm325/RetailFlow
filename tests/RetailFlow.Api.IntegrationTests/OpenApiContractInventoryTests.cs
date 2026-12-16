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
    }
}
