using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Telemetry;

namespace RetailFlow.Infrastructure.Identity;

public sealed class BreachedPasswordOptions
{
    public bool Enabled { get; set; }
    public string BaseAddress { get; set; } = "https://api.pwnedpasswords.com/";
    public int TimeoutMilliseconds { get; set; } = 5000;
}

/// <summary>
/// Checks passwords against Have I Been Pwned Pwned Passwords Range API v3 using k-Anonymity
/// (5-char SHA-1 prefix only + Add-Padding: true). SHA-1 is used solely for k-Anonymity range lookup,
/// never for password storage. Fails closed (ServiceUnavailable) when enabled and upstream fails.
/// </summary>
public sealed class HibpCompromisedPasswordChecker : ICompromisedPasswordChecker
{
    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<BreachedPasswordOptions> _options;
    private readonly ILogger<HibpCompromisedPasswordChecker> _logger;
    private readonly HibpCircuitBreaker _circuitBreaker;

    public HibpCompromisedPasswordChecker(
        HttpClient httpClient,
        IOptionsMonitor<BreachedPasswordOptions> options,
        ILogger<HibpCompromisedPasswordChecker> logger,
        HibpCircuitBreaker? circuitBreaker = null)
    {
        _httpClient = httpClient;
        _options = options;
        _logger = logger;
        _circuitBreaker = circuitBreaker ?? new HibpCircuitBreaker(TimeProvider.System);
    }

    public async Task<CompromisedPasswordCheckOutcome> CheckAsync(
        string normalizedPassword,
        CancellationToken cancellationToken = default)
    {
        var current = _options.CurrentValue;
        if (!current.Enabled)
        {
            return CompromisedPasswordCheckOutcome.NotCompromised;
        }

        if (string.IsNullOrEmpty(normalizedPassword))
        {
            return CompromisedPasswordCheckOutcome.NotCompromised;
        }

#pragma warning disable CA5350 // SHA-1 is required exclusively by the HIBP k-Anonymity Range API v3 protocol, not for password storage.
        var sha1Hex = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(normalizedPassword)));
#pragma warning restore CA5350
        var prefix = sha1Hex[..5];
        var suffix = sha1Hex[5..];

        if (!_circuitBreaker.TryAcquirePermit(out var isHalfOpenProbe))
        {
            RetailFlowInfrastructureTelemetry.HibpCircuitOpenRejections.Add(1);
            return CompromisedPasswordCheckOutcome.ServiceUnavailable;
        }

        var outcomeRecorded = false;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(Math.Clamp(current.TimeoutMilliseconds, 250, 15000)));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"range/{prefix}");
            request.Headers.Add("Add-Padding", "true");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseContentRead,
                timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Audit: BreachedPasswordLookupFailed StatusCode={StatusCode}", (int)response.StatusCode);
                outcomeRecorded = true;
                return RecordFailure("http_status", isHalfOpenProbe);
            }

            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            if (string.IsNullOrWhiteSpace(body))
            {
                _logger.LogWarning("Audit: BreachedPasswordLookupEmptyResponse");
                outcomeRecorded = true;
                return RecordFailure("empty_response", isHalfOpenProbe);
            }

            var validLines = 0;
            var compromised = false;
            using var reader = new StringReader(body);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var colonIndex = line.IndexOf(':');
                if (colonIndex <= 0 || colonIndex == line.Length - 1)
                {
                    _logger.LogWarning("Audit: BreachedPasswordLookupMalformedResponse");
                    outcomeRecorded = true;
                    return RecordFailure("malformed_response", isHalfOpenProbe);
                }

                var lineSuffix = line[..colonIndex].Trim();
                if (!IsValidSha1Suffix(lineSuffix))
                {
                    _logger.LogWarning("Audit: BreachedPasswordLookupMalformedSuffix");
                    outcomeRecorded = true;
                    return RecordFailure("malformed_suffix", isHalfOpenProbe);
                }

                if (!int.TryParse(line[(colonIndex + 1)..].Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var count) || count < 0)
                {
                    _logger.LogWarning("Audit: BreachedPasswordLookupMalformedCount");
                    outcomeRecorded = true;
                    return RecordFailure("malformed_count", isHalfOpenProbe);
                }

                validLines++;
                if (count > 0 && string.Equals(lineSuffix, suffix, StringComparison.OrdinalIgnoreCase))
                {
                    compromised = true;
                }
            }

            if (validLines == 0)
            {
                _logger.LogWarning("Audit: BreachedPasswordLookupEmptyResponse");
                outcomeRecorded = true;
                return RecordFailure("empty_response", isHalfOpenProbe);
            }

            _circuitBreaker.RecordSuccess(isHalfOpenProbe);
            outcomeRecorded = true;
            return compromised
                ? CompromisedPasswordCheckOutcome.Compromised
                : CompromisedPasswordCheckOutcome.NotCompromised;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A disconnected/cancelled client is not evidence that HIBP is unhealthy.
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Audit: BreachedPasswordLookupTimedOut");
            outcomeRecorded = true;
            return RecordFailure("timeout", isHalfOpenProbe);
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Audit: BreachedPasswordLookupNetworkError");
            outcomeRecorded = true;
            return RecordFailure("network", isHalfOpenProbe);
        }
        finally
        {
            if (!outcomeRecorded)
            {
                _circuitBreaker.AbandonProbe(isHalfOpenProbe);
            }
        }
    }

    private static bool IsValidSha1Suffix(string value)
    {
        if (value.Length != 35)
        {
            return false;
        }

        foreach (var character in value)
        {
            var isHexDigit = character is >= '0' and <= '9'
                or >= 'A' and <= 'F'
                or >= 'a' and <= 'f';
            if (!isHexDigit)
            {
                return false;
            }
        }

        return true;
    }

    private CompromisedPasswordCheckOutcome RecordFailure(string reason, bool isHalfOpenProbe)
    {
        RetailFlowInfrastructureTelemetry.HibpLookupFailures.Add(
            1,
            new KeyValuePair<string, object?>("reason", reason));

        if (_circuitBreaker.RecordFailure(isHalfOpenProbe))
        {
            RetailFlowInfrastructureTelemetry.HibpCircuitOpened.Add(1);
            _logger.LogWarning(
                "Audit: BreachedPasswordCircuitOpened FailureThreshold={FailureThreshold} OpenDurationSeconds={OpenDurationSeconds}",
                HibpCircuitBreaker.FailureThreshold,
                HibpCircuitBreaker.OpenDurationSeconds);
        }

        return CompromisedPasswordCheckOutcome.ServiceUnavailable;
    }
}
