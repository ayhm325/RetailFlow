import { describe, expect, it, vi } from 'vitest';
import { recoveryReferrerPolicyPlugin } from './vite.config';

describe('recoveryReferrerPolicyPlugin', () => {
  const invokeMiddleware = (url: string, hook: 'configureServer' | 'configurePreviewServer' = 'configureServer') => {
    const plugin = recoveryReferrerPolicyPlugin();
    let handler: ((req: { url?: string }, res: { setHeader: (n: string, v: string) => void }, next: () => void) => void) | undefined;
    const server = {
      middlewares: {
        use: (fn: typeof handler) => {
          handler = fn;
        },
      },
    };
    const hookFn = plugin[hook] as ((srv: typeof server) => void) | undefined;
    hookFn?.(server);
    const setHeader = vi.fn();
    const next = vi.fn();
    handler?.({ url }, { setHeader }, next);
    expect(next).toHaveBeenCalledTimes(1);
    return setHeader;
  };

  it.each([
    ['/platform/confirm-email?userId=1&token=abc', 'no-referrer'],
    ['/platform/reset-password?email=a@b.c&token=xyz', 'no-referrer'],
    ['/platform/reset-password/', 'no-referrer'],
    ['/s/demo-store/confirm-email?userId=1&token=abc', 'no-referrer'],
    ['/s/demo-store/reset-password?email=a@b.c&token=xyz', 'no-referrer'],
    ['/stores/demo-store/confirm-email?userId=1&token=abc', 'no-referrer'],
    ['/stores/demo-store/confirm-email/', 'no-referrer'],
    ['/stores/demo-store/reset-password?email=a@b.c&token=xyz', 'no-referrer'],
    ['/STORES/Demo-Store/Reset-Password/', 'no-referrer'],
    ['/platform', 'strict-origin-when-cross-origin'],
    ['/health/live', 'strict-origin-when-cross-origin'],
    ['/stores/demo-store/orders', 'strict-origin-when-cross-origin'],
    ['/s/demo-store/confirm-email/extra', 'strict-origin-when-cross-origin'],
  ])('sets Referrer-Policy for %s -> %s', (url, expected) => {
    const setHeader = invokeMiddleware(url, 'configureServer');
    expect(setHeader).toHaveBeenCalledWith('Referrer-Policy', expected);

    const previewSetHeader = invokeMiddleware(url, 'configurePreviewServer');
    expect(previewSetHeader).toHaveBeenCalledWith('Referrer-Policy', expected);
  });
});
