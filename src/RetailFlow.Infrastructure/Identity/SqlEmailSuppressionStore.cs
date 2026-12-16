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
        catch (DbUpdateException)
        {
            // Handle concurrent webhook delivery idempotently.
            _dbContext.ChangeTracker.Clear();
            var concurrent = await _dbContext.EmailSuppressions
                .SingleOrDefaultAsync(x => x.RecipientKeyHash == keyHash, cancellationToken);
            if (concurrent is not null)
            {
                concurrent.UpdateEvent(eventType, messageId, reason, nowUtc);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
