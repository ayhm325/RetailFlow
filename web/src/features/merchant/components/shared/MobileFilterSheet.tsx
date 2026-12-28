import type { ReactNode } from 'react';
import { Button } from '@/components/ui/button';
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetFooter,
  SheetHeader,
  SheetTitle,
} from '@/components/ui/sheet';

export interface MobileFilterSheetProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description?: string;
  children: ReactNode;
  applyLabel: string;
  resetLabel: string;
  onReset: () => void;
  onApply?: () => void;
  /** When false, Reset updates draft values and keeps the Sheet open until Apply. */
  closeOnReset?: boolean;
}

/**
 * Unified mobile filter sheet backed by the shared edge-anchored Sheet primitive.
 * Enforces clean wrapping, 44px touch targets, and explicit Reset / Apply actions.
 */
export function MobileFilterSheet({
  open,
  onOpenChange,
  title,
  description,
  children,
  applyLabel,
  resetLabel,
  onReset,
  onApply,
  closeOnReset = true,
}: MobileFilterSheetProps) {
  return (
    <Sheet open={open} onOpenChange={onOpenChange}>
      <SheetContent
        side="bottom"
        data-slot="mobile-filter-sheet"
        className="rf-merchant-portal max-h-[88dvh] gap-4 overflow-y-auto p-5"
      >
        <SheetHeader className="text-start">
          <SheetTitle className="text-base font-semibold">{title}</SheetTitle>
          {description && (
            <SheetDescription className="text-xs">{description}</SheetDescription>
          )}
        </SheetHeader>

        <div className="min-h-0 flex-1 space-y-4 overflow-y-auto">{children}</div>

        <SheetFooter className="flex-row items-center gap-2 border-t border-border pt-3 sm:justify-between">
          <Button
            type="button"
            variant="outline"
            className="min-h-11 flex-1"
            onClick={() => {
              onReset();
              if (closeOnReset) onOpenChange(false);
            }}
          >
            {resetLabel}
          </Button>
          <Button
            type="button"
            className="min-h-11 flex-1"
            onClick={() => {
              onApply?.();
              onOpenChange(false);
            }}
          >
            {applyLabel}
          </Button>
        </SheetFooter>
      </SheetContent>
    </Sheet>
  );
}
