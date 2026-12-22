import { useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import {
  DeliveryFailureReasonCode,
  FulfillmentStatus,
  type OrderDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { formatNumber } from '@/lib/format';
import {
  getFulfillmentStatusPresentation,
  isConcurrencyConflictError,
  toApiError,
} from '../merchant-labels';

export function useMerchantOrderActions({
  slug,
  isAr,
  locale,
  maxReasonLength,
  applyUpdatedOrder,
  refreshOrdersAfterConflict,
  setConflictError,
}: {
  slug: string;
  isAr: boolean;
  locale: string;
  maxReasonLength: number;
  applyUpdatedOrder: (updated: OrderDto) => void;
  refreshOrdersAfterConflict: () => Promise<void>;
  setConflictError: (err: ApiError | null) => void;
}) {
  const [mutationError, setMutationError] = useState<ApiError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busyOrderIds, setBusyOrderIds] = useState<Record<string, boolean>>({});

  // Reject Order Dialog State
  const [rejectTarget, setRejectTarget] = useState<OrderDto | null>(null);
  const [rejectReason, setRejectReason] = useState('');
  const [rejectValidationError, setRejectValidationError] = useState<string | null>(null);
  const [rejectDialogApiError, setRejectDialogApiError] = useState<ApiError | null>(null);
  const [rejectSubmitting, setRejectSubmitting] = useState(false);

  // Mark Delivery Failed Dialog State
  const [failTarget, setFailTarget] = useState<OrderDto | null>(null);
  const [failReasonCode, setFailReasonCode] = useState<string>(
    String(DeliveryFailureReasonCode.CustomerUnavailable)
  );
  const [failNote, setFailNote] = useState('');
  const [failValidationError, setFailValidationError] = useState<string | null>(null);
  const [failDialogApiError, setFailDialogApiError] = useState<ApiError | null>(null);
  const [failSubmitting, setFailSubmitting] = useState(false);

  // Order Details Dialog State
  const [detailsOrder, setDetailsOrder] = useState<OrderDto | null>(null);
  const [detailsLoading, setDetailsLoading] = useState(false);

  const setOrderBusy = (orderId: string, busy: boolean) => {
    setBusyOrderIds(prev => {
      if (busy) return { ...prev, [orderId]: true };
      const next = { ...prev };
      delete next[orderId];
      return next;
    });
  };

  const handleConfirmOrder = async (order: OrderDto) => {
    if (busyOrderIds[order.id]) return;
    setOrderBusy(order.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      const updated = await merchantApi.confirmOrder(slug, order.id, order.version);
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم تأكيد الطلب ${order.orderNumber} بنجاح.`
          : `Order ${order.orderNumber} confirmed.`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to confirm order');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setOrderBusy(order.id, false);
    }
  };

  const handleAdvanceFulfillment = async (
    order: OrderDto,
    nextStatus: FulfillmentStatus
  ) => {
    if (busyOrderIds[order.id]) return;
    setOrderBusy(order.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      const updated = await merchantApi.advanceFulfillment(
        slug,
        order.id,
        { nextStatus },
        order.version
      );
      applyUpdatedOrder(updated);
      const nextPres = getFulfillmentStatusPresentation(updated.fulfillmentStatus, isAr);
      setNotice(
        isAr
          ? `تم تحديث تنفيذ الطلب ${order.orderNumber} إلى «${nextPres.label}».`
          : `Order ${order.orderNumber} fulfillment updated to "${nextPres.label}".`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update fulfillment');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setOrderBusy(order.id, false);
    }
  };

  const handleCollectPayment = async (order: OrderDto) => {
    if (busyOrderIds[order.id]) return;
    setOrderBusy(order.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      const updated = await merchantApi.collectPayment(slug, order.id, order.version);
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم تسجيل تحصيل الدفع عند الاستلام وإكمال الطلب ${order.orderNumber}.`
          : `COD payment collected and order ${order.orderNumber} completed.`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to collect COD payment');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setOrderBusy(order.id, false);
    }
  };

  const openRejectDialog = (order: OrderDto) => {
    setRejectTarget(order);
    setRejectReason('');
    setRejectValidationError(null);
    setRejectDialogApiError(null);
  };

  const handleSubmitReject = async (e: FormEvent) => {
    e.preventDefault();
    if (!rejectTarget || rejectSubmitting) return;

    const trimmed = rejectReason.trim();
    if (!trimmed) {
      setRejectValidationError(
        isAr
          ? 'سبب الرفض مطلوب ولا يمكن أن يكون فارغاً.'
          : 'Rejection reason is required and cannot be blank.'
      );
      return;
    }
    if (trimmed.length > maxReasonLength) {
      setRejectValidationError(
        isAr
          ? `يجب ألا يتجاوز سبب الرفض ${formatNumber(maxReasonLength, locale)} حرف.`
          : `Rejection reason must not exceed ${formatNumber(maxReasonLength, locale)} characters.`
      );
      return;
    }

    setRejectValidationError(null);
    setRejectDialogApiError(null);
    setRejectSubmitting(true);
    setOrderBusy(rejectTarget.id, true);
    setConflictError(null);
    setMutationError(null);

    try {
      const updated = await merchantApi.rejectOrder(
        slug,
        rejectTarget.id,
        trimmed,
        rejectTarget.version
      );
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم رفض الطلب ${rejectTarget.orderNumber} وتحرير المخزون المحجوز.`
          : `Order ${rejectTarget.orderNumber} rejected and reserved stock released.`
      );
      setRejectTarget(null);
      setRejectReason('');
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to reject order');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setRejectTarget(null);
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setRejectDialogApiError(apiErr);
      }
    } finally {
      setRejectSubmitting(false);
      setOrderBusy(rejectTarget.id, false);
    }
  };

  const openFailDeliveryDialog = (order: OrderDto) => {
    setFailTarget(order);
    setFailReasonCode(String(DeliveryFailureReasonCode.CustomerUnavailable));
    setFailNote('');
    setFailValidationError(null);
    setFailDialogApiError(null);
  };

  const handleSubmitDeliveryFailure = async (e: FormEvent) => {
    e.preventDefault();
    if (!failTarget || failSubmitting) return;

    const parsedReason = Number(failReasonCode) as DeliveryFailureReasonCode;
    if (!parsedReason) {
      setFailValidationError(
        isAr ? 'يرجى اختيار سبب فشل التوصيل.' : 'Please select a valid delivery failure reason.'
      );
      return;
    }
    const trimmedNote = failNote.trim();
    if (trimmedNote.length > maxReasonLength) {
      setFailValidationError(
        isAr
          ? `يجب ألا تتجاوز الملاحظة ${formatNumber(maxReasonLength, locale)} حرف.`
          : `Note must not exceed ${formatNumber(maxReasonLength, locale)} characters.`
      );
      return;
    }

    setFailValidationError(null);
    setFailDialogApiError(null);
    setFailSubmitting(true);
    setOrderBusy(failTarget.id, true);
    setConflictError(null);

    try {
      const updated = await merchantApi.advanceFulfillment(
        slug,
        failTarget.id,
        {
          nextStatus: FulfillmentStatus.Failed,
          failureReasonCode: parsedReason,
          failureNote: trimmedNote || null,
        },
        failTarget.version
      );
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم تسجيل فشل توصيل الطلب ${failTarget.orderNumber}.`
          : `Delivery failure recorded for order ${failTarget.orderNumber}.`
      );
      setFailTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to record delivery failure');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setFailTarget(null);
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setFailDialogApiError(apiErr);
      }
    } finally {
      setFailSubmitting(false);
      setOrderBusy(failTarget.id, false);
    }
  };

  const handleOpenDetails = async (order: OrderDto) => {
    setDetailsOrder(order);
    setDetailsLoading(true);
    try {
      const detailed = await merchantApi.getOrderById(slug, order.id);
      applyUpdatedOrder(detailed);
    } catch {
      // Keep list-level order snapshot visible if detail refresh fails
    } finally {
      setDetailsLoading(false);
    }
  };

  return {
    mutationError,
    notice,
    setNotice,
    busyOrderIds,
    rejectTarget,
    setRejectTarget,
    rejectReason,
    setRejectReason,
    rejectValidationError,
    setRejectValidationError,
    rejectDialogApiError,
    rejectSubmitting,
    failTarget,
    setFailTarget,
    failReasonCode,
    setFailReasonCode,
    failNote,
    setFailNote,
    failValidationError,
    failDialogApiError,
    failSubmitting,
    detailsOrder,
    setDetailsOrder,
    detailsLoading,
    handleConfirmOrder,
    handleAdvanceFulfillment,
    handleCollectPayment,
    openRejectDialog,
    handleSubmitReject,
    openFailDeliveryDialog,
    handleSubmitDeliveryFailure,
    handleOpenDetails,
  };
}
