using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

internal sealed class SqlEmailSuppressionStore : IEmailSuppressionStore
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly EmailCooldownFingerprintService _fingerprintService;
    private readonly TimeProvider _timeProvider;

    public SqlEmailSuppressionStore(
        RetailFlowDbContext dbContext,
        EmailCooldownFingerprintService fingerprintService,
        TimeProvider? timeProvider = null)
    {
        _dbContext = dbContext;
        _fingerprintService = fingerprintService;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<bool> IsSuppressedAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var keyHash = _fingerprintService.ComputeRecipientKeyHash(email);
        return await _dbContext.EmailSuppressions
            .AsNoTracking()
            .AnyAsync(x => x.RecipientKeyHash == keyHash, cancellationToken);
    }

    public async Task RecordSuppressionAsync(
        string email,
        string eventType,
        string? messageId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);

        var keyHash = _fingerprintService.ComputeRecipientKeyHash(email);
        var nowUtc = _timeProvider.GetUtcNow();

        var existing = await _dbContext.EmailSuppressions
            .SingleOrDefaultAsync(x => x.RecipientKeyHash == keyHash, cancellationToken);

        if (existing is not null)
        {
            existing.UpdateEvent(eventType, messageId, reason, nowUtc);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        _dbContext.EmailSuppressions.Add(
            EmailSuppression.Create(keyHash, eventType, messageId, reason, nowUtc));

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsEmailSuppressionUniqueViolation(ex))
        {
            // Only the primary-key race is idempotent. Other persistence failures must
            // propagate so the webhook is not acknowledged before suppression is durable.
            _dbContext.ChangeTracker.Clear();
            var concurrent = await _dbContext.EmailSuppressions
                .SingleOrDefaultAsync(x => x.RecipientKeyHash == keyHash, cancellationToken);
            if (concurrent is null)
            {
                throw;
            }

            concurrent.UpdateEvent(eventType, messageId, reason, nowUtc);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static bool IsEmailSuppressionUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                sqlException.Number is 2601 or 2627 &&
                sqlException.Message.Contains("PK_EmailSuppressions", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
