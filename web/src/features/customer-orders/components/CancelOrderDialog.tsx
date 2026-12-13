import type { OrderDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';

interface CancelOrderDialogProps {
  order: OrderDto | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  reason?: string;
  onReasonChange?: (value: string) => void;
  showReasonField?: boolean;
  cancelling: boolean;
  isAr: boolean;
  onConfirm: () => void;
}

export function CancelOrderDialog({
  order,
  open,
  onOpenChange,
  reason = '',
  onReasonChange,
  showReasonField = false,
  cancelling,
  isAr,
  onConfirm,
}: CancelOrderDialogProps) {
  return (
    <Dialog open={open} onOpenChange={nextOpen => !cancelling && onOpenChange(nextOpen)}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{isAr ? 'تأكيد إلغاء الطلب' : 'Confirm Order Cancellation'}</DialogTitle>
          <DialogDescription>
            {order ? (
              isAr ? (
                <>
                  هل تريد إلغاء الطلب{' '}
                  <bdi dir="ltr" className="font-mono font-semibold text-foreground">
                    {order.orderNumber}
                  </bdi>
                  ؟ يمكن إلغاء الطلبات قيد الانتظار فقط، ولا يمكن التراجع بعد التأكيد.
                </>
              ) : (
                <>
                  Cancel order{' '}
                  <bdi dir="ltr" className="font-mono font-semibold text-foreground">
                    {order.orderNumber}
                  </bdi>
                  ? Only pending orders can be cancelled, and this action cannot be undone.
                </>
              )
            ) : (
              ''
            )}
          </DialogDescription>
        </DialogHeader>

        {showReasonField && onReasonChange && (
          <div className="space-y-2">
            <Label htmlFor="customerCancelReason">
              {isAr ? 'سبب الإلغاء (اختياري)' : 'Cancellation reason (optional)'}
            </Label>
            <Textarea
              id="customerCancelReason"
              maxLength={500}
              value={reason}
              onChange={e => onReasonChange(e.target.value)}
              placeholder={isAr ? 'اختياري: اكتب سبب الإلغاء...' : 'Optional: share a reason...'}
            />
          </div>
        )}

        <DialogFooter>
          <Button
            type="button"
            variant="outline"
            disabled={cancelling}
            onClick={() => onOpenChange(false)}
          >
            {isAr ? 'تراجع' : 'Keep Order'}
          </Button>
          <Button
            type="button"
            variant="destructive"
            disabled={cancelling}
            onClick={onConfirm}
          >
            {cancelling
              ? isAr
                ? 'جارٍ الإلغاء...'
                : 'Cancelling...'
              : isAr
                ? 'تأكيد الإلغاء'
                : 'Confirm Cancellation'}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
