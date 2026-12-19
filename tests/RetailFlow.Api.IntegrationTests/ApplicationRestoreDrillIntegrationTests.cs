using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ApplicationRestoreDrillIntegrationTests
{
    [Fact]
    public async Task FullDiffLogRestore_PreservesDataProtectionKeyRing_FailsWithoutCert_AndBootsRestoredProductHost()
    {
        await using var srcDb = await DisposableSqlTestDatabase.CreateAsync();
        await using var dstDb = await DisposableSqlTestDatabase.CreateAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeSlug = $"restore-drill-{suffix}";
        var storeId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 19, 14, 0, 0, TimeSpan.Zero);

        var srcOptions = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(srcDb.TargetConnectionString)
            .Options;

        await using (var db = new RetailFlowDbContext(srcOptions))
        {
            await db.Database.MigrateAsync();
        }

        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=RetailFlowRestoreDrillDP", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var dpCert = req.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));

        // 1. Protect a known payload and persist the Data Protection key ring to source DB
        string protectedPayload;
        var srcServices = new ServiceCollection();
        srcServices.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(srcDb.TargetConnectionString));
        srcServices.AddDataProtection()
            .SetApplicationName("RetailFlow")
            .PersistKeysToDbContext<RetailFlowDbContext>()
            .ProtectKeysWithCertificate(dpCert);

        await using (var sp = srcServices.BuildServiceProvider())
        {
            var protector = sp.GetDataProtectionProvider().CreateProtector("RestoreDrillSession");
            protectedPayload = protector.Protect("session-ticket-integrity-token");
        }

        // 2. Seed store before FULL, DIFF, and LOG backups to verify full chain recovery
        string fullBak = string.Empty;
        string diffBak = string.Empty;
        string logTrn = string.Empty;

        var masterConnStr = new SqlConnectionStringBuilder(srcDb.TargetConnectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;

        await using var masterConn = new SqlConnection(masterConnStr);
        await masterConn.OpenAsync();

        try
        {
            await ExecuteNonQueryAsync(masterConn, $"ALTER DATABASE [{srcDb.DatabaseName}] SET RECOVERY FULL;");

            await using (var db = new RetailFlowDbContext(srcOptions))
            {
                var jod = await db.Currencies.SingleAsync(c => c.Code == "JOD");
                var store = Store.Create(storeId, "Restore Drill Store", storeSlug, StoreType.OnlineOnly, StoreStatus.Active, now);
                var settings = StoreSettings.Create(Guid.NewGuid(), store, jod, "Asia/Amman", true, false);
                db.Stores.Add(store);
                db.StoreSettings.Add(settings);
                await db.SaveChangesAsync();
            }

            var bakDir = (string)(await ExecuteScalarAsync(masterConn, "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(4000))"))!;
            var dataDir = (string)(await ExecuteScalarAsync(masterConn, "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS NVARCHAR(4000))"))!;
            var logDir = (string)(await ExecuteScalarAsync(masterConn, "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS NVARCHAR(4000))"))!;

            fullBak = Path.Combine(bakDir, $"{srcDb.DatabaseName}_FULL.bak");
            diffBak = Path.Combine(bakDir, $"{srcDb.DatabaseName}_DIFF.bak");
            logTrn = Path.Combine(bakDir, $"{srcDb.DatabaseName}_LOG.trn");

            await ExecuteNonQueryAsync(masterConn, $"BACKUP DATABASE [{srcDb.DatabaseName}] TO DISK = N'{fullBak}' WITH CHECKSUM, INIT;");
            await ExecuteNonQueryAsync(masterConn, $"RESTORE VERIFYONLY FROM DISK = N'{fullBak}' WITH CHECKSUM;");

            await ExecuteNonQueryAsync(masterConn, $"BACKUP DATABASE [{srcDb.DatabaseName}] TO DISK = N'{diffBak}' WITH DIFFERENTIAL, CHECKSUM, INIT;");
            await ExecuteNonQueryAsync(masterConn, $"RESTORE VERIFYONLY FROM DISK = N'{diffBak}' WITH CHECKSUM;");

            await ExecuteNonQueryAsync(masterConn, $"BACKUP LOG [{srcDb.DatabaseName}] TO DISK = N'{logTrn}' WITH CHECKSUM, INIT;");
            await ExecuteNonQueryAsync(masterConn, $"RESTORE VERIFYONLY FROM DISK = N'{logTrn}' WITH CHECKSUM;");

            // 3. Discover logical file names and restore FULL -> DIFF -> LOG into isolated dstDb
            var (dataLogical, logLogical) = await GetLogicalFilesAsync(masterConn, fullBak);
            var mdfPath = Path.Combine(dataDir, $"{dstDb.DatabaseName}.mdf");
            var ldfPath = Path.Combine(logDir, $"{dstDb.DatabaseName}_log.ldf");

            await ExecuteNonQueryAsync(masterConn, $"ALTER DATABASE [{dstDb.DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;");
            await ExecuteNonQueryAsync(
                masterConn,
                $"RESTORE DATABASE [{dstDb.DatabaseName}] FROM DISK = N'{fullBak}' WITH MOVE N'{dataLogical}' TO N'{mdfPath}', MOVE N'{logLogical}' TO N'{ldfPath}', NORECOVERY, REPLACE;");
            await ExecuteNonQueryAsync(masterConn, $"RESTORE DATABASE [{dstDb.DatabaseName}] FROM DISK = N'{diffBak}' WITH NORECOVERY;");
            await ExecuteNonQueryAsync(masterConn, $"RESTORE LOG [{dstDb.DatabaseName}] FROM DISK = N'{logTrn}' WITH RECOVERY;");
            await ExecuteNonQueryAsync(masterConn, $"ALTER DATABASE [{dstDb.DatabaseName}] SET MULTI_USER;");

            // 4. Verify missing certificate CANNOT decrypt restored key ring
            using var wrongRsa = RSA.Create(2048);
            var wrongReq = new CertificateRequest("CN=WrongCert", wrongRsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var wrongCert = wrongReq.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));

            var wrongServices = new ServiceCollection();
            wrongServices.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(dstDb.TargetConnectionString));
            wrongServices.AddDataProtection()
                .SetApplicationName("RetailFlow")
                .PersistKeysToDbContext<RetailFlowDbContext>()
                .UnprotectKeysWithAnyCertificate(wrongCert);

            await using (var wrongSp = wrongServices.BuildServiceProvider())
            {
                var wrongProtector = wrongSp.GetDataProtectionProvider().CreateProtector("RestoreDrillSession");
                Assert.ThrowsAny<CryptographicException>(() => wrongProtector.Unprotect(protectedPayload));
            }

            // 5. Verify original certificate DOES decrypt restored key ring & payload
            var dstServices = new ServiceCollection();
            dstServices.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(dstDb.TargetConnectionString));
            dstServices.AddDataProtection()
                .SetApplicationName("RetailFlow")
                .PersistKeysToDbContext<RetailFlowDbContext>()
                .UnprotectKeysWithAnyCertificate(dpCert);

            await using (var dstSp = dstServices.BuildServiceProvider())
            {
                var dstProtector = dstSp.GetDataProtectionProvider().CreateProtector("RestoreDrillSession");
                var plaintext = dstProtector.Unprotect(protectedPayload);
                Assert.Equal("session-ticket-integrity-token", plaintext);
            }

            // 6. Boot actual Product Host against the restored database and verify liveness + restored domain data
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = dstDb.TargetConnectionString,
                        ["ConnectionStrings:RetailFlow"] = dstDb.TargetConnectionString,
                        ["RateLimiting:UseRedis"] = "false",
                        ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var liveResp = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);

            using var readyResp = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);

            using var storeResp = await client.GetAsync($"/api/stores/{storeSlug}");
            Assert.Equal(HttpStatusCode.OK, storeResp.StatusCode);
            var storeJson = await storeResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains(storeSlug, storeJson.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            foreach (var f in new[] { fullBak, diffBak, logTrn })
            {
                if (!string.IsNullOrEmpty(f))
                {
                    try { if (File.Exists(f)) File.Delete(f); } catch { }
                }
            }
        }
    }

    private static async Task ExecuteNonQueryAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 120;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ExecuteScalarAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 120;
        cmd.CommandText = sql;
        return await cmd.ExecuteScalarAsync();
    }

    private static async Task<(string DataLogical, string LogLogical)> GetLogicalFilesAsync(SqlConnection conn, string bakPath)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 120;
        cmd.CommandText = $"RESTORE FILELISTONLY FROM DISK = N'{bakPath}'";
        await using var reader = await cmd.ExecuteReaderAsync();
        string dataLogical = string.Empty;
        string logLogical = string.Empty;
        while (await reader.ReadAsync())
        {
            var type = reader.GetString(2);
            if (type == "D") dataLogical = reader.GetString(0);
            if (type == "L") logLogical = reader.GetString(0);
        }
        return (dataLogical, logLogical);
    }
}
