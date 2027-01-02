import { useCallback, useEffect, useRef, useState } from 'react';
import { ApiError, registerUnauthorizedHandler } from '@/api/client';
import type {
  AuthenticatedUserDto,
  MfaChallengeStatusDto,
  PublicStoreIdentityDto,
} from '@/api/contracts';
import { storePublicApi } from '@/api/endpoints';
import { getStorePortalAuthApi } from '@/api/endpoints/store-portal-auth.api';

export type StoreAuthStatus =
  | 'loading'
  | 'authenticated'
  | 'mfa-enrollment-required'
  | 'mfa-verification-required'
  | 'anonymous'
  | 'tenant-mismatch'
  | 'error';

export interface StoreSessionState {
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  mfaChallenge: MfaChallengeStatusDto | null;
  loading: boolean;
  error: ApiError | null;
  authStatus: StoreAuthStatus;
  authError: ApiError | null;
  logoutError: ApiError | null;
  lastAuthenticatedSlug: string | null;
  refresh: () => void;
  setUser: (user: AuthenticatedUserDto | null) => void;
  logout: () => Promise<void>;
  logoutFromSlug: (targetSlug: string) => Promise<void>;
  clearLogoutError: () => void;
}

interface LoadedSession {
  key: string;
  slug: string;
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  mfaChallenge: MfaChallengeStatusDto | null;
  error: ApiError | null;
  authStatus: StoreAuthStatus;
  authError: ApiError | null;
}

function isAbortError(reason: unknown): boolean {
  return reason instanceof DOMException && reason.name === 'AbortError';
}

function toApiError(reason: unknown, fallbackMessage: string): ApiError {
  return reason instanceof ApiError ? reason : new ApiError(0, undefined, fallbackMessage);
}

export function useStoreSession(slug: string | null): StoreSessionState {
  const [tick, setTick] = useState(0);
  const [loaded, setLoaded] = useState<LoadedSession | null>(null);
  const [logoutErrorState, setLogoutErrorState] = useState<{ slug: string; error: ApiError } | null>(null);
  const [lastAuthenticatedSlug, setLastAuthenticatedSlug] = useState<string | null>(null);
  const loadedRef = useRef<LoadedSession | null>(null);
  const activeSlugRef = useRef<string | null>(slug);

  useEffect(() => {
    loadedRef.current = loaded;
  }, [loaded]);

  useEffect(() => {
    activeSlugRef.current = slug;
  }, [slug]);

  const requestKey = slug ? `${slug}:${tick}` : '';

  useEffect(() => {
    registerUnauthorizedHandler(() => {
      setLoaded(prev => {
        if (!prev || prev.slug !== activeSlugRef.current) {
          return prev;
        }
        return {
          ...prev,
          user: null,
          authStatus: 'anonymous',
          authError: null,
        };
      });
    });
    return () => registerUnauthorizedHandler(null);
  }, []);

  useEffect(() => {
    if (!slug) return;
    const controller = new AbortController();

    const portalAuthApi = getStorePortalAuthApi();
    Promise.allSettled([
      storePublicApi.getIdentity(slug, controller.signal),
      portalAuthApi.me(slug, controller.signal),
    ]).then(async ([storeRes, meRes]) => {
      if (controller.signal.aborted) return;

      const prevForSameSlug = loadedRef.current?.slug === slug ? loadedRef.current : null;

      let nextStore: PublicStoreIdentityDto | null = null;
      let nextError: ApiError | null = null;

      if (storeRes.status === 'fulfilled') {
        nextStore = storeRes.value;
      } else if (!isAbortError(storeRes.reason)) {
        nextError = toApiError(storeRes.reason, 'Failed to load store');
      }

      let nextUser: AuthenticatedUserDto | null = null;
      let nextMfaChallenge: MfaChallengeStatusDto | null = null;
      let nextAuthStatus: StoreAuthStatus = 'anonymous';
      let nextAuthError: ApiError | null = null;

      if (meRes.status === 'fulfilled') {
        nextUser = meRes.value;
        nextAuthStatus = 'authenticated';
        nextAuthError = null;
        setLastAuthenticatedSlug(slug);
      } else if (!isAbortError(meRes.reason)) {
        const err = toApiError(meRes.reason, 'Failed to verify session');
        if (err.status === 401) {
          nextUser = null;
          nextAuthStatus = 'anonymous';
          nextAuthError = null;
          try {
            const challenge = await getStorePortalAuthApi().getMfaChallenge(slug, controller.signal);
            if (!controller.signal.aborted && challenge?.active && challenge.mfaChallengeType) {
              nextMfaChallenge = challenge;
              nextAuthStatus =
                challenge.mfaChallengeType === 'enrollment'
                  ? 'mfa-enrollment-required'
                  : 'mfa-verification-required';
            }
          } catch {
            // If challenge probe fails or is unavailable, remain anonymous without failing store load.
          }
        } else if (err.status === 403) {
          nextUser = null;
          nextAuthStatus = 'tenant-mismatch';
          nextAuthError = err;
        } else {
          nextUser = prevForSameSlug?.user ?? null;
          nextAuthStatus = 'error';
          nextAuthError = err;
        }
      }

      if (controller.signal.aborted) return;

      setLoaded({
        key: requestKey,
        slug,
        store: nextStore,
        user: nextUser,
        mfaChallenge: nextMfaChallenge,
        error: nextError,
        authStatus: nextAuthStatus,
        authError: nextAuthError,
      });
    });

    return () => controller.abort();
  }, [slug, requestKey]);

  const refresh = useCallback(() => {
    setTick(t => t + 1);
  }, []);

  const logout = useCallback(async () => {
    if (!slug) return;
    setLogoutErrorState(null);
    try {
      await getStorePortalAuthApi().logout(slug);
      setLastAuthenticatedSlug(prev => (prev === slug ? null : prev));
      setLoaded(prev =>
        prev && prev.slug === slug
          ? { ...prev, user: null, authStatus: 'anonymous', authError: null }
          : prev
      );
    } catch (err) {
      setLogoutErrorState({ slug, error: toApiError(err, 'Failed to sign out') });
    }
  }, [slug]);

  const logoutFromSlug = useCallback(
    async (targetSlug: string) => {
      const normalized = targetSlug.trim();
      if (!normalized || !slug) return;
      setLogoutErrorState(null);
      try {
        await getStorePortalAuthApi().logout(normalized);
        setLastAuthenticatedSlug(prev => (prev === normalized ? null : prev));
        refresh();
      } catch (err) {
        setLogoutErrorState({ slug, error: toApiError(err, 'Failed to sign out from previous store') });
      }
    },
    [refresh, slug]
  );

  const isCurrentSlug = Boolean(slug) && loaded?.slug === slug;
  const isLoading = Boolean(slug) && loaded?.key !== requestKey;
  const activeLogoutError = slug && logoutErrorState?.slug === slug ? logoutErrorState.error : null;

  return {
    store: isCurrentSlug ? loaded!.store : null,
    user: isCurrentSlug ? loaded!.user : null,
    mfaChallenge: isCurrentSlug ? loaded!.mfaChallenge : null,
    loading: isLoading,
    error: isCurrentSlug ? loaded!.error : null,
    authStatus: !slug
      ? 'anonymous'
      : isLoading && !isCurrentSlug
        ? 'loading'
        : isCurrentSlug
          ? loaded!.authStatus
          : 'loading',
    authError: isCurrentSlug ? loaded!.authError : null,
    logoutError: activeLogoutError,
    lastAuthenticatedSlug,
    refresh,
    setUser: nextUser => {
      if (!slug) return;
      if (nextUser) {
        setLastAuthenticatedSlug(slug);
      }
      setLoaded(prev => ({
        key: requestKey,
        slug,
        store: prev && prev.slug === slug ? prev.store : null,
        user: nextUser,
        mfaChallenge: null,
        error: prev && prev.slug === slug ? prev.error : null,
        authStatus: nextUser ? 'authenticated' : 'anonymous',
        authError: null,
      }));
    },
    logout,
    logoutFromSlug,
    clearLogoutError: () => setLogoutErrorState(null),
  };
}
