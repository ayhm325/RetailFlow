import { useEffect, type RefObject } from 'react';

interface CardTiltOptions {
  enabled: boolean;
  tiltStrength?: number;
  parallaxDepth?: number;
}

const clamp = (value: number, min: number, max: number) => Math.min(max, Math.max(min, value));

/**
 * Applies spring-damped 3D tilt, pointer-tracked light coordinates, and parallax
 * CSS custom properties to a storefront card or dialog element on mouse hover.
 */
export function useCardTiltPhysics(
  target: RefObject<HTMLElement | null> | HTMLElement | null,
  { enabled, tiltStrength = 9.5, parallaxDepth = 6 }: CardTiltOptions
) {
  const resolvedElement = target && 'current' in target ? target.current : target;

  useEffect(() => {
    const element = target && 'current' in target ? target.current : target;
    if (!enabled || !element) return;
    if (typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      return;
    }

    const size = { width: element.offsetWidth, height: element.offsetHeight };
    const x = { p: 0, v: 0, target: 0 };
    const y = { p: 0, v: 0, target: 0 };
    const light = { p: 0, target: 0 };
    let raf = 0;
    let last = 0;

    const write = () => {
      const style = element.style;
      style.setProperty('--pc-light-x', `${((x.p + 1) * 0.5 * size.width).toFixed(1)}px`);
      style.setProperty('--pc-light-y', `${((y.p + 1) * 0.5 * size.height).toFixed(1)}px`);
      style.setProperty('--pc-rotate-x', `${(y.p * tiltStrength).toFixed(3)}deg`);
      style.setProperty('--pc-rotate-y', `${(-x.p * tiltStrength).toFixed(3)}deg`);
      style.setProperty('--pc-shift-x', `${(x.p * parallaxDepth).toFixed(2)}px`);
      style.setProperty('--pc-shift-y', `${(y.p * parallaxDepth).toFixed(2)}px`);
      style.setProperty('--pc-active', light.p.toFixed(4));
    };

    const frame = (now: number) => {
      const dt = Math.min(0.05, (now - last) / 1000 || 0);
      last = now;
      const stiffness = 140;
      const damping = 18;
      const steps = Math.max(1, Math.ceil(dt / (1 / 120)));
      const h = dt / steps;
      for (let i = 0; i < steps; i++) {
        for (const axis of [x, y]) {
          axis.v += (stiffness * (axis.target - axis.p) - damping * axis.v) * h;
          axis.p += axis.v * h;
        }
      }
      const tau = light.target > light.p ? 0.16 : 0.4;
      light.p += (light.target - light.p) * (1 - Math.exp(-dt / tau));
      write();
      const moving =
        Math.abs(x.target - x.p) > 0.0005 ||
        Math.abs(y.target - y.p) > 0.0005 ||
        Math.abs(x.v) > 0.0005 ||
        Math.abs(y.v) > 0.0005 ||
        Math.abs(light.target - light.p) > 0.002;
      if (moving) {
        raf = requestAnimationFrame(frame);
      } else {
        x.p = x.target;
        y.p = y.target;
        light.p = light.target;
        write();
        raf = 0;
      }
    };

    const wake = () => {
      if (raf) return;
      last = performance.now();
      raf = requestAnimationFrame(frame);
    };

    const aimAt = (event: PointerEvent) => {
      const rect = element.getBoundingClientRect();
      if (!rect.width || !rect.height) return;
      x.target = clamp(((event.clientX - rect.left) / rect.width) * 2 - 1, -1, 1);
      y.target = clamp(((event.clientY - rect.top) / rect.height) * 2 - 1, -1, 1);
      light.target = 1;
      wake();
    };

    const release = () => {
      x.target = 0;
      y.target = 0;
      light.target = 0;
      wake();
    };

    const onEnter = (event: PointerEvent) => {
      if (event.pointerType === 'mouse') aimAt(event);
    };
    const onMove = (event: PointerEvent) => {
      if (event.pointerType === 'mouse') aimAt(event);
    };
    const onLeave = (event: PointerEvent) => {
      if (event.pointerType === 'mouse') release();
    };

    element.addEventListener('pointerenter', onEnter);
    element.addEventListener('pointermove', onMove);
    element.addEventListener('pointerleave', onLeave);

    const observer =
      typeof ResizeObserver === 'function'
        ? new ResizeObserver(() => {
            size.width = element.offsetWidth;
            size.height = element.offsetHeight;
            write();
          })
        : null;
    observer?.observe(element);

    write();

    return () => {
      cancelAnimationFrame(raf);
      observer?.disconnect();
      element.removeEventListener('pointerenter', onEnter);
      element.removeEventListener('pointermove', onMove);
      element.removeEventListener('pointerleave', onLeave);
    };
  }, [target, resolvedElement, enabled, tiltStrength, parallaxDepth]);
}
