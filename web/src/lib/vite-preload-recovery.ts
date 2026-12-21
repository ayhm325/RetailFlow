const RECOVERY_STORAGE_PREFIX = 'retailflow:vite-preload-recovery:'
export const VITE_PRELOAD_RECOVERY_COOLDOWN_MS = 60_000

/**
 * Installs a guarded reload for stale Vite dynamic-import chunks after a deployment.
 * The original preload error is only suppressed when a one-per-path session reload is scheduled.
 */
export function installVitePreloadRecovery(
  target: Window = window,
  now: () => number = Date.now,
): () => void {
  const handlePreloadError: EventListener = (event) => {
    try {
      const storageKey = `${RECOVERY_STORAGE_PREFIX}${target.location.pathname}`
      const lastAttemptValue = target.sessionStorage.getItem(storageKey)
      const lastAttempt = lastAttemptValue === null ? Number.NaN : Number(lastAttemptValue)
      const currentTime = now()

      if (
        Number.isFinite(lastAttempt) &&
        currentTime - lastAttempt < VITE_PRELOAD_RECOVERY_COOLDOWN_MS
      ) {
        return
      }

      // Persist before preventing the event so a failed reload cannot create an infinite loop.
      target.sessionStorage.setItem(storageKey, String(currentTime))
      event.preventDefault()
      target.location.reload()
    } catch {
      // Storage may be disabled by the browser policy. In that case keep Vite's error visible
      // instead of suppressing it without a durable loop-prevention guard.
    }
  }

  target.addEventListener('vite:preloadError', handlePreloadError)
  return () => target.removeEventListener('vite:preloadError', handlePreloadError)
}
