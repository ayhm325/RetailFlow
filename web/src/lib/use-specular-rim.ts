import { useEffect, type RefObject } from 'react';

const PROXIMITY_PX = 250;
const IDLE_OPACITY = 0.35;

/**
 * Tracks pointer proximity on a container and updates CSS custom properties
 * (`--spec-x`, `--spec-y`, `--spec-o`) on matching child tiles for a
 * lightweight, WebGL-free specular rim-light effect.
 */
export function useSpecularRim(containerRef: RefObject<HTMLElement | null>, selector: string, enabled = true) {
  useEffect(() => {
    const container = containerRef.current;
    if (!enabled || !container) return;
    if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;

    let raf = 0;
    let clientX = 0;
    let clientY = 0;
    let active = false;

    const resetTiles = () => {
      container.querySelectorAll<HTMLElement>(selector).forEach(tile => {
        tile.style.removeProperty('--spec-x');
        tile.style.removeProperty('--spec-y');
        tile.style.setProperty('--spec-o', String(IDLE_OPACITY));
      });
    };

    const update = () => {
      raf = 0;
      if (!active) {
        resetTiles();
        return;
      }
      container.querySelectorAll<HTMLElement>(selector).forEach(tile => {
        const rect = tile.getBoundingClientRect();
        const dx = Math.max(rect.left - clientX, 0, clientX - rect.right);
        const dy = Math.max(rect.top - clientY, 0, clientY - rect.bottom);
        const distance = Math.hypot(dx, dy);
        const t = Math.max(0, Math.min(1, 1 - distance / PROXIMITY_PX));
        const near = t * t * (3 - 2 * t);
        tile.style.setProperty('--spec-x', `${clientX - rect.left}px`);
        tile.style.setProperty('--spec-y', `${clientY - rect.top}px`);
        tile.style.setProperty('--spec-o', (IDLE_OPACITY + (1 - IDLE_OPACITY) * near).toFixed(3));
      });
    };

    const schedule = () => {
      if (!raf) raf = requestAnimationFrame(update);
    };

    const onPointerMove = (event: PointerEvent) => {
      clientX = event.clientX;
      clientY = event.clientY;
      active = true;
      schedule();
    };

    const onPointerLeave = () => {
      active = false;
      schedule();
    };

    window.addEventListener('pointermove', onPointerMove, { passive: true });
    document.documentElement.addEventListener('pointerleave', onPointerLeave);

    return () => {
      cancelAnimationFrame(raf);
      window.removeEventListener('pointermove', onPointerMove);
      document.documentElement.removeEventListener('pointerleave', onPointerLeave);
    };
  }, [containerRef, selector, enabled]);
}
