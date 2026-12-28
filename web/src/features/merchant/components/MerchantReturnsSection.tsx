import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Check, ClipboardCheck, Inbox, PackageCheck, RefreshCw, RotateCcw, XCircle } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  ReturnItemDisposition,
  ReturnRefundStatus,
  ReturnRequestStatus,
  type CustomerReturnDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import Stepper, { Step } from '@/components/effects/Stepper';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount } from '@/lib/format';
import { isAbortError, toApiError } from './merchant-labels';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantFilterToolbar } from './shared/MerchantFilterToolbar';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MobileFilterSheet } from './shared/MobileFilterSheet';
import { MERCHANT_THEME_COLORS } from './shared/merchant-theme-colors';

interface MerchantReturnsSectionProps {
  slug: string;
  onNavigate: (to: string) => void;
}

export function MerchantReturnsSection({ slug, onNavigate }: MerchantReturnsSectionProps) {
  const { isAr, locale } = useAppPreferences();
  const [returnsList, setReturnsList] = useState<CustomerReturnDto[]>([]);
  const [statusFilter, setStatusFilter] = useState<ReturnRequestStatus | 'all'>('all');
  const appliedMobileKey = `${slug}|${statusFilter}`;
  const [mobileFiltersState, setMobileFiltersState] = useState<{ open: boolean; slug: string }>({
    open: false,
    slug,
  });
  const [mobileStatusDraftState, setMobileStatusDraftState] = useState<{
    baseKey: string;
    value: ReturnRequestStatus | 'all';
  } | null>(null);
  const mobileFiltersOpen = mobileFiltersState.open && mobileFiltersState.slug === slug;
  const mobileStatusDraft =
    mobileStatusDraftState && mobileStatusDraftState.baseKey === appliedMobileKey
      ? mobileStatusDraftState.value
      : statusFilter;

  const handleMobileFiltersOpenChange = (nextOpen: boolean) => {
    if (nextOpen) {
      setMobileStatusDraftState({ baseKey: appliedMobileKey, value: statusFilter });
      setMobileFiltersState({ open: true, slug });
      return;
    }
    setMobileStatusDraftState(null);
    setMobileFiltersState({ open: false, slug });
  };
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  const [inspectTarget, setInspectTarget] = useState<CustomerReturnDto | null>(null);
  const [dispositions, setDispositions] = useState<Record<string, ReturnItemDisposition>>({});
  const [targetVariants, setTargetVariants] = useState<Record<string, string>>({});
  const [refundTarget, setRefundTarget] = useState<CustomerReturnDto | null>(null);
  const [refundRef, setRefundRef] = useState('');

  const loadReturns = useCallback(
    async (signal?: AbortSignal) => {
      setLoading(true);
      setError(null);
      try {
        const res = await merchantApi.getReturns(
          slug,
          { status: statusFilter === 'all' ? undefined : statusFilter, page: 1, pageSize: 20 },
          signal
        );
        if (!signal?.aborted) {
          setReturnsList(res.items);
        }
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        setError(toApiError(err, 'Failed to load returns'));
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [slug, statusFilter]
  );

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) return loadReturns(controller.signal);
      return undefined;
    });
    return () => controller.abort();
  }, [loadReturns]);

  const runAction = async (id: string, fn: () => Promise<unknown>): Promise<boolean> => {
    setBusyId(id);
    setError(null);
    try {
      await fn();
      await loadReturns();
      return true;
    } catch (err) {
      setError(toApiError(err, 'Return action failed'));
      return false;
    } finally {
      setBusyId(null);
    }
  };

  const missingRequiredRestockTarget = Boolean(
    inspectTarget?.items.some(i => {
      const disp = dispositions[i.id] ?? ReturnItemDisposition.Restockable;
      return disp === ReturnItemDisposition.Restockable && i.requiresRestockTarget && !targetVariants[i.id];
    })
  );

  const handleInspectSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!inspectTarget || missingRequiredRestockTarget) return;
    const ok = await runAction(inspectTarget.id, () =>
      merchantApi.inspectReturn(
        slug,
        inspectTarget.id,
        inspectTarget.items.map(i => {
          const disp = dispositions[i.id] ?? ReturnItemDisposition.Restockable;
          const selectedTarget =
            disp === ReturnItemDisposition.Restockable && i.requiresRestockTarget
              ? targetVariants[i.id]
              : undefined;
          return selectedTarget
            ? { returnItemId: i.id, disposition: disp, targetVariantId: selectedTarget }
            : { returnItemId: i.id, disposition: disp };
        }),
        inspectTarget.version
      )
    );
    if (ok) {
      setInspectTarget(null);
      setTargetVariants({});
    }
  };

  const handleRefundSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!refundTarget || !refundRef.trim()) return;
    const ok = await runAction(refundTarget.id, () =>
      merchantApi.recordManualCodRefund(
        slug,
        refundTarget.id,
        {
          refundReference: refundRef.trim(),
          idempotencyKey: `ui-refund-${refundTarget.id}`,
        },
        refundTarget.version
      )
    );
    if (ok) {
      setRefundTarget(null);
    }
  };

  const statusLabel = (s: ReturnRequestStatus) => {
    switch (s) {
      case ReturnRequestStatus.Requested: return isAr ? 'قيد الطلب' : 'Requested';
      case ReturnRequestStatus.Approved: return isAr ? 'موافق عليه' : 'Approved';
      case ReturnRequestStatus.Rejected: return isAr ? 'مرفوض' : 'Rejected';
      case ReturnRequestStatus.Received: return isAr ? 'مستلم' : 'Received';
      case ReturnRequestStatus.Inspected: return isAr ? 'تم الفحص' : 'Inspected';
      case ReturnRequestStatus.Completed: return isAr ? 'مكتمل' : 'Completed';
    }
  };

  const getReturnStep = (ret: CustomerReturnDto): number | null => {
    switch (ret.status) {
      case ReturnRequestStatus.Requested:
        return 1;
      case ReturnRequestStatus.Approved:
        return 2;
      case ReturnRequestStatus.Received:
        return 3;
      case ReturnRequestStatus.Inspected:
        return ret.refundStatus === ReturnRefundStatus.Completed ? 5 : 4;
      case ReturnRequestStatus.Completed:
        return 5;
      case ReturnRequestStatus.Rejected:
      default:
        return null;
    }
  };

  return (
    <div className="flex flex-col gap-5">
      <MerchantPageHeader
        eyebrow={isAr ? 'ما بعد البيع' : 'After-Sales'}
        title={isAr ? 'المرتجعات والاسترداد' : 'Customer Returns & Refunds'}
        description={
          isAr
            ? 'إدارة طلبات الإرجاع، وفحص البضاعة المسترجعة، وتوثيق الاسترداد النقدي (COD).'
            : 'Manage customer return approvals, condition-based inventory restock, and manual COD refunds.'
        }
        leading={
          <span className="inline-flex size-10 items-center justify-center rounded-xl border border-[var(--merchant-primary)]/30 bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
            <RotateCcw className="size-5" aria-hidden="true" />
          </span>
        }
        actions={
          <Button
            type="button"
            size="sm"
            variant="outline"
            className="min-h-11 sm:min-h-[2.375rem]"
            onClick={() => void loadReturns()}
            disabled={loading}
          >
            <RefreshCw className={loading ? 'size-4 animate-spin' : 'size-4'} aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
        }
      />

      <Card>
        <CardContent className="py-3">
          <MerchantFilterToolbar
            search={
              <span className="text-xs font-medium text-[var(--merchant-text-muted)] tabular-nums">
                {isAr
                  ? `الطلبات المعروضة: ${returnsList.length}`
                  : `Showing: ${returnsList.length}`}
              </span>
            }
            desktopFilters={
              <Select
                dir={isAr ? 'rtl' : 'ltr'}
                value={String(statusFilter)}
                onValueChange={val =>
                  setStatusFilter(val === 'all' ? 'all' : (Number(val) as ReturnRequestStatus))
                }
              >
                <SelectTrigger
                  aria-label={isAr ? 'تصفية حسب حالة الإرجاع' : 'Filter by return status'}
                  className="h-9 min-w-[160px] text-xs"
                >
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{isAr ? 'جميع الحالات' : 'All Statuses'}</SelectItem>
                  <SelectItem value={String(ReturnRequestStatus.Requested)}>{statusLabel(ReturnRequestStatus.Requested)}</SelectItem>
                  <SelectItem value={String(ReturnRequestStatus.Approved)}>{statusLabel(ReturnRequestStatus.Approved)}</SelectItem>
                  <SelectItem value={String(ReturnRequestStatus.Rejected)}>{statusLabel(ReturnRequestStatus.Rejected)}</SelectItem>
                  <SelectItem value={String(ReturnRequestStatus.Received)}>{statusLabel(ReturnRequestStatus.Received)}</SelectItem>
                  <SelectItem value={String(ReturnRequestStatus.Inspected)}>{statusLabel(ReturnRequestStatus.Inspected)}</SelectItem>
                  <SelectItem value={String(ReturnRequestStatus.Completed)}>{statusLabel(ReturnRequestStatus.Completed)}</SelectItem>
                </SelectContent>
              </Select>
            }
            activeFilterCount={statusFilter === 'all' ? 0 : 1}
            filterLabel={isAr ? 'الفلاتر' : 'Filter Returns'}
            onOpenMobileFilters={() => handleMobileFiltersOpenChange(true)}
          />
        </CardContent>
      </Card>

      <MobileFilterSheet
        open={mobileFiltersOpen}
        onOpenChange={handleMobileFiltersOpenChange}
        title={isAr ? 'تصفية المرتجعات' : 'Filter Returns'}
        applyLabel={isAr ? 'تطبيق' : 'Apply'}
        resetLabel={isAr ? 'إعادة ضبط' : 'Reset'}
        closeOnReset={false}
        onReset={() =>
          setMobileStatusDraftState({ baseKey: appliedMobileKey, value: 'all' })
        }
        onApply={() => {
          const nextValue = mobileStatusDraft;
          setMobileStatusDraftState(null);
          if (nextValue !== statusFilter) {
            setStatusFilter(nextValue);
          }
        }}
      >
        <div className="space-y-1.5">
          <Label htmlFor="mobile-return-status" className="text-xs font-medium">
            {isAr ? 'حالة الإرجاع' : 'Return status'}
          </Label>
          <select
            id="mobile-return-status"
            value={String(mobileStatusDraft)}
            onChange={e =>
              setMobileStatusDraftState({
                baseKey: appliedMobileKey,
                value:
                  e.target.value === 'all'
                    ? 'all'
                    : (Number(e.target.value) as ReturnRequestStatus),
              })
            }
            className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-card px-3 text-sm"
          >
            <option value="all">{isAr ? 'جميع الحالات' : 'All Statuses'}</option>
            <option value={String(ReturnRequestStatus.Requested)}>{statusLabel(ReturnRequestStatus.Requested)}</option>
            <option value={String(ReturnRequestStatus.Approved)}>{statusLabel(ReturnRequestStatus.Approved)}</option>
            <option value={String(ReturnRequestStatus.Rejected)}>{statusLabel(ReturnRequestStatus.Rejected)}</option>
            <option value={String(ReturnRequestStatus.Received)}>{statusLabel(ReturnRequestStatus.Received)}</option>
            <option value={String(ReturnRequestStatus.Inspected)}>{statusLabel(ReturnRequestStatus.Inspected)}</option>
            <option value={String(ReturnRequestStatus.Completed)}>{statusLabel(ReturnRequestStatus.Completed)}</option>
          </select>
        </div>
      </MobileFilterSheet>

      {error && (
        <div className="flex flex-col gap-2">
          <ApiErrorBanner error={error} />
          <Button type="button" size="sm" variant="outline" className="self-start" onClick={() => void loadReturns()}>
            {isAr ? 'إعادة المحاولة' : 'Retry'}
          </Button>
        </div>
      )}

      <Card>
        <CardContent className="pt-6">
          {loading ? (
            <div className="flex flex-col gap-3" role="status" aria-label={isAr ? 'جاري تحميل المرتجعات...' : 'Loading returns...'}>
              <Skeleton className="h-24 w-full rounded-[var(--radius-control)]" />
              <Skeleton className="h-24 w-full rounded-[var(--radius-control)]" />
              <Skeleton className="h-24 w-full rounded-[var(--radius-control)]" />
            </div>
          ) : returnsList.length === 0 ? (
            <MerchantEmptyState
              icon={Inbox}
              title={
                statusFilter === 'all'
                  ? (isAr ? 'لا توجد طلبات إرجاع حالياً' : 'No return requests')
                  : (isAr ? 'لا توجد مرتجعات مطابقة' : 'No matching returns')
              }
              description={
                statusFilter === 'all'
                  ? (isAr
                      ? 'طلبات إرجاع العملاء بعد التسليم ستظهر هنا للمراجعة والفحص وتوثيق الاسترداد.'
                      : 'Customer return requests after delivery will appear here for inspection and refund tracking.')
                  : (isAr
                      ? 'جرّب اختيار حالة إرجاع أخرى أو عرض جميع الحالات.'
                      : 'Try selecting another status or clearing the active filter.')
              }
              primaryAction={
                statusFilter === 'all'
                  ? {
                      label: isAr ? 'عرض الطلبات' : 'View Orders',
                      onClick: () => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/orders`),
                    }
                  : {
                      label: isAr ? 'مسح الفلتر' : 'Clear Filter',
                      onClick: () => setStatusFilter('all'),
                    }
              }
            />
          ) : (
            <div className="flex flex-col gap-3">
              {returnsList.map(ret => (
                <div key={ret.id} className="flex flex-col gap-2 rounded-[var(--radius-control)] border border-border p-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex min-w-0 flex-col gap-0.5">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="text-sm font-semibold">
                          <bdi dir="ltr">{ret.returnNumber}</bdi>
                        </span>
                        <Badge variant="outline">{statusLabel(ret.status)}</Badge>
                        <Badge variant={ret.refundStatus === ReturnRefundStatus.Completed ? 'default' : 'secondary'}>
                          {ret.refundStatus === ReturnRefundStatus.Completed
                            ? isAr ? 'تم الاسترداد' : 'Refunded'
                            : isAr ? 'استرداد معلق' : 'Refund Pending'}
                        </Badge>
                      </div>
                      <div className="text-xs text-muted-foreground">
                        {isAr ? 'الطلب:' : 'Order:'}{' '}
                        <button
                          type="button"
                          className="underline hover:text-foreground"
                          onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/orders?orderId=${encodeURIComponent(ret.orderId)}`)}
                        >
                          <bdi dir="ltr">{ret.orderNumber}</bdi>
                        </button>
                        {' · '}
                        <span className="tabular-nums">
                          {formatMoneyAmount(ret.eligibleRefundAmount, locale, ret.currencyCode)}
                        </span>
                      </div>
                      {(ret.rejectionReason || ret.refundReference || ret.completedAtUtc) && (
                        <div className="flex flex-wrap items-center gap-x-3 gap-y-0.5 text-[11px] text-muted-foreground">
                          {ret.rejectionReason && (
                            <span className="text-[var(--merchant-danger)]">
                              {isAr ? 'سبب الرفض: ' : 'Rejection: '}
                              {ret.rejectionReason}
                            </span>
                          )}
                          {ret.refundReference && (
                            <span>
                              {isAr ? 'مرجع الاسترداد: ' : 'Refund ref: '}
                              <bdi dir="ltr">{ret.refundReference}</bdi>
                            </span>
                          )}
                          {ret.completedAtUtc && (
                            <span className="tabular-nums">
                              {isAr ? 'اكتمل في: ' : 'Completed: '}
                              {formatDateTime(new Date(ret.completedAtUtc), locale)}
                            </span>
                          )}
                        </div>
                      )}
                    </div>

                    <div className="flex flex-wrap items-center gap-1.5">
                      {ret.status === ReturnRequestStatus.Requested && (
                        <>
                          <Button
                            type="button"
                            size="sm"
                            variant="outline"
                            disabled={busyId === ret.id}
                            onClick={() => void runAction(ret.id, () => merchantApi.approveReturn(slug, ret.id, ret.version))}
                          >
                            <Check className="size-3.5" aria-hidden="true" />
                            <span>{isAr ? 'موافقة' : 'Approve'}</span>
                          </Button>
                          <Button
                            type="button"
                            size="sm"
                            variant="outline"
                            disabled={busyId === ret.id}
                            onClick={() =>
                              void runAction(ret.id, () => merchantApi.rejectReturn(slug, ret.id, 'Rejected by merchant', ret.version))
                            }
                          >
                            <XCircle className="size-3.5" aria-hidden="true" />
                            <span>{isAr ? 'رفض' : 'Reject'}</span>
                          </Button>
                        </>
                      )}
                      {ret.status === ReturnRequestStatus.Approved && (
                        <Button
                          type="button"
                          size="sm"
                          variant="outline"
                          disabled={busyId === ret.id}
                          onClick={() => void runAction(ret.id, () => merchantApi.receiveReturn(slug, ret.id, ret.version))}
                        >
                          <PackageCheck className="size-3.5" aria-hidden="true" />
                          <span>{isAr ? 'تأكيد الاستلام' : 'Mark Received'}</span>
                        </Button>
                      )}
                      {ret.status === ReturnRequestStatus.Received && (
                        <Button
                          type="button"
                          size="sm"
                          variant="outline"
                          disabled={busyId === ret.id}
                          onClick={() => {
                            const init: Record<string, ReturnItemDisposition> = {};
                            ret.items.forEach(i => {
                              init[i.id] = ReturnItemDisposition.Restockable;
                            });
                            setDispositions(init);
                            setTargetVariants({});
                            setInspectTarget(ret);
                          }}
                        >
                          <ClipboardCheck className="size-3.5" aria-hidden="true" />
                          <span>{isAr ? 'فحص وتحديد المصير' : 'Inspect Items'}</span>
                        </Button>
                      )}
                      {ret.status === ReturnRequestStatus.Inspected && ret.refundStatus !== ReturnRefundStatus.Completed && (
                        <Button
                          type="button"
                          size="sm"
                          disabled={busyId === ret.id}
                          onClick={() => {
                            setRefundRef('');
                            setRefundTarget(ret);
                          }}
                        >
                          {isAr ? 'توثيق استرداد COD' : 'Record Manual COD Refund'}
                        </Button>
                      )}
                    </div>
                  </div>

                  {(() => {
                    const step = getReturnStep(ret);
                    if (step === null) {
                      return (
                        <div className="rounded-lg border border-[var(--merchant-danger)]/40 bg-[var(--merchant-danger-soft)] px-3 py-2 text-xs text-[var(--merchant-danger)]">
                          {statusLabel(ret.status)}
                        </div>
                      );
                    }
                    return (
                      <div className="pt-1">
                        <Stepper
                          step={step}
                          indicator="numbers"
                          orientation="horizontal"
                          transition="fade"
                          linear={true}
                          disableStepIndicators={true}
                          showFooter={false}
                          theme="light"
                          accentColor={MERCHANT_THEME_COLORS.primary}
                          frame={false}
                          radius={10}
                          width="100%"
                        >
                          <Step title={isAr ? 'طلب' : 'Requested'} />
                          <Step title={isAr ? 'موافقة' : 'Approved'} />
                          <Step title={isAr ? 'استلام' : 'Received'} />
                          <Step title={isAr ? 'فحص' : 'Inspected'} />
                          <Step title={isAr ? 'استرداد' : 'Refunded'} />
                        </Stepper>
                      </div>
                    );
                  })()}
                </div>
              ))}
            </div>
          )}
        </CardContent>
      </Card>

      <Dialog open={inspectTarget !== null} onOpenChange={open => !open && setInspectTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'فحص عناصر المرتجع' : 'Inspect Return Items'}</DialogTitle>
            <DialogDescription>{inspectTarget?.returnNumber}</DialogDescription>
          </DialogHeader>
          <form onSubmit={e => void handleInspectSubmit(e)} className="flex flex-col gap-3">
            {inspectTarget?.items.map(item => {
              const currentDisposition = dispositions[item.id] ?? ReturnItemDisposition.Restockable;
              const needsTargetSelect =
                Boolean(item.requiresRestockTarget) &&
                currentDisposition === ReturnItemDisposition.Restockable;
              const availableTargets = item.availableRestockTargets ?? [];

              return (
                <div key={item.id} className="flex flex-col gap-2 rounded-lg border border-border/60 p-2.5 text-xs">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-medium">
                      {item.productName} × {item.quantity}
                    </span>
                    <select
                      aria-label={item.productName}
                      value={String(currentDisposition)}
                      onChange={e => {
                        const nextDisp = Number(e.target.value) as ReturnItemDisposition;
                        setDispositions(prev => ({
                          ...prev,
                          [item.id]: nextDisp,
                        }));
                        if (nextDisp !== ReturnItemDisposition.Restockable) {
                          setTargetVariants(prev => {
                            if (!(item.id in prev)) return prev;
                            const next = { ...prev };
                            delete next[item.id];
                            return next;
                          });
                        }
                      }}
                      className="h-8 rounded border border-input bg-card px-2 text-xs"
                    >
                      <option value={ReturnItemDisposition.Restockable}>{isAr ? 'صالح لإعادة التخزين' : 'Restockable'}</option>
                      <option value={ReturnItemDisposition.Damaged}>{isAr ? 'تالف' : 'Damaged'}</option>
                      <option value={ReturnItemDisposition.Unsellable}>{isAr ? 'غير صالح للبيع' : 'Unsellable'}</option>
                      <option value={ReturnItemDisposition.Quarantined}>{isAr ? 'محجور للفحص' : 'Quarantined'}</option>
                    </select>
                  </div>

                  {needsTargetSelect && (
                    <div className="flex flex-col gap-1">
                      <Label htmlFor={`ret-target-${item.id}`} className="text-[11px] text-muted-foreground">
                        {isAr ? 'وجهة إعادة التخزين (المتغير المستهدف)' : 'Restock Target Variant'}
                      </Label>
                      {availableTargets.length === 0 ? (
                        <p role="alert" className="text-[11px] text-[var(--merchant-danger)]">
                          {isAr
                            ? 'لا توجد متغيرات نشطة بمخزون لإعادة التخزين. اختر حالة أخرى أو أضف مخزوناً للمتغير.'
                            : 'No active variants with inventory are available for restock. Choose another disposition.'}
                        </p>
                      ) : (
                        <select
                          id={`ret-target-${item.id}`}
                          aria-label={`${item.productName} — ${isAr ? 'وجهة إعادة التخزين' : 'Restock Target Variant'}`}
                          value={targetVariants[item.id] ?? ''}
                          onChange={e =>
                            setTargetVariants(prev => ({
                              ...prev,
                              [item.id]: e.target.value,
                            }))
                          }
                          required
                          className="h-8 w-full rounded border border-input bg-card px-2 text-xs"
                        >
                          <option value="">
                            {isAr ? 'اختر المتغير لإعادة التخزين...' : 'Select restock target variant...'}
                          </option>
                          {availableTargets.map(target => (
                            <option key={target.variantId} value={target.variantId}>
                              {target.optionSummary}
                              {target.sku ? ` (${target.sku})` : ''}
                            </option>
                          ))}
                        </select>
                      )}
                    </div>
                  )}
                </div>
              );
            })}
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setInspectTarget(null)}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={busyId !== null || missingRequiredRestockTarget}>
                {isAr ? 'اعتماد الفحص' : 'Save Inspection'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog open={refundTarget !== null} onOpenChange={open => !open && setRefundTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'توثيق استرداد COD يدوياً' : 'Record Manual COD Refund'}</DialogTitle>
            <DialogDescription>
              {refundTarget
                ? `${refundTarget.returnNumber} — ${formatMoneyAmount(refundTarget.eligibleRefundAmount, locale, refundTarget.currencyCode)}`
                : ''}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={e => void handleRefundSubmit(e)} className="flex flex-col gap-3">
            <div className="flex flex-col gap-1">
              <Label htmlFor="ret-refund-ref">{isAr ? 'مرجع الإيصال / التحويل' : 'Refund Reference / Receipt'}</Label>
              <Input
                id="ret-refund-ref"
                value={refundRef}
                onChange={e => setRefundRef(e.target.value)}
                required
              />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setRefundTarget(null)}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={busyId !== null}>
                {isAr ? 'تأكيد الاسترداد' : 'Confirm Refund'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  );
}
