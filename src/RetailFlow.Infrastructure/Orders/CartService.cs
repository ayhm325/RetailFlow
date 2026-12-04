using System.Data;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using RetailFlow.Application.Orders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

public sealed class CartService : ICartService
{
    public const string EmptyCartVersion = "empty";
    private const int MaxConcurrencyRetries = 6;

    private readonly RetailFlowDbContext _dbContext;
    private readonly ILogger<CartService> _logger;

    public CartService(RetailFlowDbContext dbContext, ILogger<CartService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<CartDto> GetCartAsync(Guid storeId, Guid customerId, CancellationToken cancellationToken)
    {
        var currencyCode = await _dbContext.StoreSettings
            .AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .Select(s => s.CurrencyCode)
            .SingleOrDefaultAsync(cancellationToken) ?? "USD";

        var cart = await _dbContext.Carts
            .AsNoTracking()
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.StoreId == storeId && c.CustomerId == customerId, cancellationToken);

        var version = EncodeVersion(cart?.RowVersion);

        if (cart is null || cart.Items.Count == 0)
        {
            return new CartDto(storeId, customerId, currencyCode, 0m, Array.Empty<CartItemDto>(), version);
        }

        var productIds = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _dbContext.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.InventoryItem)
            .Where(p => p.StoreId == storeId && productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var items = new List<CartItemDto>(cart.Items.Count);
        decimal subtotal = 0m;
        foreach (var ci in cart.Items)
        {
            if (!products.TryGetValue(ci.ProductId, out var product))
            {
                continue;
            }

            var lineTotal = product.Price * ci.Quantity;
            subtotal += lineTotal;
            var available = product.Status == ProductStatus.Published &&
                            product.Category is not null &&
                            product.Category.IsActive &&
                            product.InventoryItem is not null &&
                            product.InventoryItem.Available >= ci.Quantity;

            items.Add(new CartItemDto(
                product.Id,
                product.Name,
                product.Sku,
                product.Price,
                ci.Quantity,
                lineTotal,
                available));
        }

        return new CartDto(storeId, customerId, currencyCode, subtotal, items, version);
    }

    public async Task<CartDto> UpsertItemAsync(
        Guid storeId,
        Guid customerId,
        UpsertCartItemCommand command,
        CancellationToken cancellationToken,
        string? expectedVersion = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(command), "Quantity must be positive.");
        }

        var productValid = await _dbContext.Products
            .AsNoTracking()
            .AnyAsync(
                p => p.Id == command.ProductId &&
                     p.StoreId == storeId &&
                     p.Status == ProductStatus.Published &&
                     p.Category != null &&
                     p.Category.IsActive,
                cancellationToken);

        if (!productValid)
        {
            throw new CartProductUnavailableException();
        }

        await ExecuteCartMutationAsync(
            storeId,
            customerId,
            operation: "UpsertItem",
            expectedVersion,
            async (cart, now, ct) =>
            {
                if (cart is null)
                {
                    cart = Cart.Create(Guid.NewGuid(), storeId, customerId, now);
                    _dbContext.Carts.Add(cart);
                    // Persist parent Cart first so its X lock is acquired before any CartItem lock.
                    await _dbContext.SaveChangesAsync(ct);
                }
                else
                {
                    TouchAggregate(cart, now);
                    // Persist parent Cart update first to acquire PK_Carts X lock before CartItems DML.
                    await _dbContext.SaveChangesAsync(ct);
                }

                var existingItem = cart.Items.SingleOrDefault(i => i.ProductId == command.ProductId);
                if (existingItem is null)
                {
                    var newItem = CartItem.Create(Guid.NewGuid(), storeId, cart.Id, command.ProductId, command.Quantity);
                    _dbContext.CartItems.Add(newItem);
                }
                else
                {
                    existingItem.SetQuantity(command.Quantity);
                }

                await _dbContext.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);

        // Readback is intentionally outside the mutation retry boundary.
        return await GetCartAsync(storeId, customerId, cancellationToken);
    }

    public async Task<CartDto> RemoveItemAsync(
        Guid storeId,
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken,
        string? expectedVersion = null)
    {
        await ExecuteCartMutationAsync(
            storeId,
            customerId,
            operation: "RemoveItem",
            expectedVersion,
            async (cart, now, ct) =>
            {
                if (cart is null)
                {
                    return false;
                }

                var item = cart.Items.SingleOrDefault(i => i.ProductId == productId);
                if (item is null)
                {
                    return false;
                }

                TouchAggregate(cart, now);
                await _dbContext.SaveChangesAsync(ct);

                _dbContext.CartItems.Remove(item);
                await _dbContext.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);

        return await GetCartAsync(storeId, customerId, cancellationToken);
    }

    public async Task ClearCartAsync(
        Guid storeId,
        Guid customerId,
        CancellationToken cancellationToken,
        string? expectedVersion = null)
    {
        await ExecuteCartMutationAsync(
            storeId,
            customerId,
            operation: "ClearCart",
            expectedVersion,
            async (cart, now, ct) =>
            {
                if (cart is null || cart.Items.Count == 0)
                {
                    return false;
                }

                TouchAggregate(cart, now);
                await _dbContext.SaveChangesAsync(ct);

                _dbContext.CartItems.RemoveRange(cart.Items);
                await _dbContext.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);
    }

    private async Task ExecuteCartMutationAsync(
        Guid storeId,
        Guid customerId,
        string operation,
        string? expectedVersion,
        Func<Cart?, DateTimeOffset, CancellationToken, Task<bool>> mutateAsync,
        CancellationToken cancellationToken)
    {
        var hasExpectedVersion = !string.IsNullOrWhiteSpace(expectedVersion) &&
                                 !string.Equals(expectedVersion.Trim(), "*", StringComparison.Ordinal);

        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            var now = DateTimeOffset.UtcNow;
            Guid? currentCartId = null;
            var commitConfirmed = false;
            TimeSpan? retryDelay = null;
            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;

            try
            {
                transaction = await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.ReadCommitted,
                    cancellationToken);

                var cart = await _dbContext.Carts
                    .Include(c => c.Items)
                    .SingleOrDefaultAsync(c => c.StoreId == storeId && c.CustomerId == customerId, cancellationToken);

                currentCartId = cart?.Id;

                if (hasExpectedVersion)
                {
                    EnsureVersionMatches(storeId, cart, expectedVersion!);
                }

                var mutated = await mutateAsync(cart, now, cancellationToken);
                if (!mutated)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    return;
                }

                await transaction.CommitAsync(cancellationToken);
                commitConfirmed = true;
                return;
            }
            catch (DbUpdateConcurrencyException ex) when (!commitConfirmed)
            {
                await SafeRollbackAsync(transaction);

                if (hasExpectedVersion)
                {
                    _logger.LogWarning(
                        "CartStaleVersionRejected StoreId={StoreId} CartId={CartId} Operation={Operation}",
                        storeId,
                        currentCartId,
                        operation);
                    throw new CartConcurrencyConflictException(
                        "The cart was modified concurrently. Refresh the cart and retry.",
                        isPreconditionFailed: true,
                        ex);
                }

                _logger.LogWarning(
                    "CartConcurrencyConflict StoreId={StoreId} CartId={CartId} Operation={Operation} Attempt={Attempt}",
                    storeId,
                    currentCartId,
                    operation,
                    attempt);

                if (attempt == MaxConcurrencyRetries)
                {
                    _logger.LogError(
                        "CartRetryExhausted StoreId={StoreId} CartId={CartId} Operation={Operation} Reason=ConcurrencyConflict",
                        storeId,
                        currentCartId,
                        operation);
                    throw new CartConcurrencyConflictException(
                        "The cart could not be updated due to concurrent modifications.",
                        isPreconditionFailed: false,
                        ex);
                }
            }
            catch (DbUpdateException ex) when (!commitConfirmed && IsUniqueConstraintViolation(ex))
            {
                await SafeRollbackAsync(transaction);

                if (hasExpectedVersion)
                {
                    _logger.LogWarning(
                        "CartStaleVersionRejected StoreId={StoreId} Operation={Operation} Reason=UniqueConstraint",
                        storeId,
                        operation);
                    throw new CartConcurrencyConflictException(
                        "The cart was modified concurrently. Refresh the cart and retry.",
                        isPreconditionFailed: true,
                        ex);
                }

                _logger.LogInformation(
                    "CartUniqueConstraintRetry StoreId={StoreId} Operation={Operation} Attempt={Attempt}",
                    storeId,
                    operation,
                    attempt);

                if (attempt == MaxConcurrencyRetries)
                {
                    _logger.LogError(
                        "CartRetryExhausted StoreId={StoreId} Operation={Operation} Reason=UniqueConstraint",
                        storeId,
                        operation);
                    throw new CartConcurrencyConflictException(
                        "The cart could not be updated due to concurrent modifications.",
                        isPreconditionFailed: false,
                        ex);
                }
            }
            catch (Exception ex) when (!commitConfirmed && IsDeadlockException(ex))
            {
                await SafeRollbackAsync(transaction);

                _logger.LogWarning(
                    "CartDeadlockRetry StoreId={StoreId} CartId={CartId} Operation={Operation} Attempt={Attempt} SqlError=1205",
                    storeId,
                    currentCartId,
                    operation,
                    attempt);

                if (attempt == MaxConcurrencyRetries)
                {
                    _logger.LogError(
                        "CartRetryExhausted StoreId={StoreId} CartId={CartId} Operation={Operation} Reason=SqlDeadlock1205",
                        storeId,
                        currentCartId,
                        operation);
                    throw new CartConcurrencyConflictException(
                        "The cart could not be updated due to concurrent modifications.",
                        isPreconditionFailed: false,
                        ex);
                }

                var baseDelayMs = Math.Min(200, 10 * (1 << (attempt - 1)));
                var jitterMs = Random.Shared.Next(0, 25);
                retryDelay = TimeSpan.FromMilliseconds(baseDelayMs + jitterMs);
            }
            catch
            {
                if (!commitConfirmed)
                {
                    await SafeRollbackAsync(transaction);
                }

                throw;
            }
            finally
            {
                // Always dispose the transaction and clear ChangeTracker before any retry backoff or exit.
                try
                {
                    if (transaction is not null)
                    {
                        await transaction.DisposeAsync();
                    }
                }
                finally
                {
                    _dbContext.ChangeTracker.Clear();
                }
            }

            if (retryDelay is not null)
            {
                await Task.Delay(retryDelay.Value, cancellationToken);
            }
        }

        throw new CartConcurrencyConflictException(
            "The cart could not be updated due to concurrent modifications.",
            isPreconditionFailed: false);
    }

    private static async Task SafeRollbackAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction)
    {
        if (transaction is null)
        {
            return;
        }

        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception rollbackEx) when (IsAlreadyRolledBackException(rollbackEx))
        {
            // SQL Server already rolled back the victim/zombie transaction.
        }
    }

    private static bool IsAlreadyRolledBackException(Exception ex) =>
        (ex is SqlException sqlEx && sqlEx.Number is 1205 or 3902 or 3903) ||
        (ex is InvalidOperationException invEx && IsTransactionAlreadyCompletedMessage(invEx.Message));

    private static bool IsTransactionAlreadyCompletedMessage(string message) =>
        message.Contains("has completed; it is no longer usable", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("zombie", StringComparison.OrdinalIgnoreCase);

    private void TouchAggregate(Cart cart, DateTimeOffset now)
    {
        cart.Touch(now);
        // Force UpdatedAtUtc modification so SQL Server always updates the Cart row and advances its rowversion
        // even when child CartItem rows are added/updated/deleted within the same millisecond.
        _dbContext.Entry(cart).Property(c => c.UpdatedAtUtc).IsModified = true;
    }

    private void EnsureVersionMatches(Guid storeId, Cart? cart, string expectedVersion)
    {
        var currentVersion = EncodeVersion(cart?.RowVersion);
        if (!string.Equals(currentVersion, expectedVersion, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "CartStaleVersionRejected StoreId={StoreId} CartId={CartId}",
                storeId,
                cart?.Id);
            throw new CartConcurrencyConflictException(
                "The cart version does not match the current server state. Refresh the cart and retry.",
                isPreconditionFailed: true);
        }
    }

    private static string EncodeVersion(byte[]? rowVersion) =>
        rowVersion is { Length: > 0 }
            ? Convert.ToBase64String(rowVersion)
            : EmptyCartVersion;

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx &&
        sqlEx.Number is 2601 or 2627;

    private static bool IsDeadlockException(Exception ex) =>
        ex is SqlException { Number: 1205 } ||
        (ex is DbUpdateException dbEx && dbEx.InnerException is SqlException { Number: 1205 });
}
