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
    public async Task OpenApiDocument_ContainsCoreApiRouteInventory_InDevelopment()
    {
        using var client = _fixture.CreateHttpsClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.TryGetProperty("paths", out var paths));

        var expectedPaths = new[]
        {
            "/api/stores/{slug}/auth/login",
            "/api/stores/{slug}/auth/register",
            "/api/stores/{slug}/auth/logout",
            "/api/platform/auth/login",
            "/api/stores/{slug}/cart",
            "/api/stores/{slug}/checkout",
            "/api/stores/{slug}/merchant/orders",
            "/api/platform/stores"
        };

        foreach (var path in expectedPaths)
        {
            Assert.True(paths.TryGetProperty(path, out _), $"Expected OpenAPI path '{path}' to be present.");
        }
    }
}
