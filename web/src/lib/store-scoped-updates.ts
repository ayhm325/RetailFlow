interface StoreScopedUpdateOptions {
  slug: string;
  storageKey: string;
  updatedEventName: string;
  onUpdate: () => void;
}

/**
 * Subscribe to same-tab and cross-tab changes for one store-scoped cache.
 * Storage events are accepted only for the exact key; custom events are
 * accepted only for the matching tenant slug.
 */
export function subscribeToStoreScopedUpdates({
  slug,
  storageKey,
  updatedEventName,
  onUpdate,
}: StoreScopedUpdateOptions): () => void {
  const handleStorage = (event: StorageEvent) => {
    if (event.key === storageKey) onUpdate();
  };

  const handleStoreUpdate = (event: Event) => {
    const detail = (event as CustomEvent<{ slug?: string }>).detail;
    if (detail?.slug === slug) onUpdate();
  };

  window.addEventListener('storage', handleStorage);
  window.addEventListener(updatedEventName, handleStoreUpdate);

  return () => {
    window.removeEventListener('storage', handleStorage);
    window.removeEventListener(updatedEventName, handleStoreUpdate);
  };
}
