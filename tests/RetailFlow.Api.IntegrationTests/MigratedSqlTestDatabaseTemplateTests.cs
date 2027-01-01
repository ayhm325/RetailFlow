using Microsoft.EntityFrameworkCore;

using RetailFlow.Api.IntegrationTests.Helpers;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MigratedSqlTestDatabaseTemplateTests
{
    [Theory]
    [InlineData("1", true)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsDisabledByEnvironment_RecognizesExpectedFlags(string? value, bool expected)
    {
        Assert.Equal(expected, MigratedSqlTestDatabaseTemplate.IsDisabledByEnvironment(value));
    }

    [Fact]
    public void BuildBackupAndRestoreSql_QuotesIdentifiersAndEscapesLiterals()
    {
        var backupSql = MigratedSqlTestDatabaseTemplate.BuildBackupSql(
            "RetailFlowTest_abc",
            "/var/opt/mssql/data/o'brien.bak",
            withCompression: true);
        Assert.Contains("[RetailFlowTest_abc]", backupSql);
        Assert.Contains("N'/var/opt/mssql/data/o''brien.bak'", backupSql);
        Assert.Contains("COMPRESSION", backupSql);

        var restoreSql = MigratedSqlTestDatabaseTemplate.BuildRestoreSql(
            "RetailFlowTest_def",
            "/var/opt/mssql/data/o'brien.bak",
            "Data'Logical",
            "/var/opt/mssql/data/RetailFlowTest_def.mdf",
            "Log'Logical",
            "/var/opt/mssql/data/RetailFlowTest_def_log.ldf");
        Assert.Contains("RESTORE DATABASE [RetailFlowTest_def]", restoreSql);
        Assert.Contains("MOVE N'Data''Logical' TO N'/var/opt/mssql/data/RetailFlowTest_def.mdf'", restoreSql);
        Assert.Contains("MOVE N'Log''Logical' TO N'/var/opt/mssql/data/RetailFlowTest_def_log.ldf'", restoreSql);
        Assert.Contains("REPLACE, RECOVERY", restoreSql);
    }

    [Fact]
    public void CombineSqlServerPath_PreservesPlatformSeparator()
    {
        Assert.Equal(
            "/var/opt/mssql/data/test.bak",
            MigratedSqlTestDatabaseTemplate.CombineSqlServerPath("/var/opt/mssql/data/", "test.bak"));
        Assert.Equal(
            @"C:\SqlData\test.bak",
            MigratedSqlTestDatabaseTemplate.CombineSqlServerPath(@"C:\SqlData\", "test.bak"));
    }

    [Fact]
    public async Task CreateMigratedDatabaseAsync_ReturnsIsolatedMigratedDatabases()
    {
        var (db1, isMigrated1) = await MigratedSqlTestDatabaseTemplate.CreateMigratedDatabaseAsync();
        await using var _1 = db1;
        var (db2, isMigrated2) = await MigratedSqlTestDatabaseTemplate.CreateMigratedDatabaseAsync();
        await using var _2 = db2;

        Assert.True(isMigrated1, "Expected template DB restore to succeed and return isMigrated=true.");
        Assert.True(isMigrated2, "Expected template DB restore to succeed and return isMigrated=true.");
        Assert.NotEqual(db1.DatabaseName, db2.DatabaseName);

        var opt1 = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(db1.TargetConnectionString).Options;
        var opt2 = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(db2.TargetConnectionString).Options;

        await using var ctx1 = new RetailFlowDbContext(opt1);
        await using var ctx2 = new RetailFlowDbContext(opt2);

        var applied1 = await ctx1.Database.GetAppliedMigrationsAsync();
        var applied2 = await ctx2.Database.GetAppliedMigrationsAsync();

        Assert.NotEmpty(applied1);
        Assert.Equal(applied1, applied2);
        Assert.Empty(await ctx1.Database.GetPendingMigrationsAsync());
        Assert.Empty(await ctx2.Database.GetPendingMigrationsAsync());
    }
}
