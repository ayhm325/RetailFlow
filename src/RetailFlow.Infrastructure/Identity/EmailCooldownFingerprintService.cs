using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

internal sealed class EmailCooldownFingerprintService
{
    private static readonly byte[] DevelopmentFallbackKey = SHA512.HashData(
        Encoding.UTF8.GetBytes("RetailFlow.EmailCooldown.DevelopmentFallback.v1.DoNotUseInProduction"));

    private readonly byte[] _hmacKey;

    public EmailCooldownFingerprintService(
        IOptions<EmailCooldownOptions> options,
        IHostEnvironment environment,
        ILogger<EmailCooldownFingerprintService> logger)
    {
        var raw = options.Value.FingerprintKeyBase64;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "EmailCooldown:FingerprintKeyBase64 is required outside Development.");
            }

            logger.LogWarning(
                "EmailCooldown:FingerprintKeyBase64 is not configured; using deterministic Development fallback key.");
            _hmacKey = DevelopmentFallbackKey;
            return;
        }

        var decoded = Convert.FromBase64String(raw.Trim());
        if (decoded.Length != 64)
        {
            throw new InvalidOperationException(
                "EmailCooldown:FingerprintKeyBase64 must decode to exactly 64 bytes.");
        }

        _hmacKey = decoded;
    }

    public byte[] ComputeAccountKeyHash(Guid userId)
    {
        var canonical = $"RetailFlow.EmailCooldown.v1|account|{userId:N}";
        return HMACSHA256.HashData(_hmacKey, Encoding.UTF8.GetBytes(canonical));
    }

    public byte[] ComputeRecipientKeyHash(string normalizedEmail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);
        var canonical = $"RetailFlow.EmailCooldown.v1|recipient|{normalizedEmail.Trim().ToUpperInvariant()}";
        return HMACSHA256.HashData(_hmacKey, Encoding.UTF8.GetBytes(canonical));
    }

    public static string BuildAppLockResourceName(
        EmailCooldownPurpose purpose,
        EmailCooldownScope scope,
        byte[] keyHash)
    {
        return $"RetailFlow:EmailCooldown:v1:{purpose}:{scope}:{Convert.ToHexString(keyHash)}";
    }
}
