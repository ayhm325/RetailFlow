using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

[Trait("Category", "LiveRedis")]
public sealed class LiveRedisGlobalRateLimiterTests : IClassFixture<CatalogSqlTestFixture>, IClassFixture<LiveRedisTestFixture>
{
    private readonly CatalogSqlTestFixture _sqlFixture;
    private readonly LiveRedisTestFixture _redisFixture;

    public LiveRedisGlobalRateLimiterTests(CatalogSqlTestFixture sqlFixture, LiveRedisTestFixture redisFixture)
    {
        _sqlFixture = sqlFixture;
        _redisFixture = redisFixture;
    }

    private WebApplicationFactory<Program> CreateProductionRedisFactory(string redisConnectionString, int permitLimit, string? hmacKeyBase64 = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Production);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = _sqlFixture.ConnectionString,
                    ["ConnectionStrings:RetailFlow"] = _sqlFixture.ConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["BreachedPassword:Enabled"] = "false",
                    ["PlatformSecurity:RequireAdminInProduction"] = "false",
                    ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
                    ["RateLimiting:UseRedis"] = "true",
                    ["RateLimiting:RedisConnectionString"] = redisConnectionString,
                    ["RateLimiting:HmacKeyBase64"] = hmacKeyBase64 ?? _redisFixture.HmacKeyBase64,
                    ["RateLimiting:PermitLimit"] = permitLimit.ToString(),
                    ["RateLimiting:AuthPermitLimit"] = permitLimit.ToString(),
                    ["RateLimiting:WindowSeconds"] = "30"
                };
                TestDataProtectionCertHelper.ApplyTestCertificate(values);
                config.AddInMemoryCollection(values);
            });
            TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
        });
    }

    [Fact]
    public async Task LiveRedis_TwoApiInstances_ShareGlobalPartition_AndBlockArbitrarySlugs()
    {
        var conn = $"{_redisFixture.ConnectionString},abortConnect=false";
        var isolatedHmacKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        await using var factoryA = CreateProductionRedisFactory(conn, permitLimit: 3, hmacKeyBase64: isolatedHmacKey);
        await using var factoryB = CreateProductionRedisFactory(conn, permitLimit: 3, hmacKeyBase64: isolatedHmacKey);

        using var clientA = factoryA.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var clientB = factoryB.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Unique X-Test-IP isn't trusted, so both clients share remote IP "unknown" in TestServer -> same global:ip:unknown partition.
        using (var r1 = await clientA.GetAsync($"/api/stores/rand-a-{Guid.NewGuid():N}/catalog/products"))
            Assert.Equal(HttpStatusCode.NotFound, r1.StatusCode);
        using (var r2 = await clientB.GetAsync($"/api/stores/rand-b-{Guid.NewGuid():N}/catalog/products"))
            Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);
        using (var r3 = await clientA.GetAsync($"/api/stores/rand-c-{Guid.NewGuid():N}/catalog/products"))
            Assert.Equal(HttpStatusCode.NotFound, r3.StatusCode);

        // 4th request on instance B must hit 429 because Redis state is shared across instances and slugs.
        using var throttled = await clientB.GetAsync($"/api/stores/rand-d-{Guid.NewGuid():N}/catalog/products");
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.True(throttled.Headers.TryGetValues("Retry-After", out _));
    }

    [Fact]
    public async Task LiveRedis_TwoApiInstances_ShareGlobalIpPartition_ForNonAuthNonCatalogRoutes()
    {
        var conn = $"{_redisFixture.ConnectionString},abortConnect=false";
        var isolatedHmacKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        await using var factoryA = CreateProductionRedisFactory(conn, permitLimit: 3, hmacKeyBase64: isolatedHmacKey);
        await using var factoryB = CreateProductionRedisFactory(conn, permitLimit: 3, hmacKeyBase64: isolatedHmacKey);

        using var clientA = factoryA.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var clientB = factoryB.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Non-auth, non-public-catalog API routes hit BuildRateLimitPartitionKey -> global:ip:unknown.
        // Unauthenticated requests must pass GlobalLimiter and reach Authorization (401 Unauthorized).
        using (var r1 = await clientA.GetAsync("/api/platform/stores"))
            Assert.Equal(HttpStatusCode.Unauthorized, r1.StatusCode);
        using (var r2 = await clientB.GetAsync("/api/platform/overview"))
            Assert.Equal(HttpStatusCode.Unauthorized, r2.StatusCode);
        using (var r3 = await clientA.GetAsync("/api/platform/stores"))
            Assert.Equal(HttpStatusCode.Unauthorized, r3.StatusCode);

        // 4th request on instance B must hit 429 because the global:ip partition is shared in Redis.
        using var throttled = await clientB.GetAsync("/api/platform/overview");
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.True(throttled.Headers.TryGetValues("Retry-After", out _));
    }

    [Fact]
    public async Task LiveRedis_DisconnectMidOperation_Returns503_AndRecoversOnReconnectWithoutRestart()
    {
        var redisParts = _redisFixture.ConnectionString.Split(',')[0].Split(':');
        var targetHost = redisParts[0];
        var targetPort = redisParts.Length > 1 && int.TryParse(redisParts[1], out var p) ? p : 6379;

        using var proxy = new TcpRelayProxy(targetHost, targetPort);
        proxy.Start();

        var conn = BuildSecureRedisConnectionString(
            $"127.0.0.1:{proxy.Port}",
            "abortConnect=false",
            "connectTimeout=500",
            "syncTimeout=500",
            "asyncTimeout=500");
        await using var factory = CreateProductionRedisFactory(conn, permitLimit: 20);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Wait briefly for initial Redis connection through proxy
        var limiter = (RedisAccountRateLimiter)factory.Services.GetRequiredService<IAccountRateLimiter>();
        for (var i = 0; i < 20 && !limiter.IsConnected; i++)
        {
            await Task.Delay(100);
        }
        Assert.True(limiter.IsConnected, "Expected RedisAccountRateLimiter to connect through local TCP proxy.");

        // Scenario A: Normal operation
        using (var okResp = await client.GetAsync($"/api/stores/ok-{Guid.NewGuid():N}/catalog/products"))
        {
            Assert.Equal(HttpStatusCode.NotFound, okResp.StatusCode);
        }

        // Scenario C: Interrupt Redis connectivity -> sensitive auth endpoint must fail closed with HTTP 503,
        // while public catalog GET enters Controlled Degraded Mode (no 503 outage).
        proxy.StopAndDropConnections();
        for (var i = 0; i < 20 && limiter.IsConnected; i++)
        {
            await Task.Delay(100);
        }

        using (var disconnectedAuthResp = await client.PostAsJsonAsync($"/api/stores/down-{Guid.NewGuid():N}/auth/login", new { email = "a@b.c", password = "Password123456789!" }))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, disconnectedAuthResp.StatusCode);
            var json = await disconnectedAuthResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("rate_limit_unavailable", json.GetProperty("code").GetString());
        }

        using (var disconnectedCatalogResp = await client.GetAsync($"/api/stores/down-{Guid.NewGuid():N}/catalog/products"))
        {
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, disconnectedCatalogResp.StatusCode);
        }

        // Scenario D: Restore Redis -> recovers without restarting the API host
        proxy.Start();
        var recovered = false;
        for (var i = 0; i < 40; i++)
        {
            if (limiter.IsConnected)
            {
                using var probe = await client.PostAsJsonAsync($"/api/stores/rec-{Guid.NewGuid():N}/auth/login", new { email = "a@b.c", password = "Password123456789!" });
                if (probe.StatusCode != HttpStatusCode.ServiceUnavailable)
                {
                    recovered = true;
                    break;
                }
            }
            await Task.Delay(250);
        }
        Assert.True(recovered, "Expected API rate limiter to recover automatically after Redis reconnect without restart.");
    }

    [Fact]
    public async Task LiveRedis_UnavailableRedisEndpoint_FailsClosedWith503()
    {
        // Silent blackhole TCP listener accepts connections but never responds to Redis commands
        using var blackhole = new TcpListener(IPAddress.Loopback, 0);
        blackhole.Start();
        var port = ((IPEndPoint)blackhole.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource();
        var acceptTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    var clientSocket = await blackhole.AcceptTcpClientAsync(cts.Token);
                    _ = Task.Run(async () =>
                    {
                        using (clientSocket)
                        {
                            await Task.Delay(5_000, cts.Token);
                        }
                    }, cts.Token);
                }
                catch
                {
                    break;
                }
            }
        });

        var conn = BuildSecureRedisConnectionString(
            $"127.0.0.1:{port}",
            "abortConnect=false",
            "connectTimeout=300",
            "syncTimeout=300",
            "asyncTimeout=300");
        await using var factory = CreateProductionRedisFactory(conn, permitLimit: 10);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using var resp = await client.PostAsJsonAsync($"/api/stores/timeout-{Guid.NewGuid():N}/auth/login", new { email = "a@b.c", password = "Password123456789!" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("rate_limit_unavailable", json.GetProperty("code").GetString());

        cts.Cancel();
        blackhole.Stop();
        await acceptTask;
    }

    private string BuildSecureRedisConnectionString(string endpoint, params string[] overrides)
    {
        var secureOptions = _redisFixture.ConnectionString
            .Split(',')
            .Skip(1)
            .Where(option =>
                !option.StartsWith("abortConnect=", StringComparison.OrdinalIgnoreCase) &&
                !option.StartsWith("connectTimeout=", StringComparison.OrdinalIgnoreCase) &&
                !option.StartsWith("syncTimeout=", StringComparison.OrdinalIgnoreCase) &&
                !option.StartsWith("asyncTimeout=", StringComparison.OrdinalIgnoreCase));

        return string.Join(",", new[] { endpoint }.Concat(secureOptions).Concat(overrides));
    }

    private sealed class TcpRelayProxy : IDisposable
    {
        private readonly string _targetHost;
        private readonly int _targetPort;
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;
        private readonly List<TcpClient> _activeClients = [];
        private readonly object _lock = new();

        public int Port { get; private set; }

        public TcpRelayProxy(string targetHost, int targetPort)
        {
            _targetHost = targetHost;
            _targetPort = targetPort;
        }

        public void Start()
        {
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Loopback, Port);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            var token = _cts.Token;
            var listener = _listener;

            _ = Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        var incoming = await listener.AcceptTcpClientAsync(token);
                        var outgoing = new TcpClient();
                        await outgoing.ConnectAsync(_targetHost, _targetPort, token);
                        lock (_lock)
                        {
                            _activeClients.Add(incoming);
                            _activeClients.Add(outgoing);
                        }
                        _ = RelayAsync(incoming.GetStream(), outgoing.GetStream(), token);
                        _ = RelayAsync(outgoing.GetStream(), incoming.GetStream(), token);
                    }
                    catch
                    {
                        break;
                    }
                }
            }, token);
        }

        private static async Task RelayAsync(NetworkStream src, NetworkStream dst, CancellationToken ct)
        {
            var buf = new byte[4096];
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var read = await src.ReadAsync(buf, ct);
                    if (read <= 0) break;
                    await dst.WriteAsync(buf.AsMemory(0, read), ct);
                }
            }
            catch
            {
                // Connection closed
            }
        }

        public void StopAndDropConnections()
        {
            _cts?.Cancel();
            _listener?.Stop();
            lock (_lock)
            {
                foreach (var c in _activeClients)
                {
                    try { c.Dispose(); } catch { }
                }
                _activeClients.Clear();
            }
        }

        public void Dispose() => StopAndDropConnections();
    }
}
