using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

using StackExchange.Redis;

namespace RetailFlow.Api.IntegrationTests;

[Trait("Category", "LiveRedis")]
[Trait("Category", "LiveRedisOutage")]
public sealed class LiveRedisOutageAndRecoveryTests :
    IClassFixture<CatalogSqlTestFixture>,
    IClassFixture<LiveRedisTestFixture>
{
    private const string DefaultContainerName = "retailflow-redis";
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    private readonly CatalogSqlTestFixture _sqlFixture;
    private readonly LiveRedisTestFixture _redisFixture;

    public LiveRedisOutageAndRecoveryTests(
        CatalogSqlTestFixture sqlFixture,
        LiveRedisTestFixture redisFixture)
    {
        _sqlFixture = sqlFixture;
        _redisFixture = redisFixture;
    }

    [Fact]
    public async Task LiveRedis_Outage_FailsClosedAndUnhealthyReady_KeepsLivenessHealthy_AndRecoversOriginalHost()
    {
        var dockerExe = ResolveDockerExecutable();
        var containerName = Environment.GetEnvironmentVariable("RETAILFLOW_TEST_REDIS_CONTAINER");
        if (string.IsNullOrWhiteSpace(containerName))
        {
            containerName = DefaultContainerName;
        }

        // Pre-flight: ensure the existing container is running and responds to PING
        var psOutput = await RunDockerAsync(dockerExe, $"ps --filter \"name=^{containerName}$\" --format \"{{{{.Names}}}}|{{{{.Status}}}}\"");
        Assert.Contains($"{containerName}|Up", psOutput, StringComparison.OrdinalIgnoreCase);
        var pingBefore = await RunDockerAsync(dockerExe, $"exec {containerName} redis-cli ping");
        Assert.Contains("PONG", pingBefore, StringComparison.OrdinalIgnoreCase);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slug = $"wp02-outage-{suffix}";
        var email = $"outage-{suffix}@retailflow.test";

        var store = Store.Create(
            Guid.NewGuid(),
            "Outage Recovery Store",
            slug,
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false, null, null);

        await using (var db = _sqlFixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        var (ipUnknownKey, globalKey) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, "login", slug, email, "unknown");
        var (ipLoopbackKey, _) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, "login", slug, email, "127.0.0.1");
        _redisFixture.TrackKey(ipUnknownKey);
        _redisFixture.TrackKey(ipLoopbackKey);
        _redisFixture.TrackKey(globalKey);

        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = _sqlFixture.ConnectionString,
                    ["ConnectionStrings:RetailFlow"] = _sqlFixture.ConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
                    ["RateLimiting:UseRedis"] = "true",
                    ["RateLimiting:RedisConnectionString"] = $"{_redisFixture.ConnectionString},abortConnect=false",
                    ["RateLimiting:HmacKeyBase64"] = _redisFixture.HmacKeyBase64,
                    ["RateLimiting:AccountAuthPermitLimit"] = "5",
                    ["RateLimiting:AccountGlobalPermitLimit"] = "10",
                    ["RateLimiting:WindowSeconds"] = "30",
                    ["RateLimiting:PermitLimit"] = "500",
                    ["RateLimiting:AuthPermitLimit"] = "500"
                };
                TestDataProtectionCertHelper.ApplyTestCertificate(values);
                config.AddInMemoryCollection(values);
            });
        });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        var originalServices = factory.Services;
        var originalLimiter = originalServices.GetRequiredService<IAccountRateLimiter>();
        Assert.IsType<RedisAccountRateLimiter>(originalLimiter);

        var payload = new { email, password = "WrongPassword!123" };

        try
        {
            // Scenario A — Healthy Baseline
            using (var liveHealthy = await client.GetAsync("/health/live"))
            {
                Assert.Equal(HttpStatusCode.OK, liveHealthy.StatusCode);
                Assert.Equal("Healthy", await liveHealthy.Content.ReadAsStringAsync());
            }

            using (var readyHealthy = await client.GetAsync("/health/ready"))
            {
                Assert.Equal(HttpStatusCode.OK, readyHealthy.StatusCode);
                Assert.Equal("Healthy", await readyHealthy.Content.ReadAsStringAsync());
            }

            using (var baselineAuth = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, baselineAuth.StatusCode);
            }

            // Scenario B, C, D — Controlled Redis Outage
            await RunDockerAsync(dockerExe, $"stop {containerName}");

            var readyOutageBody = await PollUntilStatusAsync(
                client,
                "/health/ready",
                HttpStatusCode.ServiceUnavailable,
                TimeSpan.FromSeconds(15));
            Assert.Equal("Unhealthy", readyOutageBody);

            using (var liveDuringOutage = await client.GetAsync("/health/live"))
            {
                Assert.Equal(HttpStatusCode.OK, liveDuringOutage.StatusCode);
                Assert.Equal("Healthy", await liveDuringOutage.Content.ReadAsStringAsync());
            }

            using (var outageAuth = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, outageAuth.StatusCode);
                Assert.True(outageAuth.Headers.TryGetValues("Retry-After", out var retryAfter));
                Assert.Equal("5", Assert.Single(retryAfter));

                var problem = await outageAuth.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("rate_limit_unavailable", problem.GetProperty("code").GetString());
            }

            // Scenario E & F — Restart Same Container and Verify Original Host Recovery
            await RunDockerAsync(dockerExe, $"start {containerName}");
            await PollDockerPingAsync(dockerExe, containerName, TimeSpan.FromSeconds(15));

            // Original host/services/limiter must remain identical and recover without recreating factory
            Assert.Same(originalServices, factory.Services);
            Assert.Same(originalLimiter, factory.Services.GetRequiredService<IAccountRateLimiter>());

            var readyRecoveredBody = await PollUntilStatusAsync(
                client,
                "/health/ready",
                HttpStatusCode.OK,
                TimeSpan.FromSeconds(25));
            Assert.Equal("Healthy", readyRecoveredBody);

            using (var recoveredAuth = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, recoveredAuth.StatusCode);
            }

            // Verify Redis is actively storing rate-limit state again after recovery
            await PollUntilAsync(
                () => Task.FromResult(_redisFixture.Multiplexer.IsConnected),
                TimeSpan.FromSeconds(15),
                "LiveRedisTestFixture multiplexer did not reconnect in time.");
            Assert.True(await _redisFixture.Database.KeyExistsAsync(globalKey));
            Assert.True(await _redisFixture.Database.SortedSetLengthAsync(globalKey) >= 1);
        }
        finally
        {
            // Always restore the existing container to running state even on test failure
            try
            {
                await RunDockerAsync(dockerExe, $"start {containerName}");
                await PollDockerPingAsync(dockerExe, containerName, TimeSpan.FromSeconds(15));
            }
            catch
            {
                // Best-effort container restoration; do not mask primary assertion failure
            }

            try
            {
                if (_redisFixture.Multiplexer.IsConnected)
                {
                    await _redisFixture.DeleteKeysAsync(ipUnknownKey, ipLoopbackKey, globalKey);
                }
            }
            catch
            {
                // Best-effort key cleanup
            }

            await _sqlFixture.DeleteStoresAsync(store.Id);
        }
    }

    private static async Task<string> PollUntilStatusAsync(
        HttpClient client,
        string path,
        HttpStatusCode expectedStatus,
        TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow.Add(timeout);
        HttpStatusCode lastStatus = 0;
        string lastBody = string.Empty;

        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await client.GetAsync(path);
            lastStatus = response.StatusCode;
            lastBody = await response.Content.ReadAsStringAsync();
            if (lastStatus == expectedStatus)
            {
                return lastBody;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException(
            $"Endpoint '{path}' did not reach status {(int)expectedStatus} within {timeout.TotalSeconds:F1}s. " +
            $"Last status={(int)lastStatus}, body='{lastBody}'.");
    }

    private static async Task PollDockerPingAsync(string dockerExe, string containerName, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow.Add(timeout);
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                var output = await RunDockerAsync(dockerExe, $"exec {containerName} redis-cli ping");
                if (output.Contains("PONG", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            catch
            {
                // Container still starting
            }

            await Task.Delay(250);
        }

        throw new TimeoutException($"Container '{containerName}' did not respond to PING within {timeout.TotalSeconds:F1}s.");
    }

    private static async Task PollUntilAsync(Func<Task<bool>> condition, TimeSpan timeout, string failureMessage)
    {
        var deadline = DateTimeOffset.UtcNow.Add(timeout);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException(failureMessage);
    }

    private static string ResolveDockerExecutable()
    {
        var envPath = Environment.GetEnvironmentVariable("RETAILFLOW_TEST_DOCKER_PATH");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
        {
            return envPath;
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] candidates =
        [
            Path.Combine(localAppData, "Programs", "DockerDesktop", "resources", "bin", "docker.exe"),
            Path.Combine(localAppData, "Programs", "Docker", "Docker", "resources", "bin", "docker.exe"),
            Path.Combine(programFiles, "Docker", "Docker", "resources", "bin", "docker.exe")
        ];

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return "docker";
    }

    private static async Task<string> RunDockerAsync(string dockerExe, string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = dockerExe,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await process.WaitForExitAsync(cts.Token);

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Docker command '{dockerExe} {arguments}' failed with exit code {process.ExitCode}: {stderr}");
        }

        return stdout;
    }

    private static (RedisKey IpKey, RedisKey GlobalKey) ComputeExpectedKeys(
        string hmacKeyBase64,
        string operation,
        string scopeKey,
        string accountIdentifier,
        string clientIp)
    {
        var hmacKey = Convert.FromBase64String(hmacKeyBase64);
        var normalizedAccount = accountIdentifier.Trim().ToLowerInvariant();
        var hash = HMACSHA256.HashData(hmacKey, Encoding.UTF8.GetBytes($"{operation}:{scopeKey}:{normalizedAccount}"));
        var hmacAccount = Convert.ToHexString(hash)[..24];
        var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? "unknown" : clientIp.Trim();

        return (
            (RedisKey)$"rl:acct_ip:{operation}:{scopeKey}:{hmacAccount}:{normalizedIp}",
            (RedisKey)$"rl:acct:{operation}:{scopeKey}:{hmacAccount}");
    }
}
