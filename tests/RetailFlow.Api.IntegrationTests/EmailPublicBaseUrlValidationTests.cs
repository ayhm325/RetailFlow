using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RetailFlow.Infrastructure;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class EmailPublicBaseUrlValidationTests
{
    private static EmailSettings ResolveProductionEmailSettings(string? publicBaseUrl)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:RetailFlow"] = "Server=sqlserver,1433;Database=RetailFlowProduct;User Id=retailflow_app;Password=TestPass123!;Encrypt=True;TrustServerCertificate=False",
            ["EmailCooldown:FingerprintKeyBase64"] = Convert.ToBase64String(new byte[64]),
            ["Email:Provider"] = "Brevo",
            ["Email:BrevoApiKey"] = "xkeysib-test-key",
            ["Email:FromAddress"] = "noreply@example.com",
            ["Email:PublicBaseUrl"] = publicBaseUrl
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var services = new ServiceCollection();
        services.AddRetailFlowInfrastructure(configuration, isDevelopment: false);

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<EmailSettings>>().Value;
    }

    [Fact]
    public void ProductionEmailSettings_WithValidHttpsPublicBaseUrl_Succeeds()
    {
        var settings = ResolveProductionEmailSettings("https://shop.example.com");
        Assert.Equal("https://shop.example.com", settings.PublicBaseUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ProductionEmailSettings_WithMissingPublicBaseUrl_Fails(string? publicBaseUrl)
    {
        var ex = Assert.Throws<OptionsValidationException>(() => ResolveProductionEmailSettings(publicBaseUrl));
        Assert.Contains("HTTPS", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProductionEmailSettings_WithHttpPublicBaseUrl_Fails()
    {
        var ex = Assert.Throws<OptionsValidationException>(() => ResolveProductionEmailSettings("http://shop.example.com"));
        Assert.Contains("HTTPS", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
