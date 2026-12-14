using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RetailFlow.E2E.Seeder;

internal static partial class E2EDatabaseGuard
{
    private static readonly HashSet<string> LoopbackDataSources = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "127.0.0.1",
        ".",
        "(local)",
        @"(localdb)\MSSQLLocalDB"
    };

    private static readonly HashSet<string> ForbiddenDatabases = new(StringComparer.OrdinalIgnoreCase)
    {
        "master",
        "model",
        "msdb",
        "tempdb",
        "RetailFlowProduct",
        "RetailFlow",
        "RetailFlowProd"
    };

    [GeneratedRegex(@"^(?:RetailFlowE2E(?:_[A-Za-z0-9_-]+)?|RetailFlowTest_[0-9a-f]{32})$", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedDatabaseNameRegex();

    public static string ValidateConnectionString(string? rawConnectionString)
    {
        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            throw new InvalidOperationException(
                "Missing required E2E SQL Server connection string (RETAILFLOW_E2E_SQL_CONNECTION).");
        }

        var builder = new SqlConnectionStringBuilder(rawConnectionString);

        if (!string.IsNullOrWhiteSpace(builder.AttachDBFilename))
        {
            throw new InvalidOperationException("AttachDBFilename is disallowed in E2E SQL connections.");
        }

        if (builder.UserInstance)
        {
            throw new InvalidOperationException("UserInstance=true is disallowed in E2E SQL connections.");
        }

        if (!string.IsNullOrWhiteSpace(builder.FailoverPartner))
        {
            throw new InvalidOperationException("FailoverPartner is disallowed in E2E SQL connections.");
        }

        var dataSource = (builder.DataSource ?? string.Empty).Trim();
        var hostPart = dataSource.Split(',')[0].Trim();
        if (!LoopbackDataSources.Contains(dataSource) && !LoopbackDataSources.Contains(hostPart))
        {
            throw new InvalidOperationException(
                $"Refusing to seed non-loopback SQL Server DataSource '{dataSource}'.");
        }

        var database = (builder.InitialCatalog ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(database) ||
            ForbiddenDatabases.Contains(database) ||
            !AllowedDatabaseNameRegex().IsMatch(database))
        {
            throw new InvalidOperationException(
                $"Refusing to seed non-isolated database '{database}'. Expected 'RetailFlowE2E' or 'RetailFlowTest_<32-hex>'.");
        }

        return builder.ConnectionString;
    }
}
