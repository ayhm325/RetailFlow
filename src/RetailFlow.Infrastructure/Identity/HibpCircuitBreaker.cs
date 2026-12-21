namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Shared process-local circuit breaker for the HIBP range lookup dependency.
/// State is singleton-scoped because the typed HttpClient checker itself is transient.
/// </summary>
public sealed class HibpCircuitBreaker
{
    public const int FailureThreshold = 3;
    public const int OpenDurationSeconds = 30;
    public static readonly TimeSpan OpenDuration = TimeSpan.FromSeconds(OpenDurationSeconds);

    private readonly object _gate = new();
    private readonly TimeProvider _timeProvider;
    private int _consecutiveFailures;
    private DateTimeOffset? _openedAtUtc;
    private bool _halfOpenProbeInFlight;

    public HibpCircuitBreaker(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public bool TryAcquirePermit(out bool isHalfOpenProbe)
    {
        lock (_gate)
        {
            isHalfOpenProbe = false;
            if (_openedAtUtc is null)
            {
                return true;
            }

            if (_timeProvider.GetUtcNow() < _openedAtUtc.Value.Add(OpenDuration))
            {
                return false;
            }

            if (_halfOpenProbeInFlight)
            {
                return false;
            }

            _halfOpenProbeInFlight = true;
            isHalfOpenProbe = true;
            return true;
        }
    }

    /// <returns>true only when this failure transitions the circuit into the open state.</returns>
    public bool RecordFailure(bool isHalfOpenProbe)
    {
        lock (_gate)
        {
            if (isHalfOpenProbe)
            {
                if (!_halfOpenProbeInFlight)
                {
                    return false;
                }

                OpenCircuit();
                return true;
            }

            // Ignore late results from requests that began before another request opened the circuit.
            if (_openedAtUtc is not null)
            {
                return false;
            }

            _consecutiveFailures++;
            if (_consecutiveFailures < FailureThreshold)
            {
                return false;
            }

            OpenCircuit();
            return true;
        }
    }

    public void RecordSuccess(bool isHalfOpenProbe)
    {
        lock (_gate)
        {
            if (isHalfOpenProbe)
            {
                if (!_halfOpenProbeInFlight)
                {
                    return;
                }

                _openedAtUtc = null;
                _halfOpenProbeInFlight = false;
                _consecutiveFailures = 0;
                return;
            }

            // Do not let an old in-flight request close a circuit opened by newer failures.
            if (_openedAtUtc is null)
            {
                _consecutiveFailures = 0;
            }
        }
    }

    /// <summary>
    /// Releases a half-open probe when the caller cancels or an unexpected local failure occurs.
    /// Caller cancellation is not an upstream failure and must not trip the breaker.
    /// </summary>
    public void AbandonProbe(bool isHalfOpenProbe)
    {
        if (!isHalfOpenProbe)
        {
            return;
        }

        lock (_gate)
        {
            _halfOpenProbeInFlight = false;
        }
    }

    private void OpenCircuit()
    {
        _openedAtUtc = _timeProvider.GetUtcNow();
        _consecutiveFailures = FailureThreshold;
        _halfOpenProbeInFlight = false;
    }
}
