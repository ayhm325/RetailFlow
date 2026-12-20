using System.Data;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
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
            .Include(p => p.InventoryItems.Where(i => i.VariantId == null))
            .Where(p => p.StoreId == storeId && productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var variantIds = cart.Items
            .Where(i => i.VariantId.HasValue)
            .Select(i => i.VariantId!.Value)
            .Distinct()
            .ToList();

        var variants = variantIds.Count == 0
            ? new Dictionary<Guid, RetailFlow.Domain.Catalog.ProductVariant>()
            : await _dbContext.ProductVariants
                .AsNoTracking()
                .Include(v => v.InventoryItem)
                .Where(v => v.StoreId == storeId && variantIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, cancellationToken);

        var items = new List<CartItemDto>(cart.Items.Count);
        decimal subtotal = 0m;
        foreach (var ci in cart.Items)
        {
            if (!products.TryGetValue(ci.ProductId, out var product))
            {
                continue;
            }

            var variant = ci.VariantId.HasValue && variants.TryGetValue(ci.VariantId.Value, out var matchedVariant) && matchedVariant.ProductId == product.Id
                ? matchedVariant
                : null;

            var unitPrice = product.HasVariants
                ? (variant?.ResolveEffectivePrice(product.Price) ?? product.Price)
                : product.Price;
            var lineTotal = unitPrice * ci.Quantity;
            subtotal += lineTotal;

            var simpleInv = product.InventoryItems.FirstOrDefault(i => i.VariantId == null);
            var available = product.Status == ProductStatus.Published &&
                            product.Category is not null &&
                            product.Category.IsActive &&
                            (product.HasVariants
                                ? (variant is not null && variant.IsActive && variant.InventoryItem is not null && variant.InventoryItem.Available >= ci.Quantity)
                                : (!ci.VariantId.HasValue && simpleInv is not null && simpleInv.Available >= ci.Quantity));

            items.Add(new CartItemDto(
                product.Id,
                product.Name,
                variant?.Sku ?? product.Sku,
                unitPrice,
                ci.Quantity,
                lineTotal,
                available,
                ci.VariantId,
                variant?.OptionSummary));
        }

        return new CartDto(storeId, customerId, currencyCode, subtotal, items, version);
    }

    public async Task<CartDto> UpsertItemAsync(
        Guid storeId,
        Guid customerId,
        UpsertCartItemCommand command,
        CancellationToken cancellationToken,
        IfMatchPrecondition? ifMatch = null)
        => await MutateItemAsync(storeId, customerId, command, addQuantity: false, operationId: null, cancellationToken, ifMatch);

    public async Task<CartDto> AddItemAsync(
        Guid storeId,
        Guid customerId,
        UpsertCartItemCommand command,
        Guid operationId,
        CancellationToken cancellationToken,
        IfMatchPrecondition? ifMatch = null)
        => await MutateItemAsync(storeId, customerId, command, addQuantity: true, operationId, cancellationToken, ifMatch);

    private async Task<CartDto> MutateItemAsync(
        Guid storeId,
        Guid customerId,
        UpsertCartItemCommand command,
        bool addQuantity,
        Guid? operationId,
        CancellationToken cancellationToken,
        IfMatchPrecondition? ifMatch)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (addQuantity && (!operationId.HasValue || operationId.Value == Guid.Empty))
        {
            throw new ArgumentException("A non-empty operation id is required when adding cart quantity.", nameof(operationId));
        }
        if (command.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(command), "Quantity must be positive.");
        }

        var productInfo = await _dbContext.Products
            .AsNoTracking()
            .Where(p => p.Id == command.ProductId &&
                        p.StoreId == storeId &&
                        p.Status == ProductStatus.Published &&
                        p.Category != null &&
                        p.Category.IsActive)
            .Select(p => new { p.HasVariants })
            .SingleOrDefaultAsync(cancellationToken);

        if (productInfo is null)
        {
            throw new CartProductUnavailableException();
        }

        if (productInfo.HasVariants)
        {
            if (!command.VariantId.HasValue)
            {
                throw new CartProductUnavailableException();
            }

            var variantValid = await _dbContext.ProductVariants
                .AsNoTracking()
                .AnyAsync(
                    v => v.StoreId == storeId &&
                         v.ProductId == command.ProductId &&
                         v.Id == command.VariantId.Value &&
                         v.IsActive,
                    cancellationToken);
            if (!variantValid)
            {
                throw new CartProductUnavailableException();
            }
        }
        else if (command.VariantId.HasValue)
        {
            throw new CartProductUnavailableException();
        }

        await ExecuteCartMutationAsync(
            storeId,
            customerId,
            operation: addQuantity ? "AddItem" : "UpsertItem",
            ifMatch,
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

                if (addQuantity)
                {
                    var priorOperation = await _dbContext.CartAddOperations.SingleOrDefaultAsync(
                        x => x.StoreId == storeId && x.CustomerId == customerId && x.OperationId == operationId,
                        ct);
                    if (priorOperation is not null)
                    {
                        if (!priorOperation.Matches(command.ProductId, command.VariantId, command.Quantity))
                            throw new StoreOperationException("The idempotency key was already used for a different cart operation.", isConflict: true);
                        return false;
                    }
                }

                var existingItem = cart.Items.SingleOrDefault(i => i.ProductId == command.ProductId && i.VariantId == command.VariantId);
                if (existingItem is null)
                {
                    var newItem = CartItem.Create(Guid.NewGuid(), storeId, cart.Id, command.ProductId, command.Quantity, command.VariantId);
                    _dbContext.CartItems.Add(newItem);
                }
                else
                {
                    var nextQuantity = addQuantity ? (long)existingItem.Quantity + command.Quantity : command.Quantity;
                    if (nextQuantity > int.MaxValue)
                    {
                        throw new StoreOperationException("Cart item quantity exceeds the supported limit.");
                    }
                    existingItem.SetQuantity((int)nextQuantity);
                }

                if (addQuantity)
                {
                    _dbContext.CartAddOperations.Add(CartAddOperation.Create(
                        storeId, customerId, operationId!.Value, command.ProductId, command.VariantId, command.Quantity, now));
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
        IfMatchPrecondition? ifMatch = null,
        Guid? variantId = null)
    {
        var productHasVariants = await _dbContext.Products
            .AsNoTracking()
            .Where(p => p.StoreId == storeId && p.Id == productId)
            .Select(p => (bool?)p.HasVariants)
            .SingleOrDefaultAsync(cancellationToken);
        if (productHasVariants == true && !variantId.HasValue)
        {
            throw new StoreOperationException("VariantId is required to remove an item from a variant-enabled product.");
        }

        await ExecuteCartMutationAsync(
            storeId,
            customerId,
            operation: "RemoveItem",
            ifMatch,
            async (cart, now, ct) =>
            {
                if (cart is null)
                {
                    return false;
                }

                var matchingItems = cart.Items.Where(i => i.ProductId == productId).ToList();
                if (!variantId.HasValue && matchingItems.Count(i => i.VariantId.HasValue) > 1)
                {
                    throw new StoreOperationException("VariantId is required because this product has multiple cart lines.");
                }

                var item = variantId.HasValue
                    ? matchingItems.SingleOrDefault(i => i.VariantId == variantId.Value)
                    : matchingItems.SingleOrDefault(i => !i.VariantId.HasValue);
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
        IfMatchPrecondition? ifMatch = null)
    {
        await ExecuteCartMutationAsync(
            storeId,
            customerId,
            operation: "ClearCart",
            ifMatch,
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
        IfMatchPrecondition? ifMatch,
        Func<Cart?, DateTimeOffset, CancellationToken, Task<bool>> mutateAsync,
        CancellationToken cancellationToken)
    {
        var hasIfMatch = ifMatch is not null && !ifMatch.IsMissing;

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

                if (hasIfMatch)
                {
                    try
                    {
                        ifMatch!.EnsureMatches(EncodeVersion(cart?.RowVersion), resourceExists: true, resourceName: "cart");
                    }
                    catch (OrderPreconditionException ex)
                    {
                        _logger.LogWarning(
                            "CartStaleVersionRejected StoreId={StoreId} CartId={CartId} Operation={Operation}",
                            storeId,
                            currentCartId,
                            operation);
                        throw new CartConcurrencyConflictException(ex.Message, isPreconditionFailed: true, ex);
                    }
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

                if (hasIfMatch)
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

                if (hasIfMatch)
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
