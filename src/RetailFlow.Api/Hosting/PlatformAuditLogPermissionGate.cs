using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Configuration for the runtime dbo.PlatformAuditLogs append-only permission gate (RF-STORE-OWNERSHIP-01 / D-04).
/// </summary>
public sealed class PlatformAuditLogPermissionOptions
{
    public const string SectionName = "PlatformAuditLogPermissions";

    public const int DefaultVerificationIntervalSeconds = 15;
    public const int MinVerificationIntervalSeconds = 1;
    public const int MaxVerificationIntervalSeconds = 60;

    /// <summary>
    /// Enforces SELECT=1, INSERT=1, UPDATE=0, DELETE=0 on dbo.PlatformAuditLogs using the runtime SQL identity.
    /// Defaults to false only in Development when omitted from configuration. Cannot be disabled outside Development.
    /// </summary>
    public bool RequireAppendOnlyPermissions { get; set; } = true;

    /// <summary>
    /// Expected active database name verified via DB_NAME(). Defaults to RetailFlowProduct in Production.
    /// </summary>
    public string? ExpectedDatabaseName { get; set; }

    /// <summary>
    /// Background re-verification interval in seconds (bounded to 1..60 outside Development to prevent indefinite caching).
    /// </summary>
    public int VerificationIntervalSeconds { get; set; } = DefaultVerificationIntervalSeconds;
}

/// <summary>
/// Prevents disabling append-only audit-log permission verification or setting unsafe intervals outside Development.
/// </summary>
public sealed class PlatformAuditLogPermissionOptionsValidator(IHostEnvironment environment)
    : IValidateOptions<PlatformAuditLogPermissionOptions>
{
    public ValidateOptionsResult Validate(string? name, PlatformAuditLogPermissionOptions options)
    {
        if (!environment.IsDevelopment() && !options.RequireAppendOnlyPermissions)
        {
            return ValidateOptionsResult.Fail(
                "PlatformAuditLogPermissions:RequireAppendOnlyPermissions cannot be disabled outside Development.");
        }

        if (options.ExpectedDatabaseName is not null && string.IsNullOrWhiteSpace(options.ExpectedDatabaseName))
        {
            return ValidateOptionsResult.Fail(
                "PlatformAuditLogPermissions:ExpectedDatabaseName cannot be empty or whitespace.");
        }

        if (!environment.IsDevelopment() &&
            (options.VerificationIntervalSeconds < PlatformAuditLogPermissionOptions.MinVerificationIntervalSeconds ||
             options.VerificationIntervalSeconds > PlatformAuditLogPermissionOptions.MaxVerificationIntervalSeconds))
        {
            return ValidateOptionsResult.Fail(
                $"PlatformAuditLogPermissions:VerificationIntervalSeconds must be between {PlatformAuditLogPermissionOptions.MinVerificationIntervalSeconds} and {PlatformAuditLogPermissionOptions.MaxVerificationIntervalSeconds} outside Development.");
        }

        return ValidateOptionsResult.Success;
    }
}

public sealed record PlatformAuditLogPermissionVerificationResult(
    bool IsValid,
    string Reason,
    string? DatabaseName = null,
    bool TableExists = false,
    bool CanSelect = false,
    bool CanInsert = false,
    bool CanUpdate = false,
    bool CanDelete = false);

public sealed record PlatformAuditLogPermissionSnapshot(
    long Generation,
    bool HasChecked,
    bool IsAuthorized,
    string Reason,
    DateTimeOffset CheckedAtUtc);

/// <summary>
/// Fail-closed singleton state shared between the live /health/ready probe, background drift monitor,
/// and HTTP traffic-enforcement middleware. Starts unauthorized until live verification succeeds.
/// Uses a monotonic generation counter so older in-flight probes can never overwrite newer results.
/// </summary>
public sealed class PlatformAuditLogPermissionGateState
{
    private long _nextGeneration;
    private PlatformAuditLogPermissionSnapshot _snapshot = new(
        Generation: 0,
        HasChecked: false,
        IsAuthorized: false,
        Reason: "PlatformAuditLogs permission gate has not completed initial verification.",
        CheckedAtUtc: DateTimeOffset.MinValue);

    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public PlatformAuditLogPermissionSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public long CaptureGeneration() => Interlocked.Increment(ref _nextGeneration);

    public void Update(PlatformAuditLogPermissionVerificationResult result, DateTimeOffset checkedAtUtc) =>
        Update(CaptureGeneration(), result, checkedAtUtc);

    public void Update(long generation, PlatformAuditLogPermissionVerificationResult result, DateTimeOffset checkedAtUtc)
    {
        while (true)
        {
            var current = Volatile.Read(ref _snapshot);
            if (generation < current.Generation)
            {
                return;
            }

            var updated = new PlatformAuditLogPermissionSnapshot(
                Generation: generation,
                HasChecked: true,
                IsAuthorized: result.IsValid,
                Reason: result.Reason,
                CheckedAtUtc: checkedAtUtc);

            if (ReferenceEquals(Interlocked.CompareExchange(ref _snapshot, updated, current), current))
            {
                return;
            }
        }
    }

    public void MarkFailure(string reason, DateTimeOffset checkedAtUtc) =>
        MarkFailure(CaptureGeneration(), reason, checkedAtUtc);

    public void MarkFailure(long generation, string reason, DateTimeOffset checkedAtUtc)
    {
        while (true)
        {
            var current = Volatile.Read(ref _snapshot);
            if (generation < current.Generation)
            {
                return;
            }

            var updated = new PlatformAuditLogPermissionSnapshot(
                Generation: generation,
                HasChecked: true,
                IsAuthorized: false,
                Reason: reason,
                CheckedAtUtc: checkedAtUtc);

            if (ReferenceEquals(Interlocked.CompareExchange(ref _snapshot, updated, current), current))
            {
                return;
            }
        }
    }

    public bool IsFreshlyAuthorized(TimeSpan maxAge, DateTimeOffset nowUtc)
    {
        var snap = Snapshot;
        return snap.HasChecked &&
               snap.IsAuthorized &&
               snap.CheckedAtUtc != DateTimeOffset.MinValue &&
               (nowUtc - snap.CheckedAtUtc) <= maxAge;
    }

    internal async Task<bool> WaitForRefreshLockAsync(CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        return true;
    }

    internal void ReleaseRefreshLock() => _refreshLock.Release();
}

/// <summary>
/// Verifies effective runtime SQL permissions on dbo.PlatformAuditLogs using the API's own runtime connection.
/// Never accepts or uses privileged deployment credentials.
/// </summary>
public sealed class PlatformAuditLogPermissionVerifier
{
    private const string VerificationSql = """
        SELECT
            DB_NAME() AS DatabaseName,
            CASE WHEN OBJECT_ID(N'dbo.PlatformAuditLogs', N'U') IS NOT NULL THEN 1 ELSE 0 END AS TableExists,
            COALESCE(HAS_PERMS_BY_NAME(N'dbo.PlatformAuditLogs', N'OBJECT', N'SELECT'), 0) AS CanSelect,
            COALESCE(HAS_PERMS_BY_NAME(N'dbo.PlatformAuditLogs', N'OBJECT', N'INSERT'), 0) AS CanInsert,
            COALESCE(HAS_PERMS_BY_NAME(N'dbo.PlatformAuditLogs', N'OBJECT', N'UPDATE'), 0) AS CanUpdate,
            COALESCE(HAS_PERMS_BY_NAME(N'dbo.PlatformAuditLogs', N'OBJECT', N'DELETE'), 0) AS CanDelete;
        """;

    private readonly RetailFlowDbContext _dbContext;

    public PlatformAuditLogPermissionVerifier(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public static string? ResolveExpectedDatabaseName(
        PlatformAuditLogPermissionOptions options,
        IHostEnvironment environment) =>
        string.IsNullOrWhiteSpace(options.ExpectedDatabaseName)
            ? (environment.IsProduction() ? "RetailFlowProduct" : null)
            : options.ExpectedDatabaseName.Trim();

    public static bool IsEnforcementEnabled(
        PlatformAuditLogPermissionOptions options,
        IHostEnvironment environment) =>
        !(environment.IsDevelopment() && !options.RequireAppendOnlyPermissions);

    public async Task<PlatformAuditLogPermissionVerificationResult> VerifyAsync(
        string? expectedDatabaseName,
        CancellationToken cancellationToken = default)
    {
        if (!_dbContext.Database.IsSqlServer())
        {
            return new PlatformAuditLogPermissionVerificationResult(
                IsValid: false,
                Reason: "PlatformAuditLogs permission verification requires SQL Server.");
        }

        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await _dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandTimeout = 5;
            cmd.CommandType = CommandType.Text;
            cmd.CommandText = VerificationSql;

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new PlatformAuditLogPermissionVerificationResult(
                    IsValid: false,
                    Reason: "Permission verification query returned no rows.");
            }

            var dbName = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
            var tableExists = !reader.IsDBNull(1) && reader.GetInt32(1) == 1;
            var canSelect = !reader.IsDBNull(2) && reader.GetInt32(2) == 1;
            var canInsert = !reader.IsDBNull(3) && reader.GetInt32(3) == 1;
            var canUpdate = !reader.IsDBNull(4) && reader.GetInt32(4) == 1;
            var canDelete = !reader.IsDBNull(5) && reader.GetInt32(5) == 1;

            if (!string.IsNullOrWhiteSpace(expectedDatabaseName) &&
                !string.Equals(dbName, expectedDatabaseName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return new PlatformAuditLogPermissionVerificationResult(
                    false,
                    $"Unexpected active database '{dbName}'; expected '{expectedDatabaseName.Trim()}'.",
                    dbName, tableExists, canSelect, canInsert, canUpdate, canDelete);
            }

            if (!tableExists)
            {
                return new PlatformAuditLogPermissionVerificationResult(
                    false,
                    "Required table dbo.PlatformAuditLogs does not exist.",
                    dbName, false, canSelect, canInsert, canUpdate, canDelete);
            }

            if (!canSelect || !canInsert || canUpdate || canDelete)
            {
                return new PlatformAuditLogPermissionVerificationResult(
                    false,
                    $"Invalid dbo.PlatformAuditLogs permissions (SELECT={(canSelect ? 1 : 0)}, INSERT={(canInsert ? 1 : 0)}, UPDATE={(canUpdate ? 1 : 0)}, DELETE={(canDelete ? 1 : 0)}). Required: SELECT=1, INSERT=1, UPDATE=0, DELETE=0.",
                    dbName, tableExists, canSelect, canInsert, canUpdate, canDelete);
            }

            return new PlatformAuditLogPermissionVerificationResult(
                true,
                "dbo.PlatformAuditLogs append-only runtime permissions verified (SELECT=1, INSERT=1, UPDATE=0, DELETE=0).",
                dbName, tableExists, canSelect, canInsert, canUpdate, canDelete);
        }
        finally
        {
            if (shouldClose)
            {
                await _dbContext.Database.CloseConnectionAsync();
            }
        }
    }
}

/// <summary>
/// Live /health/ready gate verifying dbo.PlatformAuditLogs append-only runtime permissions on every probe.
/// Immediately updates the shared traffic-enforcement gate state on both failure/drift and recovery.
/// </summary>
public sealed class PlatformAuditLogPermissionHealthCheck : IHealthCheck
{
    private readonly PlatformAuditLogPermissionVerifier _verifier;
    private readonly PlatformAuditLogPermissionOptions _options;
    private readonly PlatformAuditLogPermissionGateState _gateState;
    private readonly IHostEnvironment _environment;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PlatformAuditLogPermissionHealthCheck> _logger;

    public PlatformAuditLogPermissionHealthCheck(
        PlatformAuditLogPermissionVerifier verifier,
        IOptions<PlatformAuditLogPermissionOptions> options,
        PlatformAuditLogPermissionGateState gateState,
        IHostEnvironment environment,
        TimeProvider timeProvider,
        ILogger<PlatformAuditLogPermissionHealthCheck> logger)
    {
        _verifier = verifier;
        _options = options.Value;
        _gateState = gateState;
        _environment = environment;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (!PlatformAuditLogPermissionVerifier.IsEnforcementEnabled(_options, _environment))
        {
            return HealthCheckResult.Healthy("PlatformAuditLogs append-only permission check disabled in Development.");
        }

        var generation = _gateState.CaptureGeneration();
        try
        {
            var expectedDb = PlatformAuditLogPermissionVerifier.ResolveExpectedDatabaseName(_options, _environment);
            var previousAuthorized = _gateState.Snapshot.IsAuthorized;
            var result = await _verifier.VerifyAsync(expectedDb, cancellationToken);
            _gateState.Update(generation, result, _timeProvider.GetUtcNow());

            if (!result.IsValid)
            {
                _logger.LogWarning(
                    "Audit: PlatformAuditLogPermissionGateFailed Database={Database} TableExists={TableExists} Select={Select} Insert={Insert} Update={Update} Delete={Delete}",
                    result.DatabaseName ?? string.Empty,
                    result.TableExists,
                    result.CanSelect ? 1 : 0,
                    result.CanInsert ? 1 : 0,
                    result.CanUpdate ? 1 : 0,
                    result.CanDelete ? 1 : 0);

                return HealthCheckResult.Unhealthy(result.Reason);
            }

            if (!previousAuthorized)
            {
                _logger.LogInformation(
                    "Audit: PlatformAuditLogPermissionGateRecovered Database={Database}",
                    result.DatabaseName ?? string.Empty);
            }

            return HealthCheckResult.Healthy(result.Reason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _gateState.MarkFailure(generation, "PlatformAuditLogs permission verification failed.", _timeProvider.GetUtcNow());
            _logger.LogWarning(
                "Audit: PlatformAuditLogPermissionGateError ExceptionType={ExceptionType}",
                ex.GetType().Name);
            return HealthCheckResult.Unhealthy("PlatformAuditLogs permission verification failed.");
        }
    }
}

/// <summary>
/// Periodically re-verifies dbo.PlatformAuditLogs runtime permissions so drift is detected and traffic is blocked
/// even when no external load balancer polls /health/ready.
/// </summary>
public sealed class PlatformAuditLogPermissionMonitorService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PlatformAuditLogPermissionOptions _options;
    private readonly PlatformAuditLogPermissionGateState _gateState;
    private readonly IHostEnvironment _environment;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PlatformAuditLogPermissionMonitorService> _logger;

    public PlatformAuditLogPermissionMonitorService(
        IServiceScopeFactory scopeFactory,
        IOptions<PlatformAuditLogPermissionOptions> options,
        PlatformAuditLogPermissionGateState gateState,
        IHostEnvironment environment,
        TimeProvider timeProvider,
        ILogger<PlatformAuditLogPermissionMonitorService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _gateState = gateState;
        _environment = environment;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!PlatformAuditLogPermissionVerifier.IsEnforcementEnabled(_options, _environment))
        {
            return;
        }

        await RunCheckAsync(stoppingToken);

        var intervalSeconds = Math.Clamp(
            _options.VerificationIntervalSeconds,
            PlatformAuditLogPermissionOptions.MinVerificationIntervalSeconds,
            PlatformAuditLogPermissionOptions.MaxVerificationIntervalSeconds);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunCheckAsync(stoppingToken);
        }
    }

    internal async Task RunCheckAsync(CancellationToken cancellationToken)
    {
        var acquired = false;
        long generation = 0;
        try
        {
            acquired = await _gateState.WaitForRefreshLockAsync(cancellationToken);
            generation = _gateState.CaptureGeneration();
            var previousAuthorized = _gateState.Snapshot.IsAuthorized;
            await using var scope = _scopeFactory.CreateAsyncScope();
            var verifier = scope.ServiceProvider.GetRequiredService<PlatformAuditLogPermissionVerifier>();
            var expectedDb = PlatformAuditLogPermissionVerifier.ResolveExpectedDatabaseName(_options, _environment);
            var result = await verifier.VerifyAsync(expectedDb, cancellationToken);
            _gateState.Update(generation, result, _timeProvider.GetUtcNow());

            if (!result.IsValid)
            {
                _logger.LogWarning(
                    "Audit: PlatformAuditLogPermissionMonitorFailed Database={Database} TableExists={TableExists} Select={Select} Insert={Insert} Update={Update} Delete={Delete}",
                    result.DatabaseName ?? string.Empty,
                    result.TableExists,
                    result.CanSelect ? 1 : 0,
                    result.CanInsert ? 1 : 0,
                    result.CanUpdate ? 1 : 0,
                    result.CanDelete ? 1 : 0);
            }
            else if (!previousAuthorized)
            {
                _logger.LogInformation(
                    "Audit: PlatformAuditLogPermissionMonitorRecovered Database={Database}",
                    result.DatabaseName ?? string.Empty);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _gateState.MarkFailure(generation == 0 ? _gateState.CaptureGeneration() : generation, "PlatformAuditLogs permission verification failed.", _timeProvider.GetUtcNow());
            _logger.LogWarning(
                "Audit: PlatformAuditLogPermissionMonitorError ExceptionType={ExceptionType}",
                ex.GetType().Name);
        }
        finally
        {
            if (acquired)
            {
                _gateState.ReleaseRefreshLock();
            }
        }
    }
}

/// <summary>
/// Fail-closed HTTP middleware that rejects all /api/* requests with 503 Service Unavailable whenever the
/// dbo.PlatformAuditLogs append-only permission gate is unauthorized or stale. Ensures actual traffic
/// enforcement even behind proxies (like Nginx) that do not drain on /health/ready.
/// </summary>
public sealed class PlatformAuditLogPermissionEnforcementMiddleware
{
    private readonly RequestDelegate _next;
    private readonly PlatformAuditLogPermissionOptions _options;
    private readonly PlatformAuditLogPermissionGateState _gateState;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostEnvironment _environment;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PlatformAuditLogPermissionEnforcementMiddleware> _logger;

    public PlatformAuditLogPermissionEnforcementMiddleware(
        RequestDelegate next,
        IOptions<PlatformAuditLogPermissionOptions> options,
        PlatformAuditLogPermissionGateState gateState,
        IServiceScopeFactory scopeFactory,
        IHostEnvironment environment,
        TimeProvider timeProvider,
        ILogger<PlatformAuditLogPermissionEnforcementMiddleware> logger)
    {
        _next = next;
        _options = options.Value;
        _gateState = gateState;
        _scopeFactory = scopeFactory;
        _environment = environment;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!PlatformAuditLogPermissionVerifier.IsEnforcementEnabled(_options, _environment) ||
            !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var intervalSeconds = Math.Clamp(
            _options.VerificationIntervalSeconds,
            PlatformAuditLogPermissionOptions.MinVerificationIntervalSeconds,
            PlatformAuditLogPermissionOptions.MaxVerificationIntervalSeconds);
        var maxAge = TimeSpan.FromSeconds(Math.Max(2, intervalSeconds * 2));

        if (!_gateState.IsFreshlyAuthorized(maxAge, _timeProvider.GetUtcNow()))
        {
            var snap = _gateState.Snapshot;
            var staleOrUnchecked = !snap.HasChecked || (_timeProvider.GetUtcNow() - snap.CheckedAtUtc) > maxAge;
            if (staleOrUnchecked)
            {
                await RefreshOnceAsync(context.RequestAborted);
            }

            if (!_gateState.IsFreshlyAuthorized(maxAge, _timeProvider.GetUtcNow()))
            {
                _logger.LogWarning(
                    "Audit: PlatformAuditLogPermissionTrafficBlocked Path={Path}",
                    context.Request.Path.Value);

                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                context.Response.Headers.CacheControl = "no-store";

                var problemDetailsService = context.RequestServices.GetService<IProblemDetailsService>();
                if (problemDetailsService is not null)
                {
                    await problemDetailsService.WriteAsync(new ProblemDetailsContext
                    {
                        HttpContext = context,
                        ProblemDetails = new ProblemDetails
                        {
                            Status = StatusCodes.Status503ServiceUnavailable,
                            Title = "Service Unavailable",
                            Detail = "The service is temporarily unavailable.",
                            Extensions = { ["code"] = "audit_log_permission_gate_failed" }
                        }
                    });
                }

                return;
            }
        }

        await _next(context);
    }

    private async Task RefreshOnceAsync(CancellationToken cancellationToken)
    {
        var acquired = false;
        long generation = 0;
        try
        {
            acquired = await _gateState.WaitForRefreshLockAsync(cancellationToken);
            var intervalSeconds = Math.Clamp(
                _options.VerificationIntervalSeconds,
                PlatformAuditLogPermissionOptions.MinVerificationIntervalSeconds,
                PlatformAuditLogPermissionOptions.MaxVerificationIntervalSeconds);
            var maxAge = TimeSpan.FromSeconds(Math.Max(2, intervalSeconds * 2));
            var snap = _gateState.Snapshot;
            if (snap.HasChecked && (_timeProvider.GetUtcNow() - snap.CheckedAtUtc) <= maxAge)
            {
                return;
            }

            generation = _gateState.CaptureGeneration();
            await using var scope = _scopeFactory.CreateAsyncScope();
            var verifier = scope.ServiceProvider.GetRequiredService<PlatformAuditLogPermissionVerifier>();
            var expectedDb = PlatformAuditLogPermissionVerifier.ResolveExpectedDatabaseName(_options, _environment);
            var result = await verifier.VerifyAsync(expectedDb, cancellationToken);
            _gateState.Update(generation, result, _timeProvider.GetUtcNow());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            _gateState.MarkFailure(generation == 0 ? _gateState.CaptureGeneration() : generation, "PlatformAuditLogs permission verification failed.", _timeProvider.GetUtcNow());
        }
        finally
        {
            if (acquired)
            {
                _gateState.ReleaseRefreshLock();
            }
        }
    }
}
