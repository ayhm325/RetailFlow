import { describe, expect, it, vi } from 'vitest'
import {
  installVitePreloadRecovery,
  VITE_PRELOAD_RECOVERY_COOLDOWN_MS,
} from './vite-preload-recovery'

function createWindow() {
  const values = new Map<string, string>()
  const listeners = new Map<string, EventListener>()
  const reload = vi.fn()
  const mock = {
    location: {
      pathname: '/merchant/orders',
      reload,
    },
    sessionStorage: {
      getItem: (key: string) => values.get(key) ?? null,
      setItem: (key: string, value: string) => values.set(key, value),
    },
    addEventListener: vi.fn((name: string, listener: EventListener) => listeners.set(name, listener)),
    removeEventListener: vi.fn((name: string) => listeners.delete(name)),
  } as unknown as Window

  return { mock, values, listeners, reload }
}

describe('Vite preload recovery', () => {
  it('reloads once per path and session cooldown, preventing the original preload rejection', () => {
    const { mock, values, listeners, reload } = createWindow()
    let now = 1_000_000
    const dispose = installVitePreloadRecovery(mock, () => now)
    const handler = listeners.get('vite:preloadError')

    expect(handler).toBeDefined()

    const firstEvent = new Event('vite:preloadError', { cancelable: true })
    handler?.(firstEvent)
    expect(firstEvent.defaultPrevented).toBe(true)
    expect(reload).toHaveBeenCalledTimes(1)
    expect(values.get('retailflow:vite-preload-recovery:/merchant/orders')).toBe('1000000')

    const repeatedEvent = new Event('vite:preloadError', { cancelable: true })
    handler?.(repeatedEvent)
    expect(repeatedEvent.defaultPrevented).toBe(false)
    expect(reload).toHaveBeenCalledTimes(1)

    now += VITE_PRELOAD_RECOVERY_COOLDOWN_MS + 1
    const laterEvent = new Event('vite:preloadError', { cancelable: true })
    handler?.(laterEvent)
    expect(laterEvent.defaultPrevented).toBe(true)
    expect(reload).toHaveBeenCalledTimes(2)

    dispose()
    expect(mock.removeEventListener).toHaveBeenCalledWith('vite:preloadError', handler)
  })

  it('keeps the original preload error visible when sessionStorage is unavailable', () => {
    const { mock, listeners, reload } = createWindow()
    Object.defineProperty(mock, 'sessionStorage', {
      configurable: true,
      get: () => {
        throw new DOMException('Storage denied', 'SecurityError')
      },
    })

    installVitePreloadRecovery(mock, () => 2_000_000)
    const event = new Event('vite:preloadError', { cancelable: true })
    listeners.get('vite:preloadError')?.(event)

    expect(event.defaultPrevented).toBe(false)
    expect(reload).not.toHaveBeenCalled()
  })
})
