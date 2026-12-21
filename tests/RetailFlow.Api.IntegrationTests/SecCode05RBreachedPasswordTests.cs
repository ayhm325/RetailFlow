using System.Net;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class SecCode05RBreachedPasswordTests
{
    private sealed class FakeOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastPrefixPath { get; private set; }
        public bool HadAddPaddingHeader { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastPrefixPath = request.RequestUri?.AbsolutePath;
            HadAddPaddingHeader = request.Headers.TryGetValues("Add-Padding", out var vals) && vals.Contains("true");
            return handler(request, cancellationToken);
        }
    }

    private static HibpCompromisedPasswordChecker CreateChecker(
        StubHttpMessageHandler handler,
        bool enabled = true,
        int timeoutMs = 3000,
        HibpCircuitBreaker? circuitBreaker = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.pwnedpasswords.com/") };
        var opts = new FakeOptionsMonitor<BreachedPasswordOptions>(new BreachedPasswordOptions
        {
            Enabled = enabled,
            TimeoutMilliseconds = timeoutMs
        });
        return new HibpCompromisedPasswordChecker(
            http,
            opts,
            NullLogger<HibpCompromisedPasswordChecker>.Instance,
            circuitBreaker);
    }

    [Fact]
    public async Task HibpChecker_KnownBreachedPassword_SendsPrefixAndPadding_ReturnsCompromised()
    {
        const string candidate = "Unique-Test-Passphrase-2026!";
#pragma warning disable CA5350
        var hex = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(candidate)));
#pragma warning restore CA5350
        var prefix = hex[..5];
        var suffix = hex[5..];

        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($"00000000000000000000000000000000000:0\n{suffix}:42\n")
        }));

        var checker = CreateChecker(handler);
        var outcome = await checker.CheckAsync(candidate);

        Assert.Equal(CompromisedPasswordCheckOutcome.Compromised, outcome);
        Assert.Equal($"/range/{prefix}", handler.LastPrefixPath);
        Assert.True(handler.HadAddPaddingHeader);
    }

    [Fact]
    public async Task HibpChecker_ZeroCountPaddedMatch_ReturnsNotCompromised()
    {
        const string candidate = "Safe-Unique-Passphrase-2026!";
#pragma warning disable CA5350
        var hex = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(candidate)));
#pragma warning restore CA5350
        var suffix = hex[5..];

        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($"{suffix}:0\nAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA:5\n")
        }));

        var checker = CreateChecker(handler);
        var outcome = await checker.CheckAsync(candidate);

        Assert.Equal(CompromisedPasswordCheckOutcome.NotCompromised, outcome);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "unavailable")]
    [InlineData(HttpStatusCode.OK, "malformed-line-without-colon")]
    [InlineData(HttpStatusCode.OK, "NOTHEX:0")]
    [InlineData(HttpStatusCode.OK, "")]
    public async Task HibpChecker_UpstreamFailureOrMalformedBody_FailsClosedAsServiceUnavailable(HttpStatusCode status, string body)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body)
        }));

        var checker = CreateChecker(handler);
        var outcome = await checker.CheckAsync("Any-Valid-Passphrase-2026!");

        Assert.Equal(CompromisedPasswordCheckOutcome.ServiceUnavailable, outcome);
    }

    [Fact]
    public async Task HibpChecker_Timeout_FailsClosedAsServiceUnavailable()
    {
        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var checker = CreateChecker(handler, timeoutMs: 250);
        var outcome = await checker.CheckAsync("Any-Valid-Passphrase-2026!");

        Assert.Equal(CompromisedPasswordCheckOutcome.ServiceUnavailable, outcome);
    }

    private sealed class ManualTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan duration) => _utcNow = _utcNow.Add(duration);
    }

    [Fact]
    public async Task HibpChecker_OpensAfterThreeConsecutiveFailures_AndClosesAfterSuccessfulHalfOpenProbe()
    {
        var now = new ManualTimeProvider(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));
        var breaker = new HibpCircuitBreaker(now);
        var calls = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            calls++;
            return Task.FromResult(calls <= HibpCircuitBreaker.FailureThreshold
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA:0\n")
                });
        });
        var checker = CreateChecker(handler, circuitBreaker: breaker);

        for (var i = 0; i < HibpCircuitBreaker.FailureThreshold; i++)
        {
            Assert.Equal(
                CompromisedPasswordCheckOutcome.ServiceUnavailable,
                await checker.CheckAsync("Circuit-Breaker-Test-Passphrase-2026!"));
        }

        Assert.Equal(HibpCircuitBreaker.FailureThreshold, calls);

        // Requests are rejected locally while the circuit is open; no upstream traffic is generated.
        Assert.Equal(
            CompromisedPasswordCheckOutcome.ServiceUnavailable,
            await checker.CheckAsync("Circuit-Breaker-Test-Passphrase-2026!"));
        Assert.Equal(HibpCircuitBreaker.FailureThreshold, calls);

        now.Advance(HibpCircuitBreaker.OpenDuration);
        Assert.Equal(
            CompromisedPasswordCheckOutcome.NotCompromised,
            await checker.CheckAsync("Circuit-Breaker-Test-Passphrase-2026!"));
        Assert.Equal(HibpCircuitBreaker.FailureThreshold + 1, calls);

        // A successful half-open probe closes the circuit and normal lookups resume.
        Assert.Equal(
            CompromisedPasswordCheckOutcome.NotCompromised,
            await checker.CheckAsync("Circuit-Breaker-Test-Passphrase-2026!"));
        Assert.Equal(HibpCircuitBreaker.FailureThreshold + 2, calls);
    }

    [Fact]
    public async Task HibpChecker_AllowsOnlyOneConcurrentHalfOpenProbe()
    {
        var now = new ManualTimeProvider(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));
        var breaker = new HibpCircuitBreaker(now);
        var calls = 0;
        var probeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseProbe = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new StubHttpMessageHandler(async (_, _) =>
        {
            calls++;
            if (calls <= HibpCircuitBreaker.FailureThreshold)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            probeStarted.TrySetResult();
            return await releaseProbe.Task;
        });
        var checker = CreateChecker(handler, circuitBreaker: breaker);

        for (var i = 0; i < HibpCircuitBreaker.FailureThreshold; i++)
        {
            await checker.CheckAsync("Circuit-Half-Open-Test-Passphrase-2026!");
        }

        now.Advance(HibpCircuitBreaker.OpenDuration);
        var probeTask = checker.CheckAsync("Circuit-Half-Open-Test-Passphrase-2026!");
        await probeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var rejected = await checker.CheckAsync("Circuit-Half-Open-Test-Passphrase-2026!");
        Assert.Equal(CompromisedPasswordCheckOutcome.ServiceUnavailable, rejected);
        Assert.Equal(HibpCircuitBreaker.FailureThreshold + 1, calls);

        releaseProbe.TrySetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA:0\n")
        });
        Assert.Equal(CompromisedPasswordCheckOutcome.NotCompromised, await probeTask);
    }

    [Fact]
    public async Task PasswordValidator_CountsUnicodeRunes_AndRejectsCompromisedOrUnavailable()
    {
        // 14 emojis = 28 UTF-16 chars, but only 14 Unicode Code Points (Runes) -> MUST reject as PasswordTooShort!
        var fourteenEmojis = string.Concat(Enumerable.Repeat("🔒", 14));
        var user = new RetailFlowIdentityUser { Id = Guid.NewGuid(), Email = "u@retailflow.test" };

        var okHandler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA:0\n")
        }));
        var validator = new RetailFlowPasswordValidator(NullLogger<RetailFlowPasswordValidator>.Instance, CreateChecker(okHandler));

        var shortRes = await validator.ValidateAsync(null!, user, fourteenEmojis);
        Assert.False(shortRes.Succeeded);
        Assert.Contains(shortRes.Errors, e => e.Code == "PasswordTooShort");

        // 15 emojis = 15 Unicode Code Points -> accepted when not compromised
        var fifteenEmojis = string.Concat(Enumerable.Repeat("🔒", 15));
        var okRes = await validator.ValidateAsync(null!, user, fifteenEmojis);
        Assert.True(okRes.Succeeded);

        // Upstream unavailable -> fails closed with PasswordScreeningUnavailable
        var failHandler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var failValidator = new RetailFlowPasswordValidator(NullLogger<RetailFlowPasswordValidator>.Instance, CreateChecker(failHandler));
        var unavailRes = await failValidator.ValidateAsync(null!, user, fifteenEmojis);
        Assert.False(unavailRes.Succeeded);
        Assert.Contains(unavailRes.Errors, e => e.Code == "PasswordScreeningUnavailable");
    }

    [Fact]
    public async Task PasswordValidator_Enforces128CodePointMaximum_AndNormalizesNfcBeforeHibp()
    {
        var user = new RetailFlowIdentityUser { Id = Guid.NewGuid(), Email = "unicode@retailflow.test" };
        var okHandler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA:0\n")
        }));
        var validator = new RetailFlowPasswordValidator(NullLogger<RetailFlowPasswordValidator>.Instance, CreateChecker(okHandler));

        // 128 supplementary Unicode code points (256 UTF-16 chars) -> MUST be accepted
        var max128Runes = string.Concat(Enumerable.Repeat("🔒", 128));
        var maxRes = await validator.ValidateAsync(null!, user, max128Runes);
        Assert.True(maxRes.Succeeded);

        // 129 Unicode code points -> MUST be rejected
        var over129Runes = max128Runes + "A";
        var overRes = await validator.ValidateAsync(null!, user, over129Runes);
        Assert.False(overRes.Succeeded);
        Assert.Contains(overRes.Errors, e => e.Code == "PasswordTooLong");

        // Decomposed NFD vs Composed NFC must evaluate identical HIBP prefix
        var nfc = "caf\u00E9-passphrase-2026!";
        var nfd = "cafe\u0301-passphrase-2026!";
        await validator.ValidateAsync(null!, user, nfc);
        var nfcPath = okHandler.LastPrefixPath;
        await validator.ValidateAsync(null!, user, nfd);
        var nfdPath = okHandler.LastPrefixPath;
        Assert.Equal(nfcPath, nfdPath);
    }

    [Fact]
    public void PasswordHasher_LegacyUnnormalizedV1Hash_VerifiesAndRequestsRehash()
    {
        var hasher = new RetailFlowPasswordHasher();
        var user = new RetailFlowIdentityUser { Id = Guid.NewGuid(), Email = "legacy@retailflow.test" };

        // Simulate legacy v1 hash created from NFD (un-normalized) password
        var nfdPassword = "cafe\u0301-legacy-passphrase-2026!";
        var nfcPassword = nfdPassword.Normalize(NormalizationForm.FormC);
        Assert.NotEqual(nfdPassword, nfcPassword);

        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(nfdPassword, salt, 310_000, HashAlgorithmName.SHA256, 32);
        var legacyHash = $"v1.310000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";

        var result = hasher.VerifyHashedPassword(user, legacyHash, nfdPassword);
        Assert.Equal(Microsoft.AspNetCore.Identity.PasswordVerificationResult.SuccessRehashNeeded, result);
    }
}
