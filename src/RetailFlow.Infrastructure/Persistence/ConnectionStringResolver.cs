using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace RetailFlow.Infrastructure.Persistence;

internal static class ConnectionStringResolver
{
    internal const string DefaultLocalConnectionString =
        "Server=.;Database=RetailFlowProduct;" +
        "Trusted_Connection=True;Encrypt=True;" +
        "TrustServerCertificate=True";

    internal static string ResolveRuntime(
        IConfiguration configuration,
        bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // Read RETAILFLOW_CONNECTION through IConfiguration so test/host configuration
        // overrides take precedence over process-level environment variables.
        var primaryConnection = configuration["RETAILFLOW_CONNECTION"];
        var configConnection = configuration.GetConnectionString("RetailFlow");

        var resolved = !string.IsNullOrWhiteSpace(primaryConnection)
            ? primaryConnection
            : !string.IsNullOrWhiteSpace(configConnection)
                ? configConnection
                : null;

        if (resolved is null)
        {
            if (isDevelopment)
            {
                return DefaultLocalConnectionString;
            }

            throw new InvalidOperationException(
                "RetailFlow database connection string is not configured. " +
                "Set RETAILFLOW_CONNECTION or ConnectionStrings:RetailFlow.");
        }

        if (!isDevelopment)
        {
            ValidateNonDevelopmentTlsPolicy(resolved);
        }

        return resolved;
    }

    private static void ValidateNonDevelopmentTlsPolicy(string connectionString)
    {
        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            // Do not include inner exception details so connection string secrets cannot leak.
            throw new InvalidOperationException(
                "RetailFlow database connection string is malformed.");
        }

        if (builder.Encrypt == SqlConnectionEncryptOption.Optional)
        {
            throw new InvalidOperationException(
                "RetailFlow database connection string must enforce TLS encryption outside Development (Encrypt=Mandatory, Encrypt=True, or Encrypt=Strict).");
        }

        // In Microsoft.Data.SqlClient >= 5.0, Encrypt=Strict uses TDS 8.0 and always validates
        // the server certificate regardless of TrustServerCertificate; Mandatory requires TrustServerCertificate=False.
        if (builder.Encrypt != SqlConnectionEncryptOption.Strict && builder.TrustServerCertificate)
        {
            throw new InvalidOperationException(
                "RetailFlow database connection string must not set TrustServerCertificate=True outside Development when using Mandatory encryption.");
        }
    }

    internal static string ResolveDesignTime()
    {
        var envConnection = Environment.GetEnvironmentVariable("RETAILFLOW_CONNECTION");
        if (!string.IsNullOrWhiteSpace(envConnection))
        {
            return envConnection;
        }

        var aspNetEnvConnection = Environment.GetEnvironmentVariable("ConnectionStrings__RetailFlow");
        if (!string.IsNullOrWhiteSpace(aspNetEnvConnection))
        {
            return aspNetEnvConnection;
        }

        return DefaultLocalConnectionString;
    }
}
