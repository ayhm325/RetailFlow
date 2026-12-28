import { describe, expect, it, vi } from 'vitest';
import viteConfig, { recoveryReferrerPolicyPlugin } from './vite.config';


describe('Vite configuration environment isolation', () => {
  it('does not require the machine-specific HTTPS certificate in Vitest', () => {
    vi.stubEnv('VITEST', 'true');

    try {
      const config = viteConfig({
        command: 'serve',
        mode: 'test',
        isSsrBuild: false,
        isPreview: false,
      });

      expect(config.server?.https).toBeUndefined();
    } finally {
      vi.unstubAllEnvs();
    }
  });

  it('does not require the development certificate for preview', () => {
    const config = viteConfig({
      command: 'serve',
      mode: 'production',
      isSsrBuild: false,
      isPreview: true,
    });

    expect(config.server?.https).toBeUndefined();
  });

  it('allows explicit RETAILFLOW_VITE_DEV_HTTPS=false to skip LOCALAPPDATA lookup for isolated CI DEV harness', () => {
    vi.stubEnv('VITEST', '');
    vi.stubEnv('LOCALAPPDATA', '');
    vi.stubEnv('RETAILFLOW_VITE_DEV_HTTPS', 'false');

    try {
      const config = viteConfig({
        command: 'serve',
        mode: 'development',
        isSsrBuild: false,
        isPreview: false,
      });

      expect(config.server?.https).toBeUndefined();
    } finally {
      vi.unstubAllEnvs();
    }
  });

  it('keeps local HTTPS strict when RETAILFLOW_VITE_DEV_HTTPS is unset or true and LOCALAPPDATA is missing', () => {
    vi.stubEnv('VITEST', '');
    vi.stubEnv('LOCALAPPDATA', '');
    vi.stubEnv('RETAILFLOW_VITE_DEV_HTTPS', 'true');

    try {
      expect(() =>
        viteConfig({
          command: 'serve',
          mode: 'development',
          isSsrBuild: false,
          isPreview: false,
        }),
      ).toThrow(/LOCALAPPDATA is not defined/);
    } finally {
      vi.unstubAllEnvs();
    }
  });
});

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
