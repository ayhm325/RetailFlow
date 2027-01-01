using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests.Helpers;

/// <summary>
/// Process-scoped migrated SQL Server template database helper.
/// Migrates a single disposable template DB once per test runner process, backs it up
/// to the SQL Server default backup directory, and restores isolated disposable databases
/// via RESTORE DATABASE ... WITH MOVE so non-migration tests skip repeating all EF Core migrations.
/// Falls back transparently to DisposableSqlTestDatabase.CreateAsync() if disabled or unavailable.
/// </summary>
internal static class MigratedSqlTestDatabaseTemplate
{
    public const string DisableEnvVar = "RETAILFLOW_TEST_DISABLE_TEMPLATE_DB";

    private static readonly SemaphoreSlim InitLock = new(1, 1);
    private static TemplateState? _state;
    private static bool _unavailable;
    private static bool _cleanupRegistered;

    internal sealed record TemplateState(
        string MasterConnectionString,
        string TemplateDatabaseName,
        string TemplateConnectionString,
        string BackupPath,
        string DataDirectory,
        string LogDirectory,
        string LogicalDataName,
        string LogicalLogName);

    internal static bool IsDisabledByEnvironment(string? envValue) =>
        string.Equals(envValue?.Trim(), "1", StringComparison.Ordinal) ||
        string.Equals(envValue?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    internal static string BuildBackupSql(string databaseName, string backupPath, bool withCompression)
    {
        var quotedDb = DisposableSqlTestDatabase.QuoteSqlIdentifier(databaseName);
        var escapedPath = EscapeSqlLiteral(backupPath);
        var compressionOption = withCompression ? ", COMPRESSION" : string.Empty;
        return $"BACKUP DATABASE {quotedDb} TO DISK = N'{escapedPath}' WITH COPY_ONLY, INIT, NOFORMAT{compressionOption};";
    }

    internal static string BuildRestoreSql(
        string targetDatabaseName,
        string backupPath,
        string logicalDataName,
        string targetDataFilePath,
        string logicalLogName,
        string targetLogFilePath)
    {
        var quotedDb = DisposableSqlTestDatabase.QuoteSqlIdentifier(targetDatabaseName);
        return $"""
            RESTORE DATABASE {quotedDb}
            FROM DISK = N'{EscapeSqlLiteral(backupPath)}'
            WITH MOVE N'{EscapeSqlLiteral(logicalDataName)}' TO N'{EscapeSqlLiteral(targetDataFilePath)}',
                 MOVE N'{EscapeSqlLiteral(logicalLogName)}' TO N'{EscapeSqlLiteral(targetLogFilePath)}',
                 REPLACE, RECOVERY;
            """;
    }

    internal static string CombineSqlServerPath(string directory, string fileName)
    {
        var trimmed = directory.TrimEnd('/', '\\');
        var separator = trimmed.Contains('\\') ? '\\' : '/';
        return $"{trimmed}{separator}{fileName}";
    }

    /// <summary>
    /// Creates an isolated disposable database restored from the migrated process-wide template.
    /// Safe drop-in replacement for DisposableSqlTestDatabase.CreateAsync() in non-migration tests
    /// (subsequent MigrateAsync() calls become fast no-ops on restored databases).
    /// </summary>
    public static async Task<DisposableSqlTestDatabase> CreateRestoredOrEmptyAsync(
        CancellationToken cancellationToken = default)
    {
        var (database, _) = await CreateMigratedDatabaseAsync(cancellationToken);
        return database;
    }

    /// <summary>
    /// Creates an isolated disposable database. When <c>isMigrated</c> is <c>true</c>,
    /// the database already contains all EF Core migrations at HEAD and callers may skip MigrateAsync().
    /// </summary>
    public static async Task<(DisposableSqlTestDatabase Database, bool IsMigrated)> CreateMigratedDatabaseAsync(
        CancellationToken cancellationToken = default)
    {
        if (IsDisabledByEnvironment(Environment.GetEnvironmentVariable(DisableEnvVar)))
        {
            return (await DisposableSqlTestDatabase.CreateAsync(cancellationToken), false);
        }

        var state = await EnsureTemplateAsync(cancellationToken);
        if (state is null)
        {
            return (await DisposableSqlTestDatabase.CreateAsync(cancellationToken), false);
        }

        var databaseName = DisposableSqlTestDatabase.ValidateDatabaseName($"RetailFlowTest_{Guid.NewGuid():N}");
        var dataFile = CombineSqlServerPath(state.DataDirectory, $"{databaseName}.mdf");
        var logFile = CombineSqlServerPath(state.LogDirectory, $"{databaseName}_log.ldf");
        var restoreSql = BuildRestoreSql(
            databaseName,
            state.BackupPath,
            state.LogicalDataName,
            dataFile,
            state.LogicalLogName,
            logFile);

        try
        {
            await using var masterConn = new SqlConnection(state.MasterConnectionString);
            await masterConn.OpenAsync(cancellationToken);
            await using var cmd = masterConn.CreateCommand();
            cmd.CommandTimeout = 120;
            cmd.CommandText = restoreSql;
            await cmd.ExecuteNonQueryAsync(cancellationToken);

            var targetBuilder = new SqlConnectionStringBuilder(state.MasterConnectionString)
            {
                InitialCatalog = databaseName,
                Enlist = true
            };

            return (
                DisposableSqlTestDatabase.CreateOwnedFromExisting(
                    state.MasterConnectionString,
                    databaseName,
                    targetBuilder.ConnectionString),
                true);
        }
        catch
        {
            // Clean up any partial restore best-effort before falling back.
            await TryDropDatabaseAsync(state.MasterConnectionString, databaseName);
            return (await DisposableSqlTestDatabase.CreateAsync(cancellationToken), false);
        }
    }

    private static async Task<TemplateState?> EnsureTemplateAsync(CancellationToken cancellationToken)
    {
        var current = Volatile.Read(ref _state);
        if (current is not null)
        {
            return current;
        }

        if (Volatile.Read(ref _unavailable))
        {
            return null;
        }

        await InitLock.WaitAsync(cancellationToken);
        try
        {
            if (_state is not null)
            {
                return _state;
            }

            if (_unavailable)
            {
                return null;
            }

            var rawConnection = Environment.GetEnvironmentVariable(DisposableSqlTestDatabase.ConnectionEnvVar);
            var expectedDataSource = Environment.GetEnvironmentVariable(DisposableSqlTestDatabase.ExpectedDataSourceEnvVar);
            var masterBuilder = DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(rawConnection, expectedDataSource);

            var templateDb = await DisposableSqlTestDatabase.CreateAsync(cancellationToken);
            try
            {
                var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                    .UseSqlServer(templateDb.TargetConnectionString)
                    .Options;
                await using (var db = new RetailFlowDbContext(options))
                {
                    await db.Database.MigrateAsync(cancellationToken);
                }

                string backupDir;
                string dataDir;
                string logDir;
                string logicalData;
                string logicalLog;

                await using (var masterConn = new SqlConnection(masterBuilder.ConnectionString))
                {
                    await masterConn.OpenAsync(cancellationToken);
                    (backupDir, dataDir, logDir) = await ReadServerDirectoriesAsync(masterConn, cancellationToken);
                }

                await using (var templateConn = new SqlConnection(templateDb.TargetConnectionString))
                {
                    await templateConn.OpenAsync(cancellationToken);
                    (logicalData, logicalLog) = await ReadLogicalFileNamesAsync(templateConn, cancellationToken);
                }

                var backupPath = CombineSqlServerPath(backupDir, $"{templateDb.DatabaseName}.bak");
                await using (var masterConn = new SqlConnection(masterBuilder.ConnectionString))
                {
                    await masterConn.OpenAsync(cancellationToken);
                    await BackupDatabaseAsync(masterConn, templateDb.DatabaseName, backupPath, cancellationToken);
                }

                var state = new TemplateState(
                    masterBuilder.ConnectionString,
                    templateDb.DatabaseName,
                    templateDb.TargetConnectionString,
                    backupPath,
                    dataDir,
                    logDir,
                    logicalData,
                    logicalLog);

                RegisterProcessExitCleanup();
                Volatile.Write(ref _state, state);
                return state;
            }
            catch
            {
                await TryDropDatabaseAsync(masterBuilder.ConnectionString, templateDb.DatabaseName);
                Volatile.Write(ref _unavailable, true);
                return null;
            }
        }
        finally
        {
            InitLock.Release();
        }
    }

    private static async Task<(string BackupDir, string DataDir, string LogDir)> ReadServerDirectoriesAsync(
        SqlConnection masterConn,
        CancellationToken cancellationToken)
    {
        await using var cmd = masterConn.CreateCommand();
        cmd.CommandText = """
            SELECT
                CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000)),
                CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000)),
                CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(4000));
            """;

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("Failed to read SQL Server default directories.");
        }

        var backupDir = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
        var dataDir = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
        var logDir = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);

        if (string.IsNullOrWhiteSpace(dataDir) || string.IsNullOrWhiteSpace(logDir))
        {
            throw new InvalidOperationException("SQL Server returned empty default data/log directory path.");
        }

        // LocalDB returns NULL for InstanceDefaultBackupPath; fall back to InstanceDefaultDataPath.
        if (string.IsNullOrWhiteSpace(backupDir))
        {
            backupDir = dataDir;
        }

        return (backupDir, dataDir, logDir);
    }

    private static async Task<(string LogicalData, string LogicalLog)> ReadLogicalFileNamesAsync(
        SqlConnection targetConn,
        CancellationToken cancellationToken)
    {
        await using var cmd = targetConn.CreateCommand();
        cmd.CommandText = "SELECT type, name FROM sys.database_files WHERE type IN (0, 1);";

        string? dataName = null;
        string? logName = null;
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var fileType = reader.GetByte(0);
            var name = reader.GetString(1);
            if (fileType == 0 && dataName is null)
            {
                dataName = name;
            }
            else if (fileType == 1 && logName is null)
            {
                logName = name;
            }
        }

        if (string.IsNullOrWhiteSpace(dataName) || string.IsNullOrWhiteSpace(logName))
        {
            throw new InvalidOperationException("Could not resolve logical data/log file names for template database.");
        }

        return (dataName, logName);
    }

    private static async Task BackupDatabaseAsync(
        SqlConnection masterConn,
        string databaseName,
        string backupPath,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var cmd = masterConn.CreateCommand();
            cmd.CommandTimeout = 120;
            cmd.CommandText = BuildBackupSql(databaseName, backupPath, withCompression: true);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException ex) when (ex.Number == 1844)
        {
            // Express / LocalDB editions do not support backup compression.
            await using var cmd = masterConn.CreateCommand();
            cmd.CommandTimeout = 120;
            cmd.CommandText = BuildBackupSql(databaseName, backupPath, withCompression: false);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static void RegisterProcessExitCleanup()
    {
        if (_cleanupRegistered)
        {
            return;
        }

        _cleanupRegistered = true;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            var state = Volatile.Read(ref _state);
            if (state is null)
            {
                return;
            }

            try
            {
                TryDropDatabaseAsync(state.MasterConnectionString, state.TemplateDatabaseName)
                    .GetAwaiter()
                    .GetResult();
            }
            catch
            {
                // Best-effort process-exit cleanup.
            }

            try
            {
                if (File.Exists(state.BackupPath))
                {
                    File.Delete(state.BackupPath);
                }
            }
            catch
            {
                // Best-effort cleanup; ignore when SQL Server runs inside a remote/ephemeral container.
            }
        };
    }

    private static async Task TryDropDatabaseAsync(string masterConnectionString, string databaseName)
    {
        try
        {
            var quotedDb = DisposableSqlTestDatabase.QuoteSqlIdentifier(databaseName);
            var escapedLiteral = EscapeSqlLiteral(databaseName);
            await using var masterConn = new SqlConnection(masterConnectionString);
            await masterConn.OpenAsync();
            await using var cmd = masterConn.CreateCommand();
            cmd.CommandTimeout = 60;
            cmd.CommandText = $"""
                IF DB_ID(N'{escapedLiteral}') IS NOT NULL
                BEGIN
                    ALTER DATABASE {quotedDb} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE {quotedDb};
                END
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private static string EscapeSqlLiteral(string value) =>
        value.Replace("'", "''", StringComparison.Ordinal);
}
