using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

public sealed class MerchantSavedOrderViewService : IMerchantSavedOrderViewService
{
    private readonly RetailFlowDbContext _dbContext;

    public MerchantSavedOrderViewService(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<MerchantSavedOrderViewDto>> ListAsync(
        Guid storeId,
        Guid ownerUserId,
        CancellationToken cancellationToken = default)
    {
        var rows = await _dbContext.MerchantSavedOrderViews
            .AsNoTracking()
            .Where(v => v.StoreId == storeId && v.OwnerUserId == ownerUserId)
            .OrderByDescending(v => v.IsDefault)
            .ThenBy(v => v.Name)
            .ThenBy(v => v.Id)
            .ToListAsync(cancellationToken);

        return rows.Select(Map).ToList();
    }

    public async Task<MerchantSavedOrderViewDto?> GetByIdAsync(
        Guid storeId,
        Guid ownerUserId,
        Guid viewId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.MerchantSavedOrderViews
            .AsNoTracking()
            .SingleOrDefaultAsync(
                v => v.StoreId == storeId && v.OwnerUserId == ownerUserId && v.Id == viewId,
                cancellationToken);

        return entity is null ? null : Map(entity);
    }

    public async Task<MerchantSavedOrderViewDto> CreateAsync(
        Guid storeId,
        Guid ownerUserId,
        CreateSavedOrderViewCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var trimmedName = (command.Name ?? string.Empty).Trim();
        if (trimmedName.Length == 0 || trimmedName.Length > MerchantSavedOrderView.MaxNameLength)
        {
            throw new InvalidOperationException($"Saved view name must be between 1 and {MerchantSavedOrderView.MaxNameLength} characters.");
        }

        if (!SavedOrderViewDefinitionValidator.TryValidateAndNormalize(
                command.Definition,
                out var normalizedDef,
                out _,
                out var errMsg))
        {
            throw new InvalidOperationException(errMsg ?? "Invalid saved view definition.");
        }

        await using var transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (transaction is not null)
        {
            await AcquireOwnerTransactionLockAsync(storeId, ownerUserId, cancellationToken);
        }

        var existingCount = await _dbContext.MerchantSavedOrderViews
            .CountAsync(v => v.StoreId == storeId && v.OwnerUserId == ownerUserId, cancellationToken);
        if (existingCount >= MerchantSavedOrderView.MaxPerOwnerPerStore)
        {
            throw new InvalidOperationException(
                $"Maximum of {MerchantSavedOrderView.MaxPerOwnerPerStore} saved order views per store reached.");
        }

        var normalizedName = MerchantSavedOrderView.NormalizeName(trimmedName);
        var duplicateExists = await _dbContext.MerchantSavedOrderViews
            .AnyAsync(
                v => v.StoreId == storeId && v.OwnerUserId == ownerUserId && v.NormalizedName == normalizedName,
                cancellationToken);
        if (duplicateExists)
        {
            throw new InvalidOperationException($"A saved view named '{trimmedName}' already exists.");
        }

        var now = DateTimeOffset.UtcNow;
        var json = SavedOrderViewDefinitionValidator.Serialize(normalizedDef);
        var entity = MerchantSavedOrderView.Create(
            Guid.NewGuid(),
            storeId,
            ownerUserId,
            trimmedName,
            json,
            normalizedDef.Version,
            command.IsDefault,
            now);

        if (command.IsDefault)
        {
            await ClearExistingDefaultAsync(storeId, ownerUserId, null, now, cancellationToken);
        }

        _dbContext.MerchantSavedOrderViews.Add(entity);
        await SaveWithUniqueGuardAsync(trimmedName, cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return Map(entity);
    }

    public async Task<MerchantSavedOrderViewDto?> UpdateAsync(
        Guid storeId,
        Guid ownerUserId,
        Guid viewId,
        UpdateSavedOrderViewCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var entity = await _dbContext.MerchantSavedOrderViews
            .SingleOrDefaultAsync(
                v => v.StoreId == storeId && v.OwnerUserId == ownerUserId && v.Id == viewId,
                cancellationToken);
        if (entity is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(entity.RowVersion, "saved order view");

        var now = DateTimeOffset.UtcNow;
        string? renamedTo = null;

        if (command.Name is not null)
        {
            var trimmedName = command.Name.Trim();
            if (trimmedName.Length == 0 || trimmedName.Length > MerchantSavedOrderView.MaxNameLength)
            {
                throw new InvalidOperationException($"Saved view name must be between 1 and {MerchantSavedOrderView.MaxNameLength} characters.");
            }

            var normalizedName = MerchantSavedOrderView.NormalizeName(trimmedName);
            var duplicateExists = await _dbContext.MerchantSavedOrderViews
                .AnyAsync(
                    v => v.StoreId == storeId
                         && v.OwnerUserId == ownerUserId
                         && v.Id != viewId
                         && v.NormalizedName == normalizedName,
                    cancellationToken);
            if (duplicateExists)
            {
                throw new InvalidOperationException($"A saved view named '{trimmedName}' already exists.");
            }

            entity.Rename(trimmedName, now);
            renamedTo = trimmedName;
        }

        if (command.Definition is not null)
        {
            if (!SavedOrderViewDefinitionValidator.TryValidateAndNormalize(
                    command.Definition,
                    out var normalizedDef,
                    out _,
                    out var errMsg))
            {
                throw new InvalidOperationException(errMsg ?? "Invalid saved view definition.");
            }

            entity.UpdateDefinition(
                SavedOrderViewDefinitionValidator.Serialize(normalizedDef),
                normalizedDef.Version,
                now);
        }

        await SaveWithConcurrencyAndUniqueGuardAsync(renamedTo ?? entity.Name, cancellationToken);
        return Map(entity);
    }

    public async Task<MerchantSavedOrderViewDto?> DuplicateAsync(
        Guid storeId,
        Guid ownerUserId,
        Guid viewId,
        CancellationToken cancellationToken = default)
    {
        var source = await _dbContext.MerchantSavedOrderViews
            .AsNoTracking()
            .SingleOrDefaultAsync(
                v => v.StoreId == storeId && v.OwnerUserId == ownerUserId && v.Id == viewId,
                cancellationToken);
        if (source is null)
        {
            return null;
        }

        await using var transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (transaction is not null)
        {
            await AcquireOwnerTransactionLockAsync(storeId, ownerUserId, cancellationToken);
        }

        var existing = await _dbContext.MerchantSavedOrderViews
            .AsNoTracking()
            .Where(v => v.StoreId == storeId && v.OwnerUserId == ownerUserId)
            .Select(v => v.NormalizedName)
            .ToListAsync(cancellationToken);

        if (existing.Count >= MerchantSavedOrderView.MaxPerOwnerPerStore)
        {
            throw new InvalidOperationException(
                $"Maximum of {MerchantSavedOrderView.MaxPerOwnerPerStore} saved order views per store reached.");
        }

        var existingSet = new HashSet<string>(existing, StringComparer.Ordinal);
        var copyName = GenerateUniqueCopyName(source.Name, existingSet);
        var now = DateTimeOffset.UtcNow;

        var copy = MerchantSavedOrderView.Create(
            Guid.NewGuid(),
            storeId,
            ownerUserId,
            copyName,
            source.DefinitionJson,
            source.DefinitionVersion,
            isDefault: false,
            now);

        _dbContext.MerchantSavedOrderViews.Add(copy);
        await SaveWithUniqueGuardAsync(copyName, cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return Map(copy);
    }

    public async Task<MerchantSavedOrderViewDto?> SetDefaultAsync(
        Guid storeId,
        Guid ownerUserId,
        Guid viewId,
        bool isDefault,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.MerchantSavedOrderViews
            .SingleOrDefaultAsync(
                v => v.StoreId == storeId && v.OwnerUserId == ownerUserId && v.Id == viewId,
                cancellationToken);
        if (entity is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(entity.RowVersion, "saved order view");

        var now = DateTimeOffset.UtcNow;
        if (isDefault && _dbContext.Database.IsRelational())
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            await AcquireOwnerTransactionLockAsync(storeId, ownerUserId, cancellationToken);
            await ClearExistingDefaultAsync(storeId, ownerUserId, viewId, now, cancellationToken);
            entity.SetDefault(true, now);
            await SaveWithConcurrencyAndUniqueGuardAsync(entity.Name, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        else
        {
            if (isDefault)
            {
                await ClearExistingDefaultAsync(storeId, ownerUserId, viewId, now, cancellationToken);
            }
            entity.SetDefault(isDefault, now);
            await SaveWithConcurrencyAndUniqueGuardAsync(entity.Name, cancellationToken);
        }

        return Map(entity);
    }

    public async Task<bool> DeleteAsync(
        Guid storeId,
        Guid ownerUserId,
        Guid viewId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.MerchantSavedOrderViews
            .SingleOrDefaultAsync(
                v => v.StoreId == storeId && v.OwnerUserId == ownerUserId && v.Id == viewId,
                cancellationToken);
        if (entity is null)
        {
            return false;
        }

        ifMatch.EnsureMatches(entity.RowVersion, "saved order view");
        _dbContext.MerchantSavedOrderViews.Remove(entity);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new OrderConcurrencyConflictException(entity.Id, nameof(DeleteAsync), ex);
        }

        return true;
    }

    private async Task AcquireOwnerTransactionLockAsync(
        Guid storeId,
        Guid ownerUserId,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(
                _dbContext.Database.ProviderName,
                "Microsoft.EntityFrameworkCore.SqlServer",
                StringComparison.Ordinal))
        {
            return;
        }

        if (_dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Saved order view owner locking requires an active transaction.");
        }

        var resource = $"RetailFlow:SavedOrderViews:{storeId:N}:{ownerUserId:N}";
        await _dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock
                @Resource = {resource},
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction',
                @LockTimeout = 15000,
                @DbPrincipal = N'public';
            IF @lockResult < 0
                THROW 51024, 'Unable to acquire saved order view owner lock.', 1;
            """, cancellationToken);
    }

    private async Task ClearExistingDefaultAsync(
        Guid storeId,
        Guid ownerUserId,
        Guid? exceptViewId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var currentDefaults = await _dbContext.MerchantSavedOrderViews
            .Where(v => v.StoreId == storeId
                        && v.OwnerUserId == ownerUserId
                        && v.IsDefault
                        && (!exceptViewId.HasValue || v.Id != exceptViewId.Value))
            .ToListAsync(cancellationToken);

        foreach (var row in currentDefaults)
        {
            row.SetDefault(false, now);
        }

        if (currentDefaults.Count > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SaveWithUniqueGuardAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new InvalidOperationException($"A saved view named '{name}' already exists.", ex);
        }
    }

    private async Task SaveWithConcurrencyAndUniqueGuardAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new OrderConcurrencyConflictException(Guid.Empty, "SaveSavedOrderView", ex);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new InvalidOperationException($"A saved view named '{name}' already exists.", ex);
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        var msg = ex.InnerException?.Message ?? ex.Message;
        return msg.Contains("UX_MerchantSavedOrderViews_", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("2601", StringComparison.Ordinal)
               || msg.Contains("2627", StringComparison.Ordinal)
               || msg.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase);
    }

    private static string GenerateUniqueCopyName(string sourceName, HashSet<string> existingNormalized)
    {
        for (var i = 1; i <= 50; i++)
        {
            var suffix = i == 1 ? " (Copy)" : $" (Copy {i})";
            var maxBaseLen = MerchantSavedOrderView.MaxNameLength - suffix.Length;
            var baseName = sourceName.Length > maxBaseLen ? sourceName[..maxBaseLen].TrimEnd() : sourceName;
            var candidate = $"{baseName}{suffix}";
            if (!existingNormalized.Contains(MerchantSavedOrderView.NormalizeName(candidate)))
            {
                return candidate;
            }
        }

        return $"View {Guid.NewGuid().ToString("N")[..8]}";
    }

    private static MerchantSavedOrderViewDto Map(MerchantSavedOrderView entity)
    {
        var validDef = SavedOrderViewDefinitionValidator.TryDeserialize(entity.DefinitionJson, out var def)
            ? def
            : new MerchantSavedOrderViewDefinitionDto();

        var version = entity.RowVersion is { Length: > 0 }
            ? Convert.ToBase64String(entity.RowVersion)
            : string.Empty;

        return new MerchantSavedOrderViewDto(
            entity.Id,
            entity.Name,
            validDef,
            entity.DefinitionVersion,
            entity.IsDefault,
            entity.CreatedUtc,
            entity.UpdatedUtc,
            version);
    }
}
