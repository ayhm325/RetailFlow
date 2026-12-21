# ADR-017: HIBP Password Screening Circuit Breaker

**Status:** Proposed  
**Previous ID:** `ADR-013` *(renumbered 2026-12-22 to resolve collision with accepted `ADR-013-Per-Item-Stock-Count-Lock-and-Observation.md`)*  
**Date:** 2026-12-21  
**Owner / Approver:** Project Owner

## Context

The HIBP Pwned Passwords Range API is called during password validation. The existing checker uses the k-Anonymity range contract (only the first five SHA-1 hexadecimal characters are sent, with `Add-Padding: true`), a bounded request timeout, and fail-closed behavior (`ServiceUnavailable`) when the upstream cannot be trusted.

Without a circuit breaker, each signup/password-change request can continue to wait for the HIBP timeout during a sustained DNS, TLS, network, or provider outage. The typed `HttpClient` checker is transient, so breaker state must live in a shared singleton rather than in a checker instance.

## Decision Drivers

- Keep password screening fail-closed.
- Avoid repeated upstream requests while HIBP is unavailable.
- Do not disclose passwords, hash prefixes/suffixes, or account identifiers in telemetry.
- Permit a controlled recovery probe after a bounded cooldown.
- Preserve caller cancellation semantics.
- Avoid adding a new runtime package or lockfile change for a narrowly scoped state machine.

## Options Considered

1. **Custom process-local state machine.** A singleton lock-protected breaker with Closed/Open/Half-Open states, deterministic `TimeProvider`, bounded failure threshold, cooldown, and one Half-Open probe. No new package.
2. **Microsoft.Extensions.Http.Resilience / Polly pipeline.** Use the supported .NET HTTP resilience handler and configure a circuit breaker. This is a standard choice for general-purpose outgoing HTTP resilience, but this dependency requires package/lockfile changes and must be configured carefully so retries do not obscure the existing fail-closed password-screening behavior.
3. **No circuit breaker.** Retain the current bounded timeout and rely on each caller to wait for the dependency timeout. This provides no fail-fast behavior during sustained outages.

## Proposed Policy

- Three consecutive upstream failures open the circuit.
- Open duration: 30 seconds.
- Exactly one Half-Open request is permitted after the open duration.
- Successful valid response closes the circuit and clears the failure count.
- Failed or malformed response during Half-Open reopens the circuit for another 30 seconds.
- Caller cancellation is propagated and is not counted as an upstream dependency failure; a cancelled Half-Open probe releases the probe slot.
- While Open or while another Half-Open probe is in flight, requests return the existing `ServiceUnavailable` outcome without contacting HIBP.
- The API maps password-screening unavailability to HTTP 503 and returns `Retry-After: 30`.
- No automatic retry is performed by the checker.

## Consequences & Risks

- State is process-local. Each replica has its own breaker and may perform one recovery probe after cooldown. Metrics must retain the service-instance resource dimension.
- Thresholds are starting values, not production-tuned SLOs. Review them with real HIBP failure/latency data.
- Fail-closed screening can block new or changed passwords during upstream outage. This is intentional until the product owner approves a different security policy.
- The breaker is deliberately isolated from generic HTTP retry policies; no POST/unsafe operation retry is introduced elsewhere.

## Evidence & Verification

- `CODE:` `HibpCircuitBreaker.cs`, `HibpCompromisedPasswordChecker.cs`, `DependencyInjection.cs`, `RetailFlowExceptionHandler.cs`
- `TEST:` `SecCode05RBreachedPasswordTests` — threshold/open, fast rejection, successful Half-Open recovery, and single concurrent probe.
- `STANDARD:` Microsoft Learn, Build resilient HTTP apps: https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience
- `STANDARD:` Microsoft Learn, Implementing the Circuit Breaker pattern: https://learn.microsoft.com/en-us/dotnet/standard/microservices-architecture/implement-resilient-applications/implement-circuit-breaker-pattern
- `STANDARD:` HIBP Pwned Passwords API v3: https://haveibeenpwned.com/API/v3#PwnedPasswords
