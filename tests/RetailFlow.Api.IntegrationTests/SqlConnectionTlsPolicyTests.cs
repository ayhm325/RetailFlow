using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class SqlConnectionTlsPolicyTests
{
    private const string SecretServer = "sql-secret-host.internal,1433";
    private const string SecretUser = "retailflow_secret_user";
    private const string SecretPassword = "SuperSecretSqlPassword!9876";

    [Theory]
    [InlineData("Encrypt=False")]
    [InlineData("Encrypt=false")]
    [InlineData("Encrypt=No")]
    [InlineData("Encrypt=Optional")]
    [InlineData("Encrypt=optional")]
    [InlineData("TrustServerCertificate=True")]
    [InlineData("Encrypt=True;TrustServerCertificate=True")]
    [InlineData("Encrypt=Mandatory;TrustServerCertificate=True")]
    [InlineData("Encrypt=Yes;TrustServerCertificate=True")]
    public void ResolveRuntime_OutsideDevelopment_RejectsInsecureTlsSettings(string tlsClause)
    {
        var connStr = $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};{tlsClause};";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = connStr
            })
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ConnectionStringResolver.ResolveRuntime(config, isDevelopment: false));

        AssertNoSecretLeakage(ex.Message);
    }

    [Theory]
    [InlineData("not a valid == connection; string")]
    [InlineData("Server=sql-secret-host.internal;Encrypt=NotAMode;Password=SuperSecretSqlPassword!9876")]
    [InlineData("Server=sql-secret-host.internal;TrustServerCertificate=NotABool;Password=SuperSecretSqlPassword!9876")]
    public void ResolveRuntime_OutsideDevelopment_RejectsMalformedConnectionStringWithoutLeakingSecrets(string malformed)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RETAILFLOW_CONNECTION"] = malformed
            })
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ConnectionStringResolver.ResolveRuntime(config, isDevelopment: false));

        AssertNoSecretLeakage(ex.Message);
    }

    [Theory]
    [InlineData("Encrypt=True;TrustServerCertificate=False")]
    [InlineData("Encrypt=Mandatory;TrustServerCertificate=False")]
    [InlineData("Encrypt=Yes;TrustServerCertificate=False")]
    [InlineData("Encrypt=Strict")]
    [InlineData("Encrypt=Strict;TrustServerCertificate=False")]
    [InlineData("Encrypt=Strict;TrustServerCertificate=True")]
    [InlineData("")]
    public void ResolveRuntime_OutsideDevelopment_AcceptsSecureTlsSettingsAndDefaults(string tlsClause)
    {
        var connStr = string.IsNullOrEmpty(tlsClause)
            ? $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};"
            : $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};{tlsClause};";

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = connStr
            })
            .Build();

        var resolved = ConnectionStringResolver.ResolveRuntime(config, isDevelopment: false);
        Assert.Equal(connStr, resolved);
    }

    [Fact]
    public void ResolveRuntime_OutsideDevelopment_RejectsInsecureOverrideAcrossConfigurationPrecedence()
    {
        var secure = $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};Encrypt=True;TrustServerCertificate=False;";
        var insecure = $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};Encrypt=True;TrustServerCertificate=True;";

        // RETAILFLOW_CONNECTION overrides ConnectionStrings:RetailFlow
        var primaryOverridesConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = secure,
                ["RETAILFLOW_CONNECTION"] = insecure
            })
            .Build();

        var ex1 = Assert.Throws<InvalidOperationException>(() =>
            ConnectionStringResolver.ResolveRuntime(primaryOverridesConfig, isDevelopment: false));
        AssertNoSecretLeakage(ex1.Message);

        // Later provider overrides earlier secure provider
        var laterProviderOverrides = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = secure
            })
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};Encrypt=False;"
            })
            .Build();

        var ex2 = Assert.Throws<InvalidOperationException>(() =>
            ConnectionStringResolver.ResolveRuntime(laterProviderOverrides, isDevelopment: false));
        AssertNoSecretLeakage(ex2.Message);
    }

    [Theory]
    [InlineData("Encrypt=False")]
    [InlineData("Encrypt=Optional")]
    [InlineData("TrustServerCertificate=True")]
    public void ResolveRuntime_InDevelopment_PreservesLocalCompatibility(string tlsClause)
    {
        var connStr = $"Server=localhost;Database=RetailFlowProduct;Trusted_Connection=True;{tlsClause};";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = connStr
            })
            .Build();

        var resolved = ConnectionStringResolver.ResolveRuntime(config, isDevelopment: true);
        Assert.Equal(connStr, resolved);
    }

    [Theory]
    [InlineData("Encrypt=False")]
    [InlineData("Encrypt=No")]
    [InlineData("Encrypt=Optional")]
    [InlineData("Encrypt=True;TrustServerCertificate=True")]
    [InlineData("TrustServerCertificate=True")]
    public void ProductionHost_ValidateOnStart_RejectsInsecureSqlConnectionBeforeStartup(string tlsClause)
    {
        var insecureConn = $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};{tlsClause};";
        using var factory = CreateNonDevelopmentFactory(Environments.Production, insecureConn);

        var ex = Assert.Throws<OptionsValidationException>(() =>
        {
            using var _ = factory.CreateClient();
        });

        AssertNoSecretLeakage(ex.Message);
    }

    [Fact]
    public void ProductionHost_ValidateOnStart_RejectsMalformedSqlConnectionBeforeStartup()
    {
        using var factory = CreateNonDevelopmentFactory(
            Environments.Production,
            $"Server={SecretServer};Password={SecretPassword};Encrypt=InvalidMode;");

        var ex = Assert.Throws<OptionsValidationException>(() =>
        {
            using var _ = factory.CreateClient();
        });

        AssertNoSecretLeakage(ex.Message);
    }

    [Fact]
    public void StagingHost_ValidateOnStart_RejectsInsecureSqlConnectionBeforeStartup()
    {
        var insecureConn = $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};Encrypt=True;TrustServerCertificate=True;";
        using var factory = CreateNonDevelopmentFactory(Environments.Staging, insecureConn);

        var ex = Assert.Throws<OptionsValidationException>(() =>
        {
            using var _ = factory.CreateClient();
        });

        AssertNoSecretLeakage(ex.Message);
    }

    [Theory]
    [InlineData("Encrypt=True;TrustServerCertificate=False")]
    [InlineData("Encrypt=Strict")]
    public void ProductionHost_ValidateOnStart_AcceptsSecureSqlConnection(string tlsClause)
    {
        var secureConn = $"Server={SecretServer};Database=RetailFlowProduct;User Id={SecretUser};Password={SecretPassword};Connect Timeout=1;{tlsClause};";
        using var factory = CreateNonDevelopmentFactory(Environments.Production, secureConn);

        // ValidateOnStart runs during host startup; no OptionsValidationException should be thrown.
        using var client = factory.CreateClient();
        Assert.NotNull(client);
    }

    private static WebApplicationFactory<Program> CreateNonDevelopmentFactory(
        string environmentName,
        string connectionString)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(environmentName);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = connectionString,
                        ["ConnectionStrings:RetailFlow"] = connectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformSecurity:RequireAdminMfa"] = "true",
                        ["PlatformSecurity:RequireMerchantMfa"] = "true"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
            });
    }

    private static void AssertNoSecretLeakage(string message)
    {
        Assert.DoesNotContain(SecretServer, message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SecretUser, message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SecretPassword, message, StringComparison.Ordinal);
        Assert.DoesNotContain("Server=", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password=", message, StringComparison.OrdinalIgnoreCase);
    }
}
