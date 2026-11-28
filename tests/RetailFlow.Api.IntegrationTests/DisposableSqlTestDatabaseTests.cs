using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class DisposableSqlTestDatabaseTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateAndBuildMasterConnection_MissingConnection_FailsFast(string? rawConnection)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(rawConnection, "localhost,1433"));

        Assert.Contains(DisposableSqlTestDatabase.ConnectionEnvVar, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateAndBuildMasterConnection_MissingExpectedDataSource_FailsFast(string? expectedDataSource)
    {
        const string conn = "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True";

        var ex = Assert.Throws<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(conn, expectedDataSource));

        Assert.Contains(DisposableSqlTestDatabase.ExpectedDataSourceEnvVar, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateAndBuildMasterConnection_DataSourceMismatch_FailsBeforeSqlAccess()
    {
        const string conn = "Server=.;Database=master;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True";

        var ex = Assert.Throws<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(conn, "localhost,1433"));

        Assert.Contains("DataSource", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("RetailFlowProduct")]
    [InlineData("tempdb")]
    [InlineData("")]
    public void ValidateAndBuildMasterConnection_NonMasterInitialCatalog_IsRejected(string catalog)
    {
        var conn = $"Server=localhost,1433;Database={catalog};User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True";

        var ex = Assert.Throws<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(conn, "localhost,1433"));

        Assert.Contains("master", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("AttachDBFilename=C:\\temp\\bad.mdf;")]
    [InlineData("User Instance=true;")]
    [InlineData("Failover Partner=other-server;")]
    public void ValidateAndBuildMasterConnection_DisallowedRoutingOrAttachOptions_AreRejected(string extraOption)
    {
        var conn = $"Server=localhost,1433;Database=master;{extraOption}User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True";

        Assert.Throws<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(conn, "localhost,1433"));
    }

    [Fact]
    public void ValidateAndBuildMasterConnection_SetsEnlistFalseForAutocommitDdl()
    {
        const string conn = "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True;Enlist=true";

        var builder = DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(conn, "localhost,1433");

        Assert.False(builder.Enlist);
    }

    [Theory]
    [InlineData("")]
    [InlineData("RetailFlowProduct")]
    [InlineData("RetailFlowTest_1234")]
    [InlineData("RetailFlowTest_GGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGG")]
    [InlineData("RetailFlowTest_0123456789abcdef0123456789abcdef;DROP TABLE Stores")]
    public void ValidateDatabaseName_InvalidIdentifier_IsRejected(string candidate)
    {
        Assert.Throws<ArgumentException>(() => DisposableSqlTestDatabase.ValidateDatabaseName(candidate));
    }

    [Fact]
    public async Task DisposeAsync_WhenDatabaseNotOwnedByFixture_DoesNotDropDatabase()
    {
        var unowned = DisposableSqlTestDatabase.CreateUnownedForTest(
            "Server=unreachable-host,1433;Database=master;Enlist=false",
            "RetailFlowTest_0123456789abcdef0123456789abcdef");

        Assert.False(unowned.OwnsDatabase);
        await unowned.DisposeAsync();
    }

    [Fact]
    public async Task CatalogSqlTestFixture_DirectAndHostedDbContexts_UseOwnedDisposableDatabase_AndCleanupDropsIt()
    {
        var fixture = new CatalogSqlTestFixture();
        string ownedDbName;
        try
        {
            await fixture.InitializeAsync();
            ownedDbName = fixture.DatabaseName;

            Assert.StartsWith("RetailFlowTest_", ownedDbName, StringComparison.Ordinal);
            Assert.NotEqual("RetailFlowProduct", ownedDbName);

            await using (var directDb = fixture.CreateDbContext())
            {
                await using var conn = directDb.Database.GetDbConnection();
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT DB_NAME();";
                var actualDirectDb = Convert.ToString(await cmd.ExecuteScalarAsync());
                Assert.Equal(ownedDbName, actualDirectDb);
            }

            await using (var scope = fixture.CreateAsyncScope())
            {
                var hostedDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                await using var conn = hostedDb.Database.GetDbConnection();
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT DB_NAME();";
                var actualHostedDb = Convert.ToString(await cmd.ExecuteScalarAsync());
                Assert.Equal(ownedDbName, actualHostedDb);
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }

        var masterBuilder = DisposableSqlTestDatabase.ValidateAndBuildMasterConnection(
            Environment.GetEnvironmentVariable(DisposableSqlTestDatabase.ConnectionEnvVar),
            Environment.GetEnvironmentVariable(DisposableSqlTestDatabase.ExpectedDataSourceEnvVar));
        await using var verifyConn = new SqlConnection(masterBuilder.ConnectionString);
        await verifyConn.OpenAsync();
        await using var verifyCmd = verifyConn.CreateCommand();
        verifyCmd.CommandText = "SELECT DB_ID(@DbName);";
        verifyCmd.Parameters.AddWithValue("@DbName", ownedDbName);
        var dbId = await verifyCmd.ExecuteScalarAsync();
        Assert.True(dbId is null or DBNull);
    }

    [Fact]
    public async Task ParallelFixtures_OwnDistinctDatabases_AndDisposingOneDoesNotDropOther()
    {
        await using var db1 = await DisposableSqlTestDatabase.CreateAsync();
        await using var db2 = await DisposableSqlTestDatabase.CreateAsync();

        Assert.NotEqual(db1.DatabaseName, db2.DatabaseName);
        Assert.True(db1.OwnsDatabase);
        Assert.True(db2.OwnsDatabase);

        await db1.DisposeAsync();
        Assert.False(db1.OwnsDatabase);
        Assert.True(db2.OwnsDatabase);

        await using var conn2 = new SqlConnection(db2.TargetConnectionString);
        await conn2.OpenAsync();
        await using var cmd = conn2.CreateCommand();
        cmd.CommandText = "SELECT DB_NAME();";
        Assert.Equal(db2.DatabaseName, Convert.ToString(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task DisposeAsync_WhenDropFails_PreservesOwnership_AndRetrySucceeds()
    {
        var attempts = 0;
        var db = DisposableSqlTestDatabase.CreateOwnedForTest(
            "Server=localhost,1433;Database=master;Enlist=false",
            "RetailFlowTest_0123456789abcdef0123456789abcdef",
            (_, _, _) =>
            {
                attempts++;
                if (attempts == 1)
                {
                    throw new IOException("Transient drop failure");
                }

                return Task.CompletedTask;
            });

        await Assert.ThrowsAsync<IOException>(async () => await db.DisposeAsync());
        Assert.True(db.OwnsDatabase);
        Assert.Equal("RetailFlowTest_0123456789abcdef0123456789abcdef", db.DatabaseName);

        await db.DisposeAsync();
        Assert.False(db.OwnsDatabase);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task CatalogSqlTestFixture_DisposeAsync_WhenFactoryDisposeFails_StillDropsOwnedDatabase_AndPreservesBothExceptions()
    {
        var dropCalled = false;
        var ownedDb = DisposableSqlTestDatabase.CreateOwnedForTest(
            "Server=localhost,1433;Database=master;Enlist=false",
            "RetailFlowTest_0123456789abcdef0123456789abcdef",
            (_, _, _) =>
            {
                dropCalled = true;
                throw new TimeoutException("Drop timed out");
            });

        var fixture = CatalogSqlTestFixture.CreateForCleanupTest(
            ownedDb,
            () => throw new InvalidOperationException("Factory disposal failed"));

        var agg = await Assert.ThrowsAsync<AggregateException>(() => fixture.DisposeAsync());
        Assert.True(dropCalled);
        Assert.NotNull(fixture.OwnedDatabaseForTest);
        Assert.True(fixture.OwnedDatabaseForTest!.OwnsDatabase);
        Assert.Contains(agg.InnerExceptions, e => e is InvalidOperationException);
        Assert.Contains(agg.InnerExceptions, e => e is TimeoutException);
    }

    [Fact]
    public async Task CreateAsync_WhenOpenFailsBeforeDispatch_ReportsConnectionFailure_NotPossibleOrphan_AndDoesNotDrop()
    {
        var dropCalled = false;
        var executeCalled = false;
        var innerError = new TimeoutException("Pre-login handshake timed out before CREATE DATABASE was sent.");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => throw innerError,
                (_, _, _) =>
                {
                    executeCalled = true;
                    return Task.CompletedTask;
                },
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(executeCalled);
        Assert.False(dropCalled);
        Assert.Same(innerError, ex.InnerException);
        Assert.DoesNotContain("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Contains("connect", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenSqlServerRejectsCreateDatabase_ReportsConfirmedRejection_NotPossibleOrphan_AndDoesNotDrop()
    {
        var dropCalled = false;
        var sqlRejection = CreateSqlException(
            errorNumber: 262,
            message: "CREATE DATABASE permission denied in database 'master'.",
            state: 1,
            errorClass: 14,
            server: "localhost,1433");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw sqlRejection,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(sqlRejection, ex.InnerException);
        Assert.DoesNotContain("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Contains("rejected", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("262", ex.Message, StringComparison.Ordinal);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenCreateDatabaseFailsAmbiguously_ReportsPossibleOrphanDatabaseWithExactName_AndDoesNotDrop()
    {
        var dropCalled = false;
        var innerError = new TimeoutException("Connection lost after CREATE DATABASE sent.");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw innerError,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(innerError, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenSqlExceptionTimeoutOccursAfterDispatch_ReportsPossibleOrphanDatabaseWithExactName_AndDoesNotDrop()
    {
        var dropCalled = false;
        var sqlTimeout = CreateSqlException(-2, "Execution Timeout Expired.");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw sqlTimeout,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(sqlTimeout, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenWin32CommunicationErrorOccursAfterDispatch_ReportsPossibleOrphanDatabaseWithExactName_AndDoesNotDrop()
    {
        var dropCalled = false;
        var win32CommError = CreateSqlException(10052, "A transport-level error has occurred (WSAENETRESET).");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw win32CommError,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(win32CommError, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenSqlExceptionHasWin32ExceptionInnerException_ReportsPossibleOrphanDatabaseWithExactName_AndDoesNotDrop()
    {
        var dropCalled = false;
        var win32Inner = new System.ComponentModel.Win32Exception(10052, "The connection was dropped during execution.");
        var sqlCommError = CreateSqlException(10052, "Communication link failure.", win32Inner);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw sqlCommError,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(sqlCommError, ex.InnerException);
        Assert.IsType<System.ComponentModel.Win32Exception>(ex.InnerException!.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenUnrecognizedPositiveSqlErrorOccursAfterDispatch_ReportsPossibleOrphanDatabaseWithExactName_AndDoesNotDrop()
    {
        var dropCalled = false;
        var unknownPositiveError = CreateSqlException(99999, "Unrecognized positive SQL error code.");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw unknownPositiveError,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(unknownPositiveError, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenLocalDbWin32Error156WithStateZeroOccurs_ReportsPossibleOrphanDatabase_AndDoesNotDrop()
    {
        var dropCalled = false;
        var localDbError156 = CreateSqlException(
            errorNumber: 156,
            message: "A transport-level error has occurred (Win32 ERROR_SIGNAL_REFUSED).",
            state: 0,
            errorClass: 20,
            server: string.Empty);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw localDbError156,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(localDbError156, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenLocalDbWin32Error102WithStateZeroOccurs_ReportsPossibleOrphanDatabase_AndDoesNotDrop()
    {
        var dropCalled = false;
        var localDbError102 = CreateSqlException(
            errorNumber: 102,
            message: "A transport-level error has occurred (Win32 ERROR_SEM_IS_SET).",
            state: 0,
            errorClass: 20,
            server: string.Empty);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw localDbError102,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(localDbError102, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenSqlServerSyntaxError156WithValidMetadataOccurs_ReportsConfirmedRejection_AndDoesNotDrop()
    {
        var dropCalled = false;
        var sqlSyntaxError = CreateSqlException(
            errorNumber: 156,
            message: "Incorrect syntax near the keyword 'DATABASE'.",
            state: 1,
            errorClass: 15,
            server: "localhost,1433");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw sqlSyntaxError,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(sqlSyntaxError, ex.InnerException);
        Assert.DoesNotContain("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Contains("rejected", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("156", ex.Message, StringComparison.Ordinal);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenError156HasMismatchedSeverityClass_ReportsPossibleOrphanDatabase_AndDoesNotDrop()
    {
        var dropCalled = false;
        var mismatched156 = CreateSqlException(
            errorNumber: 156,
            message: "Unexpected severity 20 for error 156.",
            state: 1,
            errorClass: 20,
            server: "localhost,1433");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw mismatched156,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(mismatched156, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenSqlError15247OccursAfterDispatch_ReportsPossibleOrphanDatabase_AndDoesNotDrop()
    {
        var dropCalled = false;
        var genericPermissionError = CreateSqlException(
            errorNumber: 15247,
            message: "User does not have permission to perform this action.",
            state: 1,
            errorClass: 16,
            server: "localhost,1433");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw genericPermissionError,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(genericPermissionError, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenSqlError156HasStateZeroButValidServerAndSeverity_ReportsPossibleOrphanDatabase_AndDoesNotDrop()
    {
        var dropCalled = false;
        var stateZero156 = CreateSqlException(
            errorNumber: 156,
            message: "A communication error occurred with State=0.",
            state: 0,
            errorClass: 15,
            server: "localhost,1433");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw stateZero156,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(stateZero156, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_WhenSqlError156HasEmptyServerButValidStateAndSeverity_ReportsPossibleOrphanDatabase_AndDoesNotDrop()
    {
        var dropCalled = false;
        var emptyServer156 = CreateSqlException(
            errorNumber: 156,
            message: "Syntax error metadata missing Server.",
            state: 1,
            errorClass: 15,
            server: string.Empty);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DisposableSqlTestDatabase.CreateAsync(
                "Server=localhost,1433;Database=master;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=True",
                "localhost,1433",
                (_, _) => Task.CompletedTask,
                (_, _, _) => throw emptyServer156,
                (_, _, _) =>
                {
                    dropCalled = true;
                    return Task.CompletedTask;
                }));

        Assert.False(dropCalled);
        Assert.Same(emptyServer156, ex.InnerException);
        Assert.Contains("Possible Orphan Database", ex.Message, StringComparison.Ordinal);
        Assert.Matches("RetailFlowTest_[0-9a-f]{32}", ex.Message);
        Assert.Contains("localhost,1433", ex.Message, StringComparison.Ordinal);
    }

    private static SqlException CreateSqlException(
        int errorNumber,
        string message,
        Exception? innerException = null,
        byte state = 1,
        byte errorClass = 14,
        string server = "localhost,1433")
    {
        var errorCtors = typeof(SqlError).GetConstructors(
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var errorCtor = errorCtors
            .OrderByDescending(c => c.GetParameters().Length)
            .First(c =>
            {
                var p = c.GetParameters();
                return p.Length >= 7 && p[0].ParameterType == typeof(int);
            });

        var parameters = errorCtor.GetParameters();
        var args = new object?[parameters.Length];
        args[0] = errorNumber;
        args[1] = state;
        args[2] = errorClass;
        args[3] = server;
        args[4] = message;
        args[5] = string.Empty;
        args[6] = 1;
        for (var i = 7; i < parameters.Length; i++)
        {
            args[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue : null;
        }

        var sqlError = (SqlError)errorCtor.Invoke(args);
        var collection = (SqlErrorCollection)Activator.CreateInstance(
            typeof(SqlErrorCollection),
            nonPublic: true)!;

        typeof(SqlErrorCollection)
            .GetMethod("Add", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(collection, [sqlError]);

        if (innerException is not null)
        {
            var createWithInner = typeof(SqlException)
                .GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                .First(m =>
                {
                    if (m.Name != "CreateException")
                    {
                        return false;
                    }

                    var p = m.GetParameters();
                    return p.Length == 4 && p[3].ParameterType == typeof(Exception);
                });

            return (SqlException)createWithInner.Invoke(null, [collection, "16.0.0", null, innerException])!;
        }

        var createMethod = typeof(SqlException)
            .GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .First(m => m.Name == "CreateException" && m.GetParameters().Length == 2);

        return (SqlException)createMethod.Invoke(null, [collection, "16.0.0"])!;
    }
}
