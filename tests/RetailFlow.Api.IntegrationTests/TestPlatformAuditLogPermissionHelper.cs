using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using RetailFlow.Api.Hosting;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Test-only helper for non-Development integration test hosts that connect with owner-privileged
/// disposable LocalDB credentials (RetailFlowTest_*) rather than retailflow_app on RetailFlowProduct.
/// Mirrors TestRedisConfigurationHelper. Never referenced by Product Host source code.
/// </summary>
internal static class TestPlatformAuditLogPermissionHelper
{
    public static void UseAuthorizedGateForTestOnly(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            var monitorDescriptor = services.FirstOrDefault(
                d => d.ServiceType == typeof(IHostedService) &&
                     d.ImplementationType == typeof(PlatformAuditLogPermissionMonitorService));
            if (monitorDescriptor is not null)
            {
                services.Remove(monitorDescriptor);
            }

            services.AddSingleton(_ =>
            {
                var state = new PlatformAuditLogPermissionGateState();
                state.Update(
                    new PlatformAuditLogPermissionVerificationResult(
                        IsValid: true,
                        Reason: "Test-only authorized permission gate."),
                    DateTimeOffset.MaxValue);
                return state;
            });

            services.PostConfigure<HealthCheckServiceOptions>(options =>
            {
                var reg = options.Registrations.FirstOrDefault(r => r.Name == "platform_audit_log_permissions");
                if (reg is not null)
                {
                    options.Registrations.Remove(reg);
                }
            });
        });
    }
}
