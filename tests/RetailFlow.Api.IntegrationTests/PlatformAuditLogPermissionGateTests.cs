using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RetailFlow.Api.Hosting;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class PlatformAuditLogPermissionGateTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public PlatformAuditLogPermissionGateTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void OptionsValidator_RejectsDisablingOutsideDevelopment_AndRejectsInvalidDbOrInterval()
    {
        var prodValidator = new PlatformAuditLogPermissionOptionsValidator(new StubHostEnvironment(Environments.Production));
        var stagingValidator = new PlatformAuditLogPermissionOptionsValidator(new StubHostEnvironment(Environments.Staging));
        var devValidator = new PlatformAuditLogPermissionOptionsValidator(new StubHostEnvironment(Environments.Development));

        var prodDisabled = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { RequireAppendOnlyPermissions = false });
        var stagingDisabled = stagingValidator.Validate(null, new PlatformAuditLogPermissionOptions { RequireAppendOnlyPermissions = false });
        var prodEnabled = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { RequireAppendOnlyPermissions = true });
        var devDisabled = devValidator.Validate(null, new PlatformAuditLogPermissionOptions { RequireAppendOnlyPermissions = false });
        var prodEmptyDb = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { ExpectedDatabaseName = "" });
        var prodWhitespaceDb = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { ExpectedDatabaseName = "   " });
        var prodNamedDb = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { ExpectedDatabaseName = "RetailFlowProduct" });
        var prodZeroInterval = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { VerificationIntervalSeconds = 0 });
        var prodTooLongInterval = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { VerificationIntervalSeconds = 61 });
        var prodValidInterval = prodValidator.Validate(null, new PlatformAuditLogPermissionOptions { VerificationIntervalSeconds = 15 });

        Assert.True(prodDisabled.Failed);
        Assert.True(stagingDisabled.Failed);
        Assert.True(prodEnabled.Succeeded);
        Assert.True(devDisabled.Succeeded);
        Assert.True(prodEmptyDb.Failed);
        Assert.True(prodWhitespaceDb.Failed);
        Assert.True(prodNamedDb.Succeeded);
        Assert.True(prodZeroInterval.Failed);
        Assert.True(prodTooLongInterval.Failed);
        Assert.True(prodValidInterval.Succeeded);
    }

    [Fact]
    public async Task PermissionVerifier_And_HealthCheck_EnforceAppendOnly_DetectDrift_AndRespectDbName()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = $"rf_audit_role_{suffix}";
        var userName = $"rf_audit_user_{suffix}";
        var actualDbName = new SqlConnectionStringBuilder(_fixture.ConnectionString).InitialCatalog;
        var insertedAuditIds = new List<Guid>();

        await using var conn = new SqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await ExecuteNonQueryAsync(conn, $"""
            CREATE ROLE [{roleName}];
            GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [{roleName}];
            CREATE USER [{userName}] WITHOUT LOGIN WITH DEFAULT_SCHEMA = [dbo];
            ALTER ROLE [{roleName}] ADD MEMBER [{userName}];
            """);

        try
        {
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(conn)
                .Options;
            await using var db = new RetailFlowDbContext(options);
            var verifier = new PlatformAuditLogPermissionVerifier(db);

            // Impersonate runtime user BEFORE DENY is applied (simulates missing/bypassed permission stage)
            await ExecuteNonQueryAsync(conn, $"EXECUTE AS USER = N'{userName}';");
            try
            {
                var beforeDeny = await verifier.VerifyAsync(actualDbName);
                Assert.False(beforeDeny.IsValid);
                Assert.True(beforeDeny.CanSelect);
                Assert.True(beforeDeny.CanInsert);
                Assert.True(beforeDeny.CanUpdate);
                Assert.True(beforeDeny.CanDelete);

                var hcBefore = CreateHealthCheck(verifier, actualDbName);
                var statusBefore = await hcBefore.CheckHealthAsync(new HealthCheckContext());
                Assert.Equal(HealthStatus.Unhealthy, statusBefore.Status);
            }
            finally
            {
                await ExecuteNonQueryAsync(conn, "REVERT;");
            }

            // Apply object-level DENY twice (verifies idempotency)
            var denySql = $"""
                DENY UPDATE, DELETE ON OBJECT::[dbo].[PlatformAuditLogs] TO [{roleName}];
                """;
            await ExecuteNonQueryAsync(conn, denySql);
            await ExecuteNonQueryAsync(conn, denySql);

            // Impersonate runtime user AFTER DENY -> must be Healthy (SELECT=1, INSERT=1, UPDATE=0, DELETE=0)
            await ExecuteNonQueryAsync(conn, $"EXECUTE AS USER = N'{userName}';");
            try
            {
                var afterDeny = await verifier.VerifyAsync(actualDbName);
                Assert.True(afterDeny.IsValid, afterDeny.Reason);
                Assert.True(afterDeny.CanSelect);
                Assert.True(afterDeny.CanInsert);
                Assert.False(afterDeny.CanUpdate);
                Assert.False(afterDeny.CanDelete);

                // Wrong DB name must fail closed
                var wrongDb = await verifier.VerifyAsync("WrongDatabaseName");
                Assert.False(wrongDb.IsValid);
                Assert.Contains("Unexpected active database", wrongDb.Reason, StringComparison.Ordinal);

                // Health check returns Healthy for valid runtime permissions
                var hcHealthy = CreateHealthCheck(verifier, actualDbName);
                var statusHealthy = await hcHealthy.CheckHealthAsync(new HealthCheckContext());
                Assert.Equal(HealthStatus.Healthy, statusHealthy.Status);

                // Real DML positive INSERT check (then cleaned up after REVERT)
                var auditId = Guid.NewGuid();
                await ExecuteNonQueryAsync(conn, $"""
                    INSERT INTO dbo.PlatformAuditLogs
                        (Id, ActorUserId, ActorEmail, Action, TargetType, TargetId, Summary, Outcome, CreatedAtUtc)
                    VALUES
                        ('{auditId}', '{Guid.NewGuid()}', N'probe@retailflow.test', N'PermissionGateProbe', N'StoreOwnership', NULL, N'probe', N'Succeeded', SYSUTCDATETIME());
                    """);
                insertedAuditIds.Add(auditId);

                // Real DML negative check: UPDATE and DELETE must be denied by SQL Server
                var updateEx = await Assert.ThrowsAsync<SqlException>(() =>
                    ExecuteNonQueryAsync(conn, "UPDATE dbo.PlatformAuditLogs SET Summary = N'tamper' WHERE 1 = 0;"));
                Assert.Equal(229, updateEx.Number);

                var deleteEx = await Assert.ThrowsAsync<SqlException>(() =>
                    ExecuteNonQueryAsync(conn, "DELETE FROM dbo.PlatformAuditLogs WHERE 1 = 0;"));
                Assert.Equal(229, deleteEx.Number);
            }
            finally
            {
                await ExecuteNonQueryAsync(conn, "REVERT;");
            }

            // Missing SELECT must fail
            await ExecuteNonQueryAsync(conn, $"DENY SELECT ON OBJECT::[dbo].[PlatformAuditLogs] TO [{roleName}];");
            await ExecuteNonQueryAsync(conn, $"EXECUTE AS USER = N'{userName}';");
            try
            {
                var missingSelect = await verifier.VerifyAsync(actualDbName);
                Assert.False(missingSelect.IsValid);
                Assert.False(missingSelect.CanSelect);
                Assert.True(missingSelect.CanInsert);
            }
            finally
            {
                await ExecuteNonQueryAsync(conn, "REVERT;");
            }
            await ExecuteNonQueryAsync(conn, $"REVOKE SELECT ON OBJECT::[dbo].[PlatformAuditLogs] FROM [{roleName}] CASCADE;");

            // Missing INSERT must fail
            await ExecuteNonQueryAsync(conn, $"DENY INSERT ON OBJECT::[dbo].[PlatformAuditLogs] TO [{roleName}];");
            await ExecuteNonQueryAsync(conn, $"EXECUTE AS USER = N'{userName}';");
            try
            {
                var missingInsert = await verifier.VerifyAsync(actualDbName);
                Assert.False(missingInsert.IsValid);
                Assert.True(missingInsert.CanSelect);
                Assert.False(missingInsert.CanInsert);
            }
            finally
            {
                await ExecuteNonQueryAsync(conn, "REVERT;");
            }
            await ExecuteNonQueryAsync(conn, $"REVOKE INSERT ON OBJECT::[dbo].[PlatformAuditLogs] FROM [{roleName}] CASCADE;");

            // UPDATE-only drift must fail (revoke prior DENY UPDATE so UPDATE=1, DELETE=0)
            await ExecuteNonQueryAsync(conn, $"""
                REVOKE UPDATE ON OBJECT::[dbo].[PlatformAuditLogs] FROM [{roleName}] CASCADE;
                DENY DELETE ON OBJECT::[dbo].[PlatformAuditLogs] TO [{roleName}];
                """);
            await ExecuteNonQueryAsync(conn, $"EXECUTE AS USER = N'{userName}';");
            try
            {
                var updateDrift = await verifier.VerifyAsync(actualDbName);
                Assert.False(updateDrift.IsValid);
                Assert.True(updateDrift.CanUpdate);
                Assert.False(updateDrift.CanDelete);
            }
            finally
            {
                await ExecuteNonQueryAsync(conn, "REVERT;");
            }

            // DELETE-only drift must fail
            await ExecuteNonQueryAsync(conn, $"""
                REVOKE DELETE ON OBJECT::[dbo].[PlatformAuditLogs] FROM [{roleName}] CASCADE;
                DENY UPDATE ON OBJECT::[dbo].[PlatformAuditLogs] TO [{roleName}];
                """);
            await ExecuteNonQueryAsync(conn, $"EXECUTE AS USER = N'{userName}';");
            try
            {
                var deleteDrift = await verifier.VerifyAsync(actualDbName);
                Assert.False(deleteDrift.IsValid);
                Assert.False(deleteDrift.CanUpdate);
                Assert.True(deleteDrift.CanDelete);
            }
            finally
            {
                await ExecuteNonQueryAsync(conn, "REVERT;");
            }

            // Re-apply DENY UPDATE, DELETE -> back to valid
            await ExecuteNonQueryAsync(conn, denySql);

            // Simulate runtime permission drift (REVOKE DENY) -> next health check must IMMEDIATELY turn Unhealthy (no stale cache)
            await ExecuteNonQueryAsync(conn, $"REVOKE UPDATE, DELETE ON OBJECT::[dbo].[PlatformAuditLogs] FROM [{roleName}] CASCADE;");

            await ExecuteNonQueryAsync(conn, $"EXECUTE AS USER = N'{userName}';");
            try
            {
                var hcDrift = CreateHealthCheck(verifier, actualDbName);
                var statusDrift = await hcDrift.CheckHealthAsync(new HealthCheckContext());
                Assert.Equal(HealthStatus.Unhealthy, statusDrift.Status);
            }
            finally
            {
                await ExecuteNonQueryAsync(conn, "REVERT;");
            }
        }
        finally
        {
            foreach (var auditId in insertedAuditIds)
            {
                await ExecuteNonQueryAsync(conn, $"DELETE FROM dbo.PlatformAuditLogs WHERE Id = '{auditId}';");
            }
            await ExecuteNonQueryAsync(conn, $"""
                IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'{userName}')
                    DROP USER [{userName}];
                IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'{roleName}' AND type = 'R')
                    DROP ROLE [{roleName}];
                """);
        }
    }

    [Fact]
    public async Task ProductionHost_HealthReady_EnforcesAppendOnly_DetectsDrift_AndRejectsWrongDb()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = $"rf_hc_role_{suffix}";
        var loginName = $"rf_hc_login_{suffix}";
        var loginPassword = $"Rt!{Guid.NewGuid():N}a1";
        var actualDbName = new SqlConnectionStringBuilder(_fixture.ConnectionString).InitialCatalog;
        var adminConnBuilder = new SqlConnectionStringBuilder(_fixture.ConnectionString);
        var runtimeConnString = new SqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            IntegratedSecurity = false,
            UserID = loginName,
            Password = loginPassword,
            Pooling = false
        }.ConnectionString;

        await using var adminConn = new SqlConnection(adminConnBuilder.ConnectionString);
        await adminConn.OpenAsync();
        await ExecuteNonQueryAsync(adminConn, $"""
            CREATE LOGIN [{loginName}] WITH PASSWORD = N'{loginPassword}', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
            CREATE ROLE [{roleName}];
            GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [{roleName}];
            CREATE USER [{loginName}] FOR LOGIN [{loginName}] WITH DEFAULT_SCHEMA = [dbo];
            ALTER ROLE [{roleName}] ADD MEMBER [{loginName}];
            DENY UPDATE, DELETE ON OBJECT::[dbo].[PlatformAuditLogs] TO [{roleName}];
            """);

        try
        {
            // 1. Valid least-privilege runtime identity + matching DB -> /health/ready 200 AND /api/* NOT blocked (404/401, not 503)
            await using (var healthyFactory = CreateProductionFactory(runtimeConnString, actualDbName, intervalSeconds: 1))
            {
                using var client = CreateHttpsClient(healthyFactory);
                using var resp = await client.GetAsync("/health/ready");
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

                using var apiOkResp = await client.GetAsync("/api/nonexistent-probe");
                Assert.NotEqual(HttpStatusCode.ServiceUnavailable, apiOkResp.StatusCode);

                // Drift: revoke DENY -> /health/ready AND /api/* MUST immediately return 503 Service Unavailable
                await ExecuteNonQueryAsync(adminConn,
                    $"REVOKE UPDATE, DELETE ON OBJECT::[dbo].[PlatformAuditLogs] FROM [{roleName}] CASCADE;");
                using var driftResp = await client.GetAsync("/health/ready");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, driftResp.StatusCode);

                using var apiBlockedResp = await client.GetAsync("/api/nonexistent-probe");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, apiBlockedResp.StatusCode);
                Assert.True(apiBlockedResp.Headers.CacheControl?.NoStore);
                var blockedBody = await apiBlockedResp.Content.ReadAsStringAsync();
                Assert.Contains("audit_log_permission_gate_failed", blockedBody, StringComparison.Ordinal);
                Assert.DoesNotContain("PlatformAuditLogs", blockedBody, StringComparison.Ordinal);

                // /health/live stays 200 Healthy (liveness probe is intentionally exempt)
                using var liveResp = await client.GetAsync("/health/live");
                Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);

                // Re-apply DENY -> background monitor recovers traffic automatically WITHOUT calling /health/ready!
                await ExecuteNonQueryAsync(adminConn,
                    $"DENY UPDATE, DELETE ON OBJECT::[dbo].[PlatformAuditLogs] TO [{roleName}];");
                var recovered = false;
                for (var i = 0; i < 10; i++)
                {
                    await Task.Delay(300);
                    using var apiRecoveredResp = await client.GetAsync("/api/nonexistent-probe");
                    if (apiRecoveredResp.StatusCode != HttpStatusCode.ServiceUnavailable)
                    {
                        recovered = true;
                        break;
                    }
                }
                Assert.True(recovered, "API traffic enforcement should automatically recover once permissions are restored.");
            }

            // 2. Wrong ExpectedDatabaseName -> /health/ready 503 AND /api/* 503 even with valid permissions
            await using (var wrongDbFactory = CreateProductionFactory(runtimeConnString, "WrongDatabaseName"))
            {
                using var client = CreateHttpsClient(wrongDbFactory);
                using var resp = await client.GetAsync("/health/ready");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);

                using var apiResp = await client.GetAsync("/api/nonexistent-probe");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, apiResp.StatusCode);
            }

            // 3. Disabling or whitespace ExpectedDatabaseName in Production -> ValidateOnStart throws
            using (var invalidFactory = CreateProductionFactory(runtimeConnString, "   "))
            {
                Assert.Throws<OptionsValidationException>(() => invalidFactory.CreateClient());
            }

            // 4. Excessive VerificationIntervalSeconds in Production -> ValidateOnStart throws
            using (var invalidIntervalFactory = CreateProductionFactory(runtimeConnString, actualDbName, intervalSeconds: 120))
            {
                Assert.Throws<OptionsValidationException>(() => invalidIntervalFactory.CreateClient());
            }
        }
        finally
        {
            await ExecuteNonQueryAsync(adminConn, $"""
                IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'{loginName}')
                    DROP USER [{loginName}];
                IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'{roleName}' AND type = 'R')
                    DROP ROLE [{roleName}];
                """);
            await ExecuteNonQueryAsync(adminConn, $"""
                IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'{loginName}')
                    DROP LOGIN [{loginName}];
                """);
        }
    }

    [Fact]
    public async Task GateState_ExpiresStaleAuthorization_AndVerifier_FailsClosedOnConnectionFailure()
    {
        var state = new PlatformAuditLogPermissionGateState();
        var t0 = new DateTimeOffset(2026, 12, 25, 20, 0, 0, TimeSpan.Zero);

        // Initial state is fail-closed
        Assert.False(state.IsFreshlyAuthorized(TimeSpan.FromSeconds(30), t0));

        // Freshly authorized within maxAge
        state.Update(new PlatformAuditLogPermissionVerificationResult(true, "ok"), t0);
        Assert.True(state.IsFreshlyAuthorized(TimeSpan.FromSeconds(30), t0.AddSeconds(29)));
        Assert.True(state.IsFreshlyAuthorized(TimeSpan.FromSeconds(30), t0.AddSeconds(30)));

        // Expired past maxAge -> MUST fail closed (no indefinite caching)
        Assert.False(state.IsFreshlyAuthorized(TimeSpan.FromSeconds(30), t0.AddSeconds(31)));

        // MarkFailure immediately revokes authorization
        state.MarkFailure("drift", t0.AddSeconds(32));
        Assert.False(state.IsFreshlyAuthorized(TimeSpan.FromSeconds(30), t0.AddSeconds(32)));

        // Monotonic generation prevents an older in-flight probe from overwriting a newer failure
        var olderGen = state.CaptureGeneration();
        var newerGen = state.CaptureGeneration();
        state.MarkFailure(newerGen, "newer-failure", t0.AddSeconds(33));
        state.Update(olderGen, new PlatformAuditLogPermissionVerificationResult(true, "stale-ok"), t0.AddSeconds(34));
        Assert.False(state.Snapshot.IsAuthorized);
        Assert.Equal(newerGen, state.Snapshot.Generation);

        // SQL connection failure -> health check fails closed and marks state unauthorized
        var badOptions = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=RetailFlowProduct;User Id=bad;Password=bad;Encrypt=True;TrustServerCertificate=False;Connect Timeout=1;")
            .Options;
        await using var badDb = new RetailFlowDbContext(badOptions);
        var badVerifier = new PlatformAuditLogPermissionVerifier(badDb);
        var badState = new PlatformAuditLogPermissionGateState();
        badState.Update(new PlatformAuditLogPermissionVerificationResult(true, "prior-ok"), t0);

        var hc = new PlatformAuditLogPermissionHealthCheck(
            badVerifier,
            Options.Create(new PlatformAuditLogPermissionOptions
            {
                RequireAppendOnlyPermissions = true,
                ExpectedDatabaseName = "RetailFlowProduct"
            }),
            badState,
            new StubHostEnvironment(Environments.Production),
            TimeProvider.System,
            NullLogger<PlatformAuditLogPermissionHealthCheck>.Instance);

        var result = await hc.CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.False(badState.Snapshot.IsAuthorized);
    }

    [Fact]
    public async Task PostMigrationSqlScript_ContainsFailClosedGuards_AndTargetsRetailFlowProduct()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var scriptPath = Path.Combine(repoRoot, "deploy", "sql", "apply-runtime-object-permissions.sql");
        var sql = await File.ReadAllTextAsync(scriptPath);

        Assert.Contains("DB_NAME() <> N'RetailFlowProduct'", sql, StringComparison.Ordinal);
        Assert.Contains("THROW 51089", sql, StringComparison.Ordinal);
        Assert.Contains("OBJECT_ID(N'dbo.PlatformAuditLogs', N'U') IS NULL", sql, StringComparison.Ordinal);
        Assert.Contains("DATABASE_PRINCIPAL_ID(N'retailflow_runtime_role') IS NULL", sql, StringComparison.Ordinal);
        Assert.Contains("DATABASE_PRINCIPAL_ID(N'retailflow_app') IS NULL", sql, StringComparison.Ordinal);
        Assert.Contains("IS_ROLEMEMBER(N'retailflow_runtime_role', N'retailflow_app')", sql, StringComparison.Ordinal);
        Assert.Contains("THROW 51093", sql, StringComparison.Ordinal);
        Assert.Contains("DENY UPDATE, DELETE", sql, StringComparison.Ordinal);
        Assert.Contains("ON OBJECT::[dbo].[PlatformAuditLogs]", sql, StringComparison.Ordinal);
        Assert.Contains("TO [retailflow_runtime_role]", sql, StringComparison.Ordinal);
    }

    private static WebApplicationFactory<Program> CreateProductionFactory(
        string connectionString,
        string? expectedDatabaseName,
        int intervalSeconds = 15)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = connectionString,
                        ["ConnectionStrings:RetailFlow"] = connectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformAuditLogPermissions:ExpectedDatabaseName"] = expectedDatabaseName,
                        ["PlatformAuditLogPermissions:VerificationIntervalSeconds"] = intervalSeconds.ToString()
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
            });
    }

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://retail.example.com")
        });

    private static PlatformAuditLogPermissionHealthCheck CreateHealthCheck(
        PlatformAuditLogPermissionVerifier verifier,
        string expectedDb) =>
        new(
            verifier,
            Options.Create(new PlatformAuditLogPermissionOptions
            {
                RequireAppendOnlyPermissions = true,
                ExpectedDatabaseName = expectedDb
            }),
            new PlatformAuditLogPermissionGateState(),
            new StubHostEnvironment(Environments.Production),
            TimeProvider.System,
            NullLogger<PlatformAuditLogPermissionHealthCheck>.Instance);

    private static async Task ExecuteNonQueryAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "RetailFlow.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
