using System.Diagnostics;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Orders;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Periodic maintenance worker using PeriodicTimer + IServiceScopeFactory + TimeProvider per Microsoft Learn guidance.
/// Each maintenance task executes in an isolated async scope so one failure never skips or corrupts sibling tasks.
/// </summary>
public sealed class MaintenanceBackgroundService : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);
    public const int CheckoutCleanupBatchSize = 500;
    public const int MaxCheckoutCleanupBatchesPerSweep = 10;
    public const int SecurityTokenCleanupBatchSize = 500;
    public const int MaxSecurityTokenCleanupBatchesPerSweep = 10;
    public const int CartAddOperationCleanupBatchSize = 500;
    public const int MaxCartAddOperationCleanupBatchesPerSweep = 10;
    // Conservative 7-day retention (7x Stripe v1 24h standard and RetailFlow CheckoutRequest 24h transient retention).
    public static readonly TimeSpan CartAddOperationRetention = TimeSpan.FromDays(7);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MaintenanceBackgroundService> _logger;

    public MaintenanceBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<MaintenanceBackgroundService> logger,
        TimeProvider? timeProvider = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SweepInterval, _timeProvider);

        while (!stoppingToken.IsCancellationRequested &&
               await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunMaintenanceSweepAsync(stoppingToken);
        }
    }

    public async Task RunMaintenanceSweepAsync(CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();

        var releasedOrders = await RunIsolatedTaskAsync(
            "ReleaseExpiredReservations",
            async sp =>
            {
                var orderService = sp.GetRequiredService<IOrderService>();
                return await orderService.ReleaseExpiredReservationsAsync(now, cancellationToken);
            },
            cancellationToken);

        var deletedCheckoutRequests = await RunIsolatedTaskAsync(
            "DeleteExpiredCheckoutRequests",
            async sp =>
            {
                var db = sp.GetRequiredService<RetailFlowDbContext>();
                return await DeleteExpiredCheckoutRequestsAsync(db, now, cancellationToken);
            },
            cancellationToken);

        var deletedTickets = await RunIsolatedTaskAsync(
            "DeleteExpiredSessionTickets",
            async sp =>
            {
                var db = sp.GetRequiredService<RetailFlowDbContext>();
                return await DeleteExpiredSessionTicketsAsync(db, now, cancellationToken);
            },
            cancellationToken);

        var deletedMfaChallenges = await RunIsolatedTaskAsync(
            "DeleteExpiredMfaChallenges",
            async sp =>
            {
                var db = sp.GetRequiredService<RetailFlowDbContext>();
                var cutoff = now.AddHours(-1);
                return await DeleteExpiredMfaChallengesAsync(db, cutoff, cancellationToken);
            },
            cancellationToken);

        var deletedReservationRows = await RunIsolatedTaskAsync(
            "DeleteExpiredEmailCooldownReservations",
            async sp =>
            {
                var db = sp.GetRequiredService<RetailFlowDbContext>();
                var opts = sp.GetRequiredService<IOptions<EmailCooldownOptions>>().Value;
                return await DeleteExpiredEmailCooldownReservationsAsync(
                    db,
                    opts,
                    cancellationToken);
            },
            cancellationToken);

        // WP-02C HOLD: Automatic deletion of CartAddOperations is intentionally disabled until
        // the client/server retry-lifetime contract is established. The frontend stores operationId
        // in sessionStorage without expiry (web/src/features/cart/state/cart-add-operation.ts), so
        // deleting deduplication rows while a tab remains open would allow duplicate quantity adds.
        var deletedCartAddOps = 0;

        if (releasedOrders > 0 || deletedCheckoutRequests > 0 || deletedTickets > 0 || deletedMfaChallenges > 0 || deletedReservationRows > 0 || deletedCartAddOps > 0)
        {
            _logger.LogInformation(
                "Maintenance sweep completed: ReleasedOrders={ReleasedOrders}, DeletedCheckoutRequests={DeletedCheckoutRequests}, DeletedSessionTickets={DeletedTickets}, DeletedMfaChallenges={DeletedMfaChallenges}, DeletedExpiredReservations={DeletedExpiredReservations}, DeletedCartAddOperations={DeletedCartAddOps}",
                releasedOrders,
                deletedCheckoutRequests,
                deletedTickets,
                deletedMfaChallenges,
                deletedReservationRows,
                deletedCartAddOps);
        }
    }

    internal async Task<int> RunIsolatedTaskAsync(
        string taskName,
        Func<IServiceProvider, Task<int>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return await action(scope.ServiceProvider);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RetailFlowTelemetry.MaintenanceTaskFailures.Add(
                1,
                new KeyValuePair<string, object?>("task", taskName));
            _logger.LogError(ex, "Maintenance task {TaskName} failed.", taskName);
            return 0;
        }
    }

    private async Task<int> DeleteExpiredCheckoutRequestsAsync(
        RetailFlowDbContext db,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var totalDeleted = 0;
        var batchesExecuted = 0;

        for (var batch = 0; batch < MaxCheckoutCleanupBatchesPerSweep; batch++)
        {
            var candidateIds = await db.CheckoutRequests
                .AsNoTracking()
                .Where(r => r.ExpiresAtUtc <= now &&
                            (r.Status != CheckoutRequestStatus.InProgress || r.LeaseExpiresAtUtc <= now) &&
                            (r.Status != CheckoutRequestStatus.Completed ||
                             (r.OrderId != null &&
                              db.Orders.Any(o =>
                                  o.Id == r.OrderId.Value &&
                                  o.StoreId == r.StoreId &&
                                  o.CustomerId == r.CustomerId &&
                                  o.CheckoutIdempotencyKey == r.IdempotencyKey &&
                                  o.CheckoutRequestHash == r.RequestHash))))
                .OrderBy(r => r.ExpiresAtUtc)
                .ThenBy(r => r.Id)
                .Select(r => r.Id)
                .Take(CheckoutCleanupBatchSize)
                .ToListAsync(cancellationToken);

            if (candidateIds.Count == 0)
            {
                break;
            }

            var deleted = await db.CheckoutRequests
                .Where(r => candidateIds.Contains(r.Id) &&
                            r.ExpiresAtUtc <= now &&
                            (r.Status != CheckoutRequestStatus.InProgress || r.LeaseExpiresAtUtc <= now) &&
                            (r.Status != CheckoutRequestStatus.Completed ||
                             (r.OrderId != null &&
                              db.Orders.Any(o =>
                                  o.Id == r.OrderId.Value &&
                                  o.StoreId == r.StoreId &&
                                  o.CustomerId == r.CustomerId &&
                                  o.CheckoutIdempotencyKey == r.IdempotencyKey &&
                                  o.CheckoutRequestHash == r.RequestHash))))
                .ExecuteDeleteAsync(cancellationToken);

            totalDeleted += deleted;
            batchesExecuted++;

            if (candidateIds.Count < CheckoutCleanupBatchSize)
            {
                break;
            }
        }

        if (totalDeleted > 0 || batchesExecuted > 0)
        {
            _logger.LogInformation(
                "CheckoutRequests cleanup completed: TotalDeleted={TotalDeleted}, BatchesExecuted={BatchesExecuted}, ElapsedMs={ElapsedMs}",
                totalDeleted,
                batchesExecuted,
                sw.ElapsedMilliseconds);
        }

        return totalDeleted;
    }

    internal static async Task<int> DeleteExpiredSessionTicketsAsync(
        RetailFlowDbContext db,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        var totalDeleted = 0;
        for (var batch = 0; batch < MaxSecurityTokenCleanupBatchesPerSweep; batch++)
        {
            var candidateKeys = await db.SessionTickets
                .AsNoTracking()
                .Where(t => t.ExpiresAtUtc <= now || t.AbsoluteExpiresAtUtc <= now)
                .OrderBy(t => t.ExpiresAtUtc)
                .ThenBy(t => t.Key)
                .Select(t => t.Key)
                .Take(SecurityTokenCleanupBatchSize)
                .ToListAsync(cancellationToken);

            if (candidateKeys.Count == 0)
            {
                break;
            }

            var deleted = await db.SessionTickets
                .Where(t => candidateKeys.Contains(t.Key) &&
                            (t.ExpiresAtUtc <= now || t.AbsoluteExpiresAtUtc <= now))
                .ExecuteDeleteAsync(cancellationToken);

            totalDeleted += deleted;

            if (candidateKeys.Count < SecurityTokenCleanupBatchSize)
            {
                break;
            }
        }

        return totalDeleted;
    }

    internal static async Task<int> DeleteExpiredMfaChallengesAsync(
        RetailFlowDbContext db,
        DateTimeOffset cutoff,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        var totalDeleted = 0;
        for (var batch = 0; batch < MaxSecurityTokenCleanupBatchesPerSweep; batch++)
        {
            var candidateIds = await db.MfaChallenges
                .AsNoTracking()
                .Where(c => c.ExpiresAtUtc <= cutoff || (c.ConsumedAtUtc != null && c.ConsumedAtUtc <= cutoff))
                .OrderBy(c => c.ExpiresAtUtc)
                .ThenBy(c => c.Id)
                .Select(c => c.Id)
                .Take(SecurityTokenCleanupBatchSize)
                .ToListAsync(cancellationToken);

            if (candidateIds.Count == 0)
            {
                break;
            }

            var deleted = await db.MfaChallenges
                .Where(c => candidateIds.Contains(c.Id) &&
                            (c.ExpiresAtUtc <= cutoff || (c.ConsumedAtUtc != null && c.ConsumedAtUtc <= cutoff)))
                .ExecuteDeleteAsync(cancellationToken);

            totalDeleted += deleted;

            if (candidateIds.Count < SecurityTokenCleanupBatchSize)
            {
                break;
            }
        }

        return totalDeleted;
    }

    internal static async Task<int> DeleteExpiredCartAddOperationsAsync(
        RetailFlowDbContext db,
        DateTimeOffset cutoff,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        var totalDeleted = 0;
        for (var batch = 0; batch < MaxCartAddOperationCleanupBatchesPerSweep; batch++)
        {
            var deleted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE TOP ({CartAddOperationCleanupBatchSize})
                FROM dbo.CartAddOperations
                WHERE CreatedAtUtc <= {cutoff};
                """, cancellationToken);

            totalDeleted += deleted;

            if (deleted < CartAddOperationCleanupBatchSize)
            {
                break;
            }
        }

        return totalDeleted;
    }

    internal static async Task<int> DeleteExpiredEmailCooldownReservationsAsync(
        RetailFlowDbContext db,
        EmailCooldownOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(options);

        if (options.CleanupBatchSize is < 1 or > EmailCooldownOptions.MaximumCleanupBatchSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.CleanupBatchSize,
                $"CleanupBatchSize must be between 1 and {EmailCooldownOptions.MaximumCleanupBatchSize}.");
        }

        if (options.MaxCleanupBatchesPerSweep is < 1 or > EmailCooldownOptions.MaximumCleanupBatchesPerSweep)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.MaxCleanupBatchesPerSweep,
                $"MaxCleanupBatchesPerSweep must be between 1 and {EmailCooldownOptions.MaximumCleanupBatchesPerSweep}.");
        }

        var batchSize = options.CleanupBatchSize;
        var maxBatches = options.MaxCleanupBatchesPerSweep;
        var totalDeleted = 0;

        for (var batch = 0; batch < maxBatches; batch++)
        {
            var deleted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE TOP ({batchSize})
                FROM dbo.EmailCooldownReservations
                WHERE NextAllowedAtUtc <= CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));
                """, cancellationToken);

            totalDeleted += deleted;

            if (deleted < batchSize)
            {
                break;
            }
        }

        return totalDeleted;
    }
}
