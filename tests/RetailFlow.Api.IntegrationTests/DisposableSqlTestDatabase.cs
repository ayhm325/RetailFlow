using System.Text.RegularExpressions;

using Microsoft.Data.SqlClient;

namespace RetailFlow.Api.IntegrationTests;

internal sealed partial class DisposableSqlTestDatabase : IAsyncDisposable
{
    public const string ConnectionEnvVar = "RETAILFLOW_TEST_SQLSERVER_CONNECTION";
    public const string ExpectedDataSourceEnvVar = "RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE";

    private static readonly Regex AllowedDatabaseNameRegex = MyDatabaseNameRegex();

    private readonly string _masterConnectionString;
    private readonly string _databaseName;
    private readonly Func<string, string, CancellationToken, Task>? _dropExecutor;
    private bool _ownsDatabase;

    private DisposableSqlTestDatabase(
        string masterConnectionString,
        string databaseName,
        string targetConnectionString,
        bool ownsDatabase,
        Func<string, string, CancellationToken, Task>? dropExecutor = null)
    {
        _masterConnectionString = masterConnectionString;
        _databaseName = databaseName;
        TargetConnectionString = targetConnectionString;
        _ownsDatabase = ownsDatabase;
        _dropExecutor = dropExecutor;
    }

    public string DatabaseName => _databaseName;
    public string TargetConnectionString { get; }
    public bool OwnsDatabase => _ownsDatabase;

    [GeneratedRegex("^RetailFlowTest_[0-9a-f]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex MyDatabaseNameRegex();

    internal static SqlConnectionStringBuilder ValidateAndBuildMasterConnection(
        string? rawConnectionString,
        string? expectedDataSource)
    {
        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            throw new InvalidOperationException(
                $"Missing required '{ConnectionEnvVar}' environment variable for disposable SQL integration tests. " +
                "General runtime connection fallbacks (including RetailFlowProduct) are forbidden.");
        }

        if (string.IsNullOrWhiteSpace(expectedDataSource))
        {
            throw new InvalidOperationException(
                $"Missing required '{ExpectedDataSourceEnvVar}' environment variable for disposable SQL integration tests.");
        }

        var builder = new SqlConnectionStringBuilder(rawConnectionString);

        if (!string.IsNullOrWhiteSpace(builder.AttachDBFilename))
        {
            throw new InvalidOperationException(
                $"Disallowed AttachDBFilename option in '{ConnectionEnvVar}'.");
        }

        if (builder.UserInstance)
        {
            throw new InvalidOperationException(
                $"Disallowed UserInstance=true option in '{ConnectionEnvVar}'.");
        }

        if (!string.IsNullOrWhiteSpace(builder.FailoverPartner))
        {
            throw new InvalidOperationException(
                $"Disallowed FailoverPartner option in '{ConnectionEnvVar}'.");
        }

        if (!string.Equals(builder.InitialCatalog, "master", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{ConnectionEnvVar}' must target InitialCatalog='master' (actual: '{builder.InitialCatalog}').");
        }

        var actualDataSource = builder.DataSource?.Trim() ?? string.Empty;
        var expected = expectedDataSource.Trim();
        if (!string.Equals(actualDataSource, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"DataSource mismatch: '{ConnectionEnvVar}' specifies '{actualDataSource}', " +
                $"but '{ExpectedDataSourceEnvVar}' requires '{expected}'.");
        }

        // Disable ambient TransactionScope auto-enlistment so CREATE/DROP DATABASE run in autocommit mode.
        builder.Enlist = false;
        return builder;
    }

    internal static string ValidateDatabaseName(string databaseName)
    {
        if (string.IsNullOrWhiteSpace(databaseName) || !AllowedDatabaseNameRegex.IsMatch(databaseName))
        {
            throw new ArgumentException(
                $"Database name '{databaseName}' does not match required pattern '^RetailFlowTest_[0-9a-f]{{32}}$'.",
                nameof(databaseName));
        }

        return databaseName;
    }

    internal static DisposableSqlTestDatabase CreateUnownedForTest(string masterConnectionString, string databaseName)
    {
        var validated = ValidateDatabaseName(databaseName);
        return new DisposableSqlTestDatabase(masterConnectionString, validated, masterConnectionString, ownsDatabase: false);
    }

    internal static DisposableSqlTestDatabase CreateOwnedForTest(
        string masterConnectionString,
        string databaseName,
        Func<string, string, CancellationToken, Task> dropExecutor)
    {
        var validated = ValidateDatabaseName(databaseName);
        return new DisposableSqlTestDatabase(masterConnectionString, validated, masterConnectionString, ownsDatabase: true, dropExecutor);
    }

    internal static DisposableSqlTestDatabase CreateOwnedFromExisting(
        string masterConnectionString,
        string databaseName,
        string targetConnectionString)
    {
        var validated = ValidateDatabaseName(databaseName);
        return new DisposableSqlTestDatabase(
            masterConnectionString,
            validated,
            targetConnectionString,
            ownsDatabase: true);
    }

    public static Task<DisposableSqlTestDatabase> CreateAsync(CancellationToken cancellationToken = default) =>
        CreateAsync(null, null, null, null, null, cancellationToken);

    internal static async Task<DisposableSqlTestDatabase> CreateAsync(
        string? rawConnectionOverride,
        string? expectedDataSourceOverride,
        Func<string, CancellationToken, Task>? openConnectionExecutor,
        Func<string, string, CancellationToken, Task>? executeCreateDatabaseExecutor,
        Func<string, string, CancellationToken, Task>? dropDatabaseExecutor,
        CancellationToken cancellationToken = default)
    {
        var rawConnection = rawConnectionOverride ?? Environment.GetEnvironmentVariable(ConnectionEnvVar);
        var expectedDataSource = expectedDataSourceOverride ?? Environment.GetEnvironmentVariable(ExpectedDataSourceEnvVar);

        var masterBuilder = ValidateAndBuildMasterConnection(rawConnection, expectedDataSource);
        var databaseName = ValidateDatabaseName($"RetailFlowTest_{Guid.NewGuid():N}");

        var targetBuilder = new SqlConnectionStringBuilder(masterBuilder.ConnectionString)
        {
            InitialCatalog = databaseName,
            Enlist = true
        };

        var quotedDbName = QuoteSqlIdentifier(databaseName);
        var createSql = $"CREATE DATABASE {quotedDbName};";

        await using var masterConn = openConnectionExecutor is null
            ? new SqlConnection(masterBuilder.ConnectionString)
            : null;

        try
        {
            if (openConnectionExecutor is not null)
            {
                await openConnectionExecutor(masterBuilder.ConnectionString, cancellationToken);
            }
            else
            {
                await masterConn!.OpenAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Failed to connect to SQL Server DataSource '{masterBuilder.DataSource}' before dispatching CREATE DATABASE for '{databaseName}'.",
                ex);
        }

        try
        {
            if (executeCreateDatabaseExecutor is not null)
            {
                await executeCreateDatabaseExecutor(masterBuilder.ConnectionString, createSql, cancellationToken);
            }
            else
            {
                await using var cmd = masterConn!.CreateCommand();
                cmd.CommandText = createSql;
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }
        }
        catch (SqlException sqlEx) when (IsConfirmedSqlServerRejection(sqlEx))
        {
            throw new InvalidOperationException(
                $"SQL Server rejected CREATE DATABASE for '{databaseName}' on DataSource '{masterBuilder.DataSource}' (SqlError {sqlEx.Number}).",
                sqlEx);
        }
        catch (Exception ex)
        {
            // Ownership is NOT proven when CREATE DATABASE fails ambiguously; never attempt DROP by prefix.
            throw new InvalidOperationException(
                $"Possible Orphan Database: CREATE DATABASE outcome is ambiguous for '{databaseName}' " +
                $"on DataSource '{masterBuilder.DataSource}'. Automatic DROP was skipped because ownership was not established.",
                ex);
        }

        return new DisposableSqlTestDatabase(
            masterBuilder.ConnectionString,
            databaseName,
            targetBuilder.ConnectionString,
            ownsDatabase: true,
            dropDatabaseExecutor);
    }

    private static bool IsConfirmedSqlServerRejection(SqlException sqlEx)
    {
        if (ContainsTransportOrCommunicationException(sqlEx.InnerException) ||
            sqlEx.Errors.Count == 0 ||
            sqlEx.State == 0 ||
            string.IsNullOrWhiteSpace(sqlEx.Server) ||
            GetExpectedSqlRejectionSeverity(sqlEx.Number) is not byte expectedTopSeverity ||
            sqlEx.Class != expectedTopSeverity)
        {
            return false;
        }

        foreach (SqlError error in sqlEx.Errors)
        {
            if (error.State == 0 ||
                string.IsNullOrWhiteSpace(error.Server) ||
                GetExpectedSqlRejectionSeverity(error.Number) is not byte expectedSeverity ||
                error.Class != expectedSeverity)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ContainsTransportOrCommunicationException(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is System.ComponentModel.Win32Exception or
                TimeoutException or
                IOException or
                System.Net.Sockets.SocketException or
                OperationCanceledException)
            {
                return true;
            }

            if (ex is AggregateException agg)
            {
                foreach (var inner in agg.InnerExceptions)
                {
                    if (ContainsTransportOrCommunicationException(inner))
                    {
                        return true;
                    }
                }
            }

            ex = ex.InnerException;
        }

        return false;
    }

    /// <summary>
    /// Fail-closed mapping from deterministic SQL Server CREATE DATABASE rejection error numbers
    /// to their SQL Server severity (SqlError.Class).
    /// Combined with State > 0 and non-empty Server, this distinguishes genuine SQL Server
    /// engine rejections from Win32/LocalDB communication errors that collide on numbers
    /// such as 102 (ERROR_SEM_IS_SET) or 156 (ERROR_SIGNAL_REFUSED) with State == 0.
    /// Generic permission code 15247 and file-level errors (5123, 5133) are excluded and default to ambiguous.
    /// Error 262 severity 14 is verified against live SQL Server 2025 (17.0.4025.3) runtime execution.
    /// </summary>
    private static byte? GetExpectedSqlRejectionSeverity(int errorNumber) => errorNumber switch
    {
        102 => 15,   // Incorrect syntax near '...' (parse-time rejection, severity 15)
        156 => 15,   // Incorrect syntax near the keyword '...' (parse-time rejection, severity 15)
        262 => 14,   // CREATE DATABASE permission denied in database 'master' (runtime-verified Class=14, State=1)
        1801 => 16,  // Database '...' already exists (severity 16)
        _ => null
    };

    public async ValueTask DisposeAsync()
    {
        if (!_ownsDatabase)
        {
            return;
        }

        var quotedDbName = QuoteSqlIdentifier(_databaseName);
        var escapedLiteral = _databaseName.Replace("'", "''", StringComparison.Ordinal);
        var dropSql = $"""
            IF DB_ID(N'{escapedLiteral}') IS NOT NULL
            BEGIN
                ALTER DATABASE {quotedDbName} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE {quotedDbName};
            END
            """;

        if (_dropExecutor is not null)
        {
            await _dropExecutor(_masterConnectionString, dropSql, CancellationToken.None);
        }
        else
        {
            await using var targetConn = new SqlConnection(TargetConnectionString);
            SqlConnection.ClearPool(targetConn);

            await using var masterConn = new SqlConnection(_masterConnectionString);
            await masterConn.OpenAsync();

            await using var cmd = masterConn.CreateCommand();
            cmd.CommandText = dropSql;
            await cmd.ExecuteNonQueryAsync();
        }

        // Only clear ownership after DROP DATABASE completes successfully.
        _ownsDatabase = false;
    }

    internal static string QuoteSqlIdentifier(string identifier) =>
        $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
}
