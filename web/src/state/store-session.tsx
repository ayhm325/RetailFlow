import { useCallback, useEffect, useState } from 'react';
import { ApiError, registerUnauthorizedHandler } from '@/api/client';
import type { AuthenticatedUserDto, PublicStoreIdentityDto } from '@/api/contracts';
import { storeAuthApi, storePublicApi } from '@/api/endpoints';

export interface StoreSessionState {
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  loading: boolean;
  error: ApiError | null;
  refresh: () => void;
  setUser: (user: AuthenticatedUserDto | null) => void;
  logout: () => Promise<void>;
}

interface LoadedSession {
  key: string;
  slug: string;
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  error: ApiError | null;
}

export function useStoreSession(slug: string | null): StoreSessionState {
  const [tick, setTick] = useState(0);
  const [loaded, setLoaded] = useState<LoadedSession | null>(null);
  const requestKey = slug ? `${slug}:${tick}` : '';

  useEffect(() => {
    registerUnauthorizedHandler(() => {
      setLoaded(prev => (prev ? { ...prev, user: null } : prev));
    });
    return () => registerUnauthorizedHandler(null);
  }, []);

  useEffect(() => {
    if (!slug) return;
    const controller = new AbortController();

    Promise.allSettled([
      storePublicApi.getIdentity(slug, controller.signal),
      storeAuthApi.me(slug, controller.signal),
    ]).then(([storeRes, meRes]) => {
      if (controller.signal.aborted) return;

      let nextStore: PublicStoreIdentityDto | null = null;
      let nextError: ApiError | null = null;

      if (storeRes.status === 'fulfilled') {
        nextStore = storeRes.value;
      } else if (!(storeRes.reason instanceof DOMException && storeRes.reason.name === 'AbortError')) {
        nextError =
          storeRes.reason instanceof ApiError
            ? storeRes.reason
            : new ApiError(0, undefined, 'Failed to load store');
      }

      const nextUser = meRes.status === 'fulfilled' ? meRes.value : null;
      setLoaded({ key: requestKey, slug, store: nextStore, user: nextUser, error: nextError });
    });

    return () => controller.abort();
  }, [slug, requestKey]);

  const logout = useCallback(async () => {
    if (!slug) return;
    await storeAuthApi.logout(slug);
    setLoaded(prev => (prev && prev.slug === slug ? { ...prev, user: null } : prev));
  }, [slug]);

  const isCurrentSlug = Boolean(slug) && loaded?.slug === slug;

  return {
    store: isCurrentSlug ? loaded!.store : null,
    user: isCurrentSlug ? loaded!.user : null,
    loading: Boolean(slug) && loaded?.key !== requestKey,
    error: isCurrentSlug ? loaded!.error : null,
    refresh: () => setTick(t => t + 1),
    setUser: nextUser =>
      setLoaded(prev =>
        slug
          ? {
              key: requestKey,
              slug,
              store: prev && prev.slug === slug ? prev.store : null,
              user: nextUser,
              error: prev && prev.slug === slug ? prev.error : null,
            }
          : prev
      ),
    logout,
  };
}
