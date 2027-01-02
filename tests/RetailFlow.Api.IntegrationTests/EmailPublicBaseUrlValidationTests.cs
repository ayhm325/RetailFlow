using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RetailFlow.Infrastructure;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class EmailPublicBaseUrlValidationTests
{
    private static Dictionary<string, string?> CreateBaseValues()
    {
        return new Dictionary<string, string?>
        {
            ["ConnectionStrings:RetailFlow"] = "Server=sqlserver,1433;Database=RetailFlowProduct;User Id=retailflow_app;Password=TestPass123!;Encrypt=True;TrustServerCertificate=False",
            ["EmailCooldown:FingerprintKeyBase64"] = Convert.ToBase64String(new byte[64]),
            ["Email:Provider"] = "Brevo",
            ["Email:BrevoApiKey"] = "xkeysib-test-key",
            ["Email:FromAddress"] = "noreply@example.com",
            ["Email:PublicBaseUrl"] = "https://storefront.example.com",
            ["Email:PlatformPortalBaseUrl"] = "https://platform.example.com",
            ["Email:CompanyPortalBaseUrl"] = "https://company.example.com",
            ["Email:MerchantPortalBaseUrl"] = "https://merchant.example.com",
            ["Email:StorefrontPortalBaseUrl"] = "https://storefront.example.com"
        };
    }

    private static EmailSettings ResolveProductionEmailSettings(Action<Dictionary<string, string?>>? configure = null)
    {
        var values = CreateBaseValues();
        configure?.Invoke(values);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var services = new ServiceCollection();
        services.AddRetailFlowInfrastructure(configuration, isDevelopment: false);

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<EmailSettings>>().Value;
    }

    [Fact]
    public void ProductionEmailSettings_WithFourDistinctHttpsPortalOrigins_Succeeds()
    {
        var settings = ResolveProductionEmailSettings();
        Assert.Equal("https://platform.example.com", settings.PlatformPortalBaseUrl);
        Assert.Equal("https://company.example.com", settings.CompanyPortalBaseUrl);
        Assert.Equal("https://merchant.example.com", settings.MerchantPortalBaseUrl);
        Assert.Equal("https://storefront.example.com", settings.StorefrontPortalBaseUrl);
    }

    [Theory]
    [InlineData("Email:PlatformPortalBaseUrl")]
    [InlineData("Email:CompanyPortalBaseUrl")]
    [InlineData("Email:MerchantPortalBaseUrl")]
    [InlineData("Email:StorefrontPortalBaseUrl")]
    public void ProductionEmailSettings_WithMissingPortalOrigin_Fails(string key)
    {
        var ex = Assert.Throws<OptionsValidationException>(
            () => ResolveProductionEmailSettings(values => values[key] = ""));
        Assert.Contains(key, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Email:PlatformPortalBaseUrl")]
    [InlineData("Email:CompanyPortalBaseUrl")]
    [InlineData("Email:MerchantPortalBaseUrl")]
    [InlineData("Email:StorefrontPortalBaseUrl")]
    public void ProductionEmailSettings_WithHttpPortalOrigin_Fails(string key)
    {
        var ex = Assert.Throws<OptionsValidationException>(
            () => ResolveProductionEmailSettings(values => values[key] = "http://portal.example.com"));
        Assert.Contains("HTTPS", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProductionEmailSettings_WithPortalPath_Fails()
    {
        var ex = Assert.Throws<OptionsValidationException>(
            () => ResolveProductionEmailSettings(values => values["Email:MerchantPortalBaseUrl"] = "https://merchant.example.com/sign-in"));
        Assert.Contains("origin", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LegacyPublicBaseUrl_WhenPresent_MustStillUseHttpsOutsideDevelopment()
    {
        var ex = Assert.Throws<OptionsValidationException>(
            () => ResolveProductionEmailSettings(values => values["Email:PublicBaseUrl"] = "http://storefront.example.com"));
        Assert.Contains("HTTPS", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
