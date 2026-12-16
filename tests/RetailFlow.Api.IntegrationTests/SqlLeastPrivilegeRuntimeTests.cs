using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class SqlLeastPrivilegeRuntimeTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public SqlLeastPrivilegeRuntimeTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task LeastPrivilegeRuntimeUser_CannotExecuteDdl_ButCanExecuteDmlAndAppLock()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = $"rf_runtime_role_{suffix}";
        var userName = $"rf_runtime_user_{suffix}";

        await using var adminConn = new SqlConnection(_fixture.ConnectionString);
        await adminConn.OpenAsync();

        await using (var setupCmd = adminConn.CreateCommand())
        {
            setupCmd.CommandText = $"""
                CREATE ROLE [{roleName}];
                GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [{roleName}];
                DENY ALTER ON SCHEMA::[dbo] TO [{roleName}];
                CREATE USER [{userName}] WITHOUT LOGIN WITH DEFAULT_SCHEMA = [dbo];
                ALTER ROLE [{roleName}] ADD MEMBER [{userName}];
                """;
            await setupCmd.ExecuteNonQueryAsync();
        }

        try
        {
            await using var impersonateCmd = adminConn.CreateCommand();
            impersonateCmd.CommandText = $"EXECUTE AS USER = N'{userName}';";
            await impersonateCmd.ExecuteNonQueryAsync();

            try
            {
                // 1. Runtime identity must NOT be able to create or alter schema.
                var ddlEx = await Assert.ThrowsAsync<SqlException>(async () =>
                {
                    await using var ddlCmd = adminConn.CreateCommand();
                    ddlCmd.CommandText = $"CREATE TABLE [dbo].[UnauthorizedTable_{suffix}] ([Id] INT NOT NULL);";
                    await ddlCmd.ExecuteNonQueryAsync();
                });
                Assert.True(ddlEx.Number is 262 or 229 or 15151 or 2760, $"Unexpected SQL error number {ddlEx.Number}: {ddlEx.Message}");

                // 2. Runtime identity MUST be able to read/write runtime tables and acquire sys.sp_getapplock.
                await using var lockCmd = adminConn.CreateCommand();
                lockCmd.CommandType = CommandType.StoredProcedure;
                lockCmd.CommandText = "sys.sp_getapplock";
                lockCmd.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = $"RetailFlow:LeastPrivTest:{suffix}" });
                lockCmd.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.NVarChar, 32) { Value = "Exclusive" });
                lockCmd.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.NVarChar, 32) { Value = "Session" });
                lockCmd.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = 1000 });
                var returnParam = lockCmd.Parameters.Add(new SqlParameter("@ReturnValue", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue });
                await lockCmd.ExecuteNonQueryAsync();
                Assert.True((int)returnParam.Value >= 0, $"Expected sp_getapplock >= 0, got {returnParam.Value}.");

                await using var readCmd = adminConn.CreateCommand();
                readCmd.CommandText = "SELECT COUNT(*) FROM [dbo].[Currencies];";
                var count = (int)(await readCmd.ExecuteScalarAsync() ?? 0);
                Assert.True(count >= 1);
            }
            finally
            {
                await using var revertCmd = adminConn.CreateCommand();
                revertCmd.CommandText = "REVERT;";
                await revertCmd.ExecuteNonQueryAsync();
            }
        }
        finally
        {
            await using var cleanupCmd = adminConn.CreateCommand();
            cleanupCmd.CommandText = $"""
                IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'{userName}')
                    DROP USER [{userName}];
                IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'{roleName}' AND type = 'R')
                    DROP ROLE [{roleName}];
                """;
            await cleanupCmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task ProductionCompose_DoesNotUseSaRuntimeAccount()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var composePath = Path.Combine(repoRoot, "deploy", "docker-compose.prod.yml");
        var composeContent = await File.ReadAllTextAsync(composePath);

        Assert.DoesNotContain("User Id=sa", composeContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SQL_RUNTIME_USER", composeContent, StringComparison.Ordinal);
        Assert.Contains("SQL_RUNTIME_PASSWORD", composeContent, StringComparison.Ordinal);
    }
}
