import { useCallback, useMemo, useState } from 'react';
import type { OrderDto } from '@/api/contracts';

export function useMerchantOrderSelection({
  visibleOrders,
  selectionScopeKey,
}: {
  visibleOrders: OrderDto[];
  selectionScopeKey: string;
}) {
  // Non-mutating bulk order selection (ORD-016 / DEC-012 Option A)
  const [selectedOrderMap, setSelectedOrderMap] = useState<Record<string, OrderDto>>({});
  const [batchPrintOpen, setBatchPrintOpen] = useState(false);

  const [prevSelectionScopeKey, setPrevSelectionScopeKey] = useState(selectionScopeKey);
  if (selectionScopeKey !== prevSelectionScopeKey) {
    setPrevSelectionScopeKey(selectionScopeKey);
    setSelectedOrderMap({});
    setBatchPrintOpen(false);
  }

  const selectedOrders = useMemo(() => Object.values(selectedOrderMap), [selectedOrderMap]);
  const allVisibleSelected =
    visibleOrders.length > 0 && visibleOrders.every(o => Boolean(selectedOrderMap[o.id]));
  const someVisibleSelected =
    visibleOrders.some(o => Boolean(selectedOrderMap[o.id])) && !allVisibleSelected;

  const toggleOrderSelection = useCallback((order: OrderDto) => {
    setSelectedOrderMap(prev => {
      if (prev[order.id]) {
        const next = { ...prev };
        delete next[order.id];
        return next;
      }
      return { ...prev, [order.id]: order };
    });
  }, []);

  const toggleSelectAllVisible = useCallback(() => {
    setSelectedOrderMap(prev => {
      if (visibleOrders.length === 0) return prev;
      const allSelected = visibleOrders.every(o => Boolean(prev[o.id]));
      const next = { ...prev };
      if (allSelected) {
        for (const order of visibleOrders) {
          delete next[order.id];
        }
      } else {
        for (const order of visibleOrders) {
          next[order.id] = order;
        }
      }
      return next;
    });
  }, [visibleOrders]);

  const clearSelection = useCallback(() => {
    setSelectedOrderMap({});
    setBatchPrintOpen(false);
  }, []);

  const syncSelectedOrderItems = useCallback((items: OrderDto[]) => {
    setSelectedOrderMap(prev => {
      if (Object.keys(prev).length === 0) return prev;
      let changed = false;
      const next = { ...prev };
      for (const item of items) {
        if (next[item.id] && next[item.id] !== item) {
          next[item.id] = item;
          changed = true;
        }
      }
      return changed ? next : prev;
    });
  }, []);

  const updateSelectedOrder = useCallback((updated: OrderDto) => {
    setSelectedOrderMap(prev => (prev[updated.id] ? { ...prev, [updated.id]: updated } : prev));
  }, []);

  return {
    selectedOrderMap,
    selectedOrders,
    batchPrintOpen,
    setBatchPrintOpen,
    allVisibleSelected,
    someVisibleSelected,
    toggleOrderSelection,
    toggleSelectAllVisible,
    clearSelection,
    syncSelectedOrderItems,
    updateSelectedOrder,
  };
}
