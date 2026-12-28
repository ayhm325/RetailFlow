using System.Security.Cryptography;
using System.Text;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using RetailFlow.Application.Orders;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

public sealed partial class CheckoutService
{
    private async Task<ReconciliationResult> ReconcileInNewScopeAsync(
        Guid storeId,
        Guid claimId)
    {
        try
        {
            using var cts = new CancellationTokenSource(ReconciliationTimeout);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var freshDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            var freshClaim = await freshDb.CheckoutRequests
                .AsNoTracking()
                .SingleOrDefaultAsync(r => r.Id == claimId && r.StoreId == storeId, cts.Token);

            if (freshClaim is null)
            {
                return new ReconciliationResult(ReconciliationStatus.NotCompleted, null);
            }

            if (freshClaim.Status == CheckoutRequestStatus.Completed && freshClaim.OrderId.HasValue)
            {
                var order = await LoadOrderDtoAsync(freshDb, storeId, freshClaim.OrderId.Value, cts.Token);
                if (order is not null)
                {
                    return new ReconciliationResult(ReconciliationStatus.Completed, order);
                }
            }

            if (freshClaim.Status == CheckoutRequestStatus.InProgress)
            {
                return new ReconciliationResult(ReconciliationStatus.StillInProgress, null);
            }

            return new ReconciliationResult(ReconciliationStatus.NotCompleted, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Read-After-Error reconciliation failed for ClaimId={ClaimId}.", claimId);
            return new ReconciliationResult(ReconciliationStatus.Inconclusive, null);
        }
    }

    private static async Task<OrderDto?> LoadOrderDtoAsync(
        RetailFlowDbContext db,
        Guid storeId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

        return order is null ? null : OrderService.Map(order);
    }

    private static string ComputeRequestHash(
        Guid storeId,
        Guid customerId,
        CheckoutCommand command,
        string cartSignature)
    {
        var canonical = $"{storeId:N}|{customerId:N}|{(int)command.FulfillmentMode}|{command.DeliveryZoneId:N}|{command.DeliveryAddress?.Trim()}|{command.CustomerPhone?.Trim()}|{cartSignature}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes);
    }

    private static bool IsCheckoutRequestUniqueViolation(DbUpdateException ex, CheckoutRequest pendingClaim)
    {
        if (ex.InnerException is not SqlException sqlEx || sqlEx.Number is not (2601 or 2627))
        {
            return false;
        }

        if (ex.Entries.Count != 1 || !ReferenceEquals(ex.Entries[0].Entity, pendingClaim))
        {
            return false;
        }

        return sqlEx.Message.Contains(
            "UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey",
            StringComparison.OrdinalIgnoreCase);
    }
}
