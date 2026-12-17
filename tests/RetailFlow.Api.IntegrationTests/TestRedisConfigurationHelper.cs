using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Test-only helper for non-Development integration test hosts that require valid Redis
/// configuration or an explicit in-memory test double in environments without a live Redis server.
/// Never referenced by Product Host source code.
/// </summary>
internal static class TestRedisConfigurationHelper
{
    public const string TestRedisConnectionString = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false";

    public static readonly string TestHmacKeyBase64 =
        Convert.ToBase64String(Enumerable.Repeat((byte)0x5B, 64).ToArray());

    public static void ApplyTestRedisConfig(IDictionary<string, string?> config)
    {
        config.TryAdd("RateLimiting:RedisConnectionString", TestRedisConnectionString);
        config.TryAdd("RateLimiting:HmacKeyBase64", TestHmacKeyBase64);
    }

    public static void UseInMemoryRateLimiterForTestOnly(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAccountRateLimiter>();
            services.AddSingleton<IAccountRateLimiter, InMemoryAccountRateLimiter>();
            services.PostConfigure<HealthCheckServiceOptions>(options =>
            {
                var redisReg = options.Registrations.FirstOrDefault(r => r.Name == "redis_rate_limiter");
                if (redisReg is not null)
                {
                    options.Registrations.Remove(redisReg);
                }
            });
        });
    }
}
