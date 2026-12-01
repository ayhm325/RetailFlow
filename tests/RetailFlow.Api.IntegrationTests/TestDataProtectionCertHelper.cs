using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RetailFlow.Api.IntegrationTests;

internal static class TestDataProtectionCertHelper
{
    private static readonly Lazy<(string Path, string Password, string Thumbprint)> SharedCert = new(() =>
    {
        const string password = "TestDpCertPass!2026";
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=RetailFlow-Test-DP", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        // Use fixed validity bounds so tests injecting deterministic TimeProvider dates (e.g., 2026-11-29) do not fail as wall-clock time advances.
        var notBefore = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var notAfter = new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var cert = req.CreateSelfSigned(notBefore, notAfter);
        var pfxBytes = cert.Export(X509ContentType.Pfx, password);
        var path = Path.Combine(Path.GetTempPath(), $"rf-shared-dp-{Environment.ProcessId}.pfx");
        File.WriteAllBytes(path, pfxBytes);
        return (path, password, cert.Thumbprint);
    });

    public static readonly string TestEmailCooldownKeyBase64 =
        Convert.ToBase64String(Enumerable.Repeat((byte)0x5A, 64).ToArray());

    public static void ApplyTestCertificate(IDictionary<string, string?> config)
    {
        var (path, password, thumbprint) = SharedCert.Value;
        config["DataProtection:CertificatePath"] = path;
        config["DataProtection:CertificatePassword"] = password;
        config["DataProtection:CertificateThumbprint"] = thumbprint;
        config.TryAdd("EmailCooldown:FingerprintKeyBase64", TestEmailCooldownKeyBase64);
    }
}
