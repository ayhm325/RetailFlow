using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Infrastructure.Stores;

public sealed partial class MerchantOverviewService
{
    internal static (
        MerchantOperationalSnapshotDto Operational,
        MerchantOrderPipelineDto Pipeline,
        MerchantCodOperationalSnapshotDto Cod) BuildOrderSnapshots(
        IEnumerable<(OrderStatus OrderStatus, FulfillmentStatus FulfillmentStatus, PaymentStatus PaymentStatus, int Count, decimal TotalSum)> rows)
    {
        int totalOrders = 0;
        int pendingCount = 0;
        int confirmedCount = 0;
        int confirmedUnfulfilledCount = 0;
        int preparingCount = 0;
        int outForDeliveryCount = 0;
        int readyForPickupCount = 0;
        int deliveredAwaitingCodCount = 0;
        int pickedUpAwaitingCodCount = 0;
        int failedDeliveryCount = 0;
        int completedCount = 0;
        int cancelledCount = 0;
        int rejectedCount = 0;
        decimal confirmedUnpaidCodExposure = 0m;
        int awaitingCodOrderCount = 0;
        decimal awaitingCodOrderTotal = 0m;
        int collectedOrderCount = 0;
        decimal collectedTotal = 0m;

        int fUnfulfilled = 0, fPreparing = 0, fOutForDelivery = 0, fReadyForPickup = 0;
        int fDelivered = 0, fPickedUp = 0, fFailed = 0, fCancelled = 0;
        int pPending = 0, pCollected = 0, pVoided = 0;

        foreach (var row in rows)
        {
            totalOrders += row.Count;

            switch (row.OrderStatus)
            {
                case OrderStatus.Pending:
                    pendingCount += row.Count;
                    break;
                case OrderStatus.Confirmed:
                    confirmedCount += row.Count;
                    if (row.PaymentStatus == PaymentStatus.Pending)
                    {
                        confirmedUnpaidCodExposure += row.TotalSum;
                    }

                    switch (row.FulfillmentStatus)
                    {
                        case FulfillmentStatus.Unfulfilled:
                            confirmedUnfulfilledCount += row.Count;
                            break;
                        case FulfillmentStatus.Preparing:
                            preparingCount += row.Count;
                            break;
                        case FulfillmentStatus.OutForDelivery:
                            outForDeliveryCount += row.Count;
                            break;
                        case FulfillmentStatus.ReadyForPickup:
                            readyForPickupCount += row.Count;
                            break;
                        case FulfillmentStatus.Delivered:
                            deliveredAwaitingCodCount += row.Count;
                            if (row.PaymentStatus == PaymentStatus.Pending)
                            {
                                awaitingCodOrderCount += row.Count;
                                awaitingCodOrderTotal += row.TotalSum;
                            }
                            break;
                        case FulfillmentStatus.PickedUp:
                            pickedUpAwaitingCodCount += row.Count;
                            if (row.PaymentStatus == PaymentStatus.Pending)
                            {
                                awaitingCodOrderCount += row.Count;
                                awaitingCodOrderTotal += row.TotalSum;
                            }
                            break;
                        case FulfillmentStatus.Failed:
                            failedDeliveryCount += row.Count;
                            break;
                    }
                    break;
                case OrderStatus.Completed:
                    completedCount += row.Count;
                    break;
                case OrderStatus.Cancelled:
                    cancelledCount += row.Count;
                    break;
                case OrderStatus.Rejected:
                    rejectedCount += row.Count;
                    break;
            }

            switch (row.FulfillmentStatus)
            {
                case FulfillmentStatus.Unfulfilled: fUnfulfilled += row.Count; break;
                case FulfillmentStatus.Preparing: fPreparing += row.Count; break;
                case FulfillmentStatus.OutForDelivery: fOutForDelivery += row.Count; break;
                case FulfillmentStatus.ReadyForPickup: fReadyForPickup += row.Count; break;
                case FulfillmentStatus.Delivered: fDelivered += row.Count; break;
                case FulfillmentStatus.PickedUp: fPickedUp += row.Count; break;
                case FulfillmentStatus.Failed: fFailed += row.Count; break;
                case FulfillmentStatus.Cancelled: fCancelled += row.Count; break;
            }

            switch (row.PaymentStatus)
            {
                case PaymentStatus.Pending:
                    pPending += row.Count;
                    break;
                case PaymentStatus.Collected:
                    pCollected += row.Count;
                    collectedOrderCount += row.Count;
                    collectedTotal += row.TotalSum;
                    break;
                case PaymentStatus.Voided:
                    pVoided += row.Count;
                    break;
            }
        }

        var operational = new MerchantOperationalSnapshotDto(
            totalOrders,
            pendingCount,
            confirmedUnfulfilledCount,
            preparingCount,
            outForDeliveryCount,
            readyForPickupCount,
            deliveredAwaitingCodCount,
            pickedUpAwaitingCodCount,
            failedDeliveryCount,
            completedCount,
            cancelledCount,
            rejectedCount);

        var pipeline = new MerchantOrderPipelineDto(
            new CommercialOrderLifecycleCountsDto(pendingCount, confirmedCount, completedCount, rejectedCount, cancelledCount),
            new FulfillmentPipelineCountsDto(fUnfulfilled, fPreparing, fOutForDelivery, fReadyForPickup, fDelivered, fPickedUp, fFailed, fCancelled),
            new PaymentCollectionCountsDto(pPending, pCollected, pVoided));

        var cod = new MerchantCodOperationalSnapshotDto(
            confirmedUnpaidCodExposure,
            awaitingCodOrderCount,
            awaitingCodOrderTotal,
            collectedOrderCount,
            collectedTotal);

        return (operational, pipeline, cod);
    }
}
