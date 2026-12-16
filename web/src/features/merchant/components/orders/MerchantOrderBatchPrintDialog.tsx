import { Printer } from 'lucide-react';
import type { OrderDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { formatNumber } from '@/lib/format';
import { MerchantOrderPackingSlip } from './MerchantOrderPackingSlip';

interface MerchantOrderBatchPrintDialogProps {
  slug: string;
  orders: OrderDto[];
  open: boolean;
  isAr: boolean;
  locale: string;
  onClose: () => void;
}

export function MerchantOrderBatchPrintDialog({
  slug,
  orders,
  open,
  isAr,
  locale,
  onClose,
}: MerchantOrderBatchPrintDialogProps) {
  return (
    <Dialog
      open={open}
      onOpenChange={nextOpen => {
        if (!nextOpen) onClose();
      }}
    >
      <DialogContent className="rf-merchant-portal flex max-h-[88vh] flex-col gap-0 overflow-hidden p-0 sm:max-w-3xl print:static print:max-h-none print:translate-none print:overflow-visible print:border-0 print:shadow-none">
        <DialogHeader className="shrink-0 border-b border-border px-6 pt-6 pb-4 print:hidden">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="space-y-1">
              <DialogTitle>
                {isAr ? 'طباعة بوالص التجهيز المجمعة' : 'Batch Packing Slips'}
              </DialogTitle>
              <DialogDescription>
                {isAr
                  ? `معاينة غير معدّلة لحالة الطلبات (${formatNumber(orders.length, locale)} طلبات محددة).`
                  : `Non-mutating fulfillment print preview for ${formatNumber(orders.length, locale)} selected orders.`}
              </DialogDescription>
            </div>
            <Button type="button" size="sm" onClick={() => window.print()} disabled={orders.length === 0}>
              <Printer className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'طباعة الكل' : 'Print All'}</span>
            </Button>
          </div>
        </DialogHeader>

        <div className="flex-1 space-y-5 overflow-y-auto px-6 py-4 print:overflow-visible">
          {orders.map(order => (
            <div key={order.id} className="break-after-page last:break-after-auto">
              <MerchantOrderPackingSlip
                slug={slug}
                order={order}
                isAr={isAr}
                locale={locale}
                embedded
              />
            </div>
          ))}
        </div>
      </DialogContent>
    </Dialog>
  );
}
