'use client';

import { cloneElement, isValidElement, useCallback, useEffect, useRef, useState, type ButtonHTMLAttributes, type CSSProperties, type HTMLAttributes, type ReactNode, type Ref } from 'react';
import { Slot } from 'radix-ui';

const SIZES: Record<SpecularButtonSize, string> = {
  sm: 'min-h-9 px-3 py-2 text-xs',
  md: 'min-h-10 px-4 py-2 text-sm',
  lg: 'min-h-11 px-6 py-2.5 text-base',
  icon: 'size-10 p-0'
};

const BUTTON =
  'relative isolate m-0 inline-flex cursor-pointer items-center justify-center gap-2 border-0 [font-family:inherit] font-semibold leading-none tracking-[0.01em] [color:var(--sb-text-color)] [border-radius:var(--sb-radius)] [background:color-mix(in_srgb,var(--sb-tint)_calc(var(--sb-tint-opacity)*100%),transparent)] shadow-[0_8px_20px_-10px_var(--specular-glow)] [-webkit-backdrop-filter:blur(var(--sb-blur))] [backdrop-filter:blur(var(--sb-blur))] outline-none [-webkit-tap-highlight-color:transparent] transition-[transform,box-shadow,background-color] duration-200 ease-[cubic-bezier(0.2,0.8,0.2,1)] active:scale-[0.97] aria-invalid:border-destructive [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*="size-"])]:size-4 focus-visible:outline-[3px] focus-visible:outline-solid focus-visible:outline-offset-[2px] focus-visible:outline-[var(--ring)] disabled:pointer-events-none disabled:cursor-default disabled:opacity-50 disabled:active:scale-100';

const PAD = 24;
const TAU = Math.PI * 2;

export type SpecularButtonSize = 'sm' | 'md' | 'lg' | 'icon';

export interface SpecularButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children' | 'type'> {
  children?: ReactNode;
  size?: SpecularButtonSize;
  radius?: number;
  tint?: string;
  tintOpacity?: number;
  blur?: number;
  textColor?: string;
  lineColor?: string;
  baseColor?: string;
  intensity?: number;
  idleIntensity?: number;
  shineSize?: number;
  shineFade?: number;
  thickness?: number;
  glow?: number;
  speed?: number;
  followMouse?: boolean;
  proximity?: number;
  autoAnimate?: boolean;
  reducedMotion?: boolean;
  /** Disable per-button WebGL for dense button groups and use the CSS specular fallback. */
  webgl?: boolean;
  asChild?: boolean;
  ref?: Ref<HTMLElement>;
  type?: 'button' | 'submit' | 'reset';
}

type Settings = {
  radius: number;
  lineColor: string;
  baseColor: string;
  intensity: number;
  idleIntensity: number;
  shineSize: number;
  shineFade: number;
  thickness: number;
  glow: number;
  speed: number;
  followMouse: boolean;
  proximity: number;
  autoAnimate: boolean;
  reducedMotion: boolean;
  disabled: boolean;
};

const VERTEX = `#version 300 es
in vec2 aPosition;
void main() {
  gl_Position = vec4(aPosition, 0.0, 1.0);
}`;

const FRAGMENT = `#version 300 es
precision highp float;
uniform vec2 uCenter;
uniform vec2 uHalf;
uniform float uRadius;
uniform float uPx;
uniform float uSpot;
uniform vec2 uEntry;
uniform vec3 uLineColor;
uniform vec3 uBaseColor;
uniform float uIntensity;
uniform vec2 uWindow;
uniform float uThickness;
uniform float uGlow;
out vec4 outColor;

float roundedBox(vec2 p, vec2 b, float r) {
  vec2 q = abs(p) - b + r;
  return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

float loopPosition(vec2 p, vec2 b, float r) {
  vec2 inner = b - r;
  float arc = 1.5707963 * r;
  float quarter = inner.x + inner.y + arc;
  vec2 a = abs(p);
  vec2 q = a - inner;
  float s = q.x > 0.0 && q.y > 0.0
    ? inner.y + atan(q.y, q.x) * r
    : (q.x > q.y ? min(a.y, inner.y) : inner.y + arc + inner.x - min(a.x, inner.x));
  if (p.x < 0.0) s = p.y >= 0.0 ? 2.0 * quarter - s : 2.0 * quarter + s;
  else if (p.y < 0.0) s = 4.0 * quarter - s;
  return s / max(4.0 * quarter, 0.0001);
}

float lobe(float position, float center) {
  float gap = abs(fract(position - center + 0.5) - 0.5);
  return 1.0 - smoothstep(uWindow.x, uWindow.x + uWindow.y, gap);
}

void main() {
  vec2 p = gl_FragCoord.xy - uCenter;
  float d = roundedBox(p, uHalf, uRadius);
  float position = loopPosition(p, uHalf, uRadius);
  float key = lobe(position, uSpot);
  float back = lobe(position, uSpot + 0.5);
  float streak = key + back * 0.45;
  float width = max(uThickness * uPx * mix(1.0, max(key, back), 0.6), 0.35);
  float band = smoothstep(-width - 0.6, -width + 0.6, d) * (1.0 - smoothstep(-0.6, 0.6, d));
  float hair = smoothstep(-uPx - 0.6, -uPx + 0.6, d) * (1.0 - smoothstep(-0.6, 0.6, d));
  float inside = 1.0 - smoothstep(-0.6, 0.6, d);
  vec2 pool = (p - uEntry) / (uHalf.y * vec2(1.6, 1.1));
  float glow = streak * 0.2 * exp(-abs(d + width * 0.5) / (5.0 * uPx)) + inside * 0.08 * exp(-dot(pool, pool));
  float light = clamp((band * streak + glow * uGlow) * uIntensity, 0.0, 1.0);
  vec4 base = vec4(uBaseColor, 1.0) * hair * 0.6;
  outColor = vec4(uLineColor, 1.0) * light + base * (1.0 - light);
}`;

const UNIFORMS = [
  'uCenter',
  'uHalf',
  'uRadius',
  'uPx',
  'uSpot',
  'uEntry',
  'uLineColor',
  'uBaseColor',
  'uIntensity',
  'uWindow',
  'uThickness',
  'uGlow'
];

const clamp = (value: number, min: number, max: number) => Math.min(max, Math.max(min, value));

const wrap = (value: number) => value - Math.floor(value);

const loopPosition = (x: number, y: number, halfX: number, halfY: number, r: number) => {
  const innerX = halfX - r;
  const innerY = halfY - r;
  const arc = (Math.PI / 2) * r;
  const quarter = innerX + innerY + arc;
  const ax = Math.abs(x);
  const ay = Math.abs(y);
  const qx = ax - innerX;
  const qy = ay - innerY;
  let s;
  if (qx > 0 && qy > 0) s = innerY + Math.atan2(qy, qx) * r;
  else if (qx > qy) s = Math.min(ay, innerY);
  else s = innerY + arc + innerX - Math.min(ax, innerX);
  if (x < 0) s = y >= 0 ? 2 * quarter - s : 2 * quarter + s;
  else if (y < 0) s = 4 * quarter - s;
  return wrap(s / Math.max(4 * quarter, 0.0001));
};

const rimPoint = (position: number, halfX: number, halfY: number, r: number): [number, number] => {
  const innerX = halfX - r;
  const innerY = halfY - r;
  const arc = (Math.PI / 2) * r;
  const quarter = innerX + innerY + arc;
  let s = wrap(position) * 4 * quarter;
  let signX = 1;
  let signY = 1;
  if (s > 3 * quarter) {
    s = 4 * quarter - s;
    signY = -1;
  } else if (s > 2 * quarter) {
    s -= 2 * quarter;
    signX = -1;
    signY = -1;
  } else if (s > quarter) {
    s = 2 * quarter - s;
    signX = -1;
  }
  let x = innerX - (s - innerY - arc);
  let y = halfY;
  if (s <= innerY) {
    x = halfX;
    y = s;
  } else if (s <= innerY + arc) {
    const angle = (s - innerY) / Math.max(r, 0.0001);
    x = innerX + Math.cos(angle) * r;
    y = innerY + Math.sin(angle) * r;
  }
  return [x * signX, y * signY];
};

const compile = (gl: WebGL2RenderingContext, type: number, source: string) => {
  const shader = gl.createShader(type);
  if (!shader) return null;
  gl.shaderSource(shader, source);
  gl.compileShader(shader);
  if (gl.getShaderParameter(shader, gl.COMPILE_STATUS)) return shader;
  gl.deleteShader(shader);
  return null;
};

const link = (gl: WebGL2RenderingContext) => {
  const vertex = compile(gl, gl.VERTEX_SHADER, VERTEX);
  const fragment = compile(gl, gl.FRAGMENT_SHADER, FRAGMENT);
  if (!vertex || !fragment) {
    if (vertex) gl.deleteShader(vertex);
    if (fragment) gl.deleteShader(fragment);
    return null;
  }
  const program = gl.createProgram();
  if (!program) {
    gl.deleteShader(vertex);
    gl.deleteShader(fragment);
    return null;
  }
  gl.attachShader(program, vertex);
  gl.attachShader(program, fragment);
  gl.bindAttribLocation(program, 0, 'aPosition');
  gl.linkProgram(program);
  gl.deleteShader(vertex);
  gl.deleteShader(fragment);
  if (gl.getProgramParameter(program, gl.LINK_STATUS)) return program;
  gl.deleteProgram(program);
  return null;
};

const SpecularButton = ({
  children = 'Get Started',
  size = 'md',
  radius = 11,
  tint = 'var(--primary)',
  tintOpacity = 0.94,
  blur = 0,
  textColor = 'var(--primary-foreground)',
  lineColor = 'var(--specular-rim)',
  baseColor = 'var(--specular-base)',
  intensity = 0.9,
  idleIntensity = 0.3,
  shineSize = 10,
  shineFade = 34,
  thickness = 1.2,
  glow = 0.78,
  speed = 0.35,
  followMouse = true,
  proximity = 220,
  autoAnimate = false,
  reducedMotion = false,
  webgl = true,
  asChild = false,
  ref,
  disabled = false,
  onClick,
  className = '',
  type,
  style,
  ...rest
}: SpecularButtonProps) => {
  const buttonRef = useRef<HTMLElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const wakeRef = useRef<(() => void) | null>(null);
  const [webglInitializationFailed, setWebglInitializationFailed] = useState(false);
  const fallbackMode = !webgl || webglInitializationFailed;

  const setMergedRef = useCallback((node: HTMLElement | null) => {
    buttonRef.current = node;
    if (typeof ref === 'function') ref(node);
    else if (ref) ref.current = node;
  }, [ref]);
  const childButtonType =
    asChild && isValidElement<HTMLAttributes<HTMLElement> & { type?: 'button' | 'submit' | 'reset' }>(children) && children.type === 'button'
      ? children.props.type
      : undefined;
  const resolvedType = type ?? childButtonType ?? 'button';
  const settings: Settings = {
    radius: Math.max(0, radius),
    lineColor: String(lineColor),
    baseColor: String(baseColor),
    intensity: Math.max(0, intensity),
    idleIntensity: clamp(idleIntensity, 0, 1),
    shineSize: Math.max(0, shineSize),
    shineFade: Math.max(0, shineFade),
    thickness: Math.max(0, thickness),
    glow: Math.max(0, glow),
    speed,
    followMouse,
    proximity: Math.max(1, proximity),
    autoAnimate,
    reducedMotion,
    disabled
  };
  const settingsRef = useRef(settings);

  useEffect(() => {
    // CSS fallback is derived from the prop during render; no effect-state update is needed.
    if (!webgl) return undefined;

    const button = buttonRef.current;
    const canvas = canvasRef.current;
    const gl = canvas?.getContext('webgl2', {
      alpha: true,
      premultipliedAlpha: true,
      antialias: false,
      depth: false,
      stencil: false
    });
    if (!button || !canvas || !gl) {
      setWebglInitializationFailed(true);
      return undefined;
    }

    type GpuResources = {
      program: WebGLProgram;
      buffer: WebGLBuffer;
      vao: WebGLVertexArrayObject;
      uniforms: Record<string, WebGLUniformLocation | null>;
    };

    const destroyGpuResources = (res: GpuResources | null) => {
      if (!res) return;
      gl.deleteBuffer(res.buffer);
      gl.deleteVertexArray(res.vao);
      gl.deleteProgram(res.program);
    };

    const initGpuResources = (): GpuResources | null => {
      const program = link(gl);
      if (!program) return null;
      const buffer = gl.createBuffer();
      const vao = gl.createVertexArray();
      if (!buffer || !vao) {
        if (buffer) gl.deleteBuffer(buffer);
        if (vao) gl.deleteVertexArray(vao);
        gl.deleteProgram(program);
        return null;
      }
      const uniforms: Record<string, WebGLUniformLocation | null> = {};
      for (const name of UNIFORMS) uniforms[name] = gl.getUniformLocation(program, name);
      gl.bindVertexArray(vao);
      gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
      gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
      gl.enableVertexAttribArray(0);
      gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
      gl.bindVertexArray(null);
      return { program, buffer, vao, uniforms };
    };

    let gpu = initGpuResources();
    if (!gpu) {
      setWebglInitializationFailed(true);
      gl.getExtension('WEBGL_lose_context')?.loseContext();
      return undefined;
    }
    setWebglInitializationFailed(false);

    const probe = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
    const mediaQuery = window.matchMedia?.('(prefers-reduced-motion: reduce)');
    let osReduce = mediaQuery?.matches ?? false;
    const isReducedMotion = (s: Settings) =>
      osReduce || s.reducedMotion || button.closest('[data-reduced-motion="true"]') !== null;

    const view = { width: 1, height: 1, ratio: 1 };
    const pointer = { x: 0, y: 0, known: false };
    const state = { spot: 0, level: 0, press: 0, ready: false };
    let raf = 0;
    let last = 0;
    let visible = true;
    let contextLost = false;

    const resolveCssVars = (value: string, depth = 0): string => {
      if (depth > 4 || !value.includes('var(')) return value.trim();
      const computed = getComputedStyle(button);
      return value.replace(/var\((--[^,\s)]+)(?:,\s*([^)]+))?\)/g, (_m, name: string, fallback?: string) => {
        const v = computed.getPropertyValue(name).trim();
        if (v) return resolveCssVars(v, depth + 1);
        return fallback ? resolveCssVars(fallback, depth + 1) : '';
      });
    };

    const toRgb = (value: string, fallbackRgb: [number, number, number]): number[] => {
      const resolved = resolveCssVars(value);
      if (!probe || !resolved) return fallbackRgb;
      const sentinel = '#010203';
      probe.fillStyle = sentinel;
      probe.fillStyle = resolved;
      if (probe.fillStyle === sentinel && resolved.toLowerCase() !== sentinel) {
        return fallbackRgb;
      }
      probe.clearRect(0, 0, 1, 1);
      probe.fillRect(0, 0, 1, 1);
      const [r, g, b] = probe.getImageData(0, 0, 1, 1).data;
      return [r / 255, g / 255, b / 255];
    };

    const cornerRadius = (s: Settings) => Math.min(s.radius, view.width / 2, view.height / 2);

    const restSpot = (s: Settings) => {
      const r = cornerRadius(s);
      const inset = r * (1 - Math.SQRT1_2);
      return loopPosition(inset - view.width / 2, view.height / 2 - inset, view.width / 2, view.height / 2, r);
    };

    const aim = (s: Settings) => {
      if (!s.followMouse || s.disabled || isReducedMotion(s) || !pointer.known) return null;
      const rect = button.getBoundingClientRect();
      const scale = rect.width / view.width || 1;
      const halfX = view.width / 2;
      const halfY = view.height / 2;
      const x = (pointer.x - rect.left - rect.width / 2) / scale;
      const y = (rect.top + rect.height / 2 - pointer.y) / scale;
      const distance = Math.hypot(Math.max(Math.abs(x) - halfX, 0), Math.max(Math.abs(y) - halfY, 0));
      const t = clamp(1 - distance / s.proximity, 0, 1);
      const near = t * t * (3 - 2 * t);
      const nearest = loopPosition(x, y, halfX, halfY, cornerRadius(s));
      if (distance > 0) return { spot: nearest, near };
      const depth = clamp(Math.min(halfX - Math.abs(x), halfY - Math.abs(y)) / (halfY * 0.8), 0, 1);
      const sway = restSpot(s) - (x / halfX) * 0.06 - (y / halfY) * 0.02;
      const offset = sway - nearest - Math.round(sway - nearest);
      return { spot: wrap(nearest + offset * depth * depth * (3 - 2 * depth)), near };
    };

    const draw = (s: Settings) => {
      if (!gpu || contextLost) return;
      const { program, uniforms, vao } = gpu;
      const { width, height } = view;
      const scaleX = canvas.width / (width + PAD * 2);
      const scaleY = canvas.height / (height + PAD * 2);
      gl.viewport(0, 0, canvas.width, canvas.height);
      gl.clearColor(0, 0, 0, 0);
      gl.clear(gl.COLOR_BUFFER_BIT);
      gl.useProgram(program);
      gl.uniform2f(uniforms.uCenter, (PAD + width / 2) * scaleX, (PAD + height / 2) * scaleY);
      gl.uniform2f(uniforms.uHalf, (width / 2) * scaleX, (height / 2) * scaleY);
      gl.uniform1f(uniforms.uRadius, Math.min(s.radius, width / 2, height / 2) * scaleX);
      gl.uniform1f(uniforms.uPx, view.ratio);
      const r = Math.min(s.radius, width / 2, height / 2);
      const [rimX, rimY] = rimPoint(state.spot, width / 2, height / 2, r);
      const pull = 1 - Math.min(0.35 * (height / 2), Math.hypot(rimX, rimY)) / Math.max(Math.hypot(rimX, rimY), 0.0001);
      gl.uniform1f(uniforms.uSpot, state.spot);
      gl.uniform2f(uniforms.uEntry, rimX * pull * scaleX, rimY * pull * scaleY);
      gl.uniform3fv(uniforms.uLineColor, toRgb(s.lineColor, [0.96, 0.87, 0.76]));
      gl.uniform3fv(uniforms.uBaseColor, toRgb(s.baseColor, [0.70, 0.45, 0.30]));
      gl.uniform1f(uniforms.uIntensity, s.intensity * (state.level + state.press * 0.8));
      gl.uniform2f(uniforms.uWindow, s.shineSize / 360 + state.press * 0.06, s.shineFade / 360 + 0.0001);
      gl.uniform1f(uniforms.uThickness, s.thickness);
      gl.uniform1f(uniforms.uGlow, s.glow);
      gl.bindVertexArray(vao);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      gl.bindVertexArray(null);
    };

    const frame = (now: number) => {
      raf = 0;
      if (!visible || contextLost) return;
      const s = settingsRef.current;
      const reduced = isReducedMotion(s);
      const dt = last ? Math.min(0.05, (now - last) / 1000) : 1 / 60;
      last = now;
      const target = aim(s);
      const spinning = s.autoAnimate && !reduced;
      const steering = !!target && target.near > 0;
      if (!state.ready) {
        state.spot = restSpot(s);
        state.level = spinning ? 1 : s.idleIntensity;
        state.ready = true;
      }
      let diff = 0;
      if (reduced) {
        state.spot = restSpot(s);
        state.level = s.idleIntensity;
        state.press = 0;
        draw(s);
        last = 0;
        return;
      }
      if (spinning && !steering) state.spot = wrap(state.spot + (s.speed / TAU) * dt);
      else {
        diff = (steering ? target.spot : restSpot(s)) - state.spot;
        diff -= Math.round(diff);
        state.spot = wrap(state.spot + diff * (1 - Math.exp(-dt * 8)));
      }
      const level = s.autoAnimate ? 1 : s.idleIntensity + (1 - s.idleIntensity) * (target ? target.near : 0);
      state.level += (level - state.level) * (1 - Math.exp(-dt * 7));
      state.press *= Math.exp(-dt * 5);
      draw(s);
      const settling = Math.abs(diff) > 0.0002 || Math.abs(level - state.level) > 0.001 || state.press > 0.002;
      if (settling || (spinning && !steering)) raf = requestAnimationFrame(frame);
      else last = 0;
    };

    const wake = () => {
      if (!raf && visible && !contextLost) raf = requestAnimationFrame(frame);
    };

    const measure = (entry?: ResizeObserverEntry) => {
      const box = entry?.borderBoxSize?.[0];
      view.width = Math.max(1, box ? box.inlineSize : button.offsetWidth);
      view.height = Math.max(1, box ? box.blockSize : button.offsetHeight);
      view.ratio = Math.min(window.devicePixelRatio || 1, 3);
      canvas.width = Math.max(1, Math.round((view.width + PAD * 2) * view.ratio));
      canvas.height = Math.max(1, Math.round((view.height + PAD * 2) * view.ratio));
      if (state.ready && !contextLost) draw(settingsRef.current);
      wake();
    };

    const onPointerMove = (event: PointerEvent) => {
      const s = settingsRef.current;
      if (!visible || !s.followMouse || s.disabled || isReducedMotion(s)) return;
      pointer.x = event.clientX;
      pointer.y = event.clientY;
      pointer.known = true;
      wake();
    };

    const onPointerDown = (event: PointerEvent) => {
      const s = settingsRef.current;
      if (s.disabled || isReducedMotion(s)) return;
      pointer.x = event.clientX;
      pointer.y = event.clientY;
      pointer.known = true;
      state.press = 1;
      wake();
    };

    const onPointerEnd = (event: PointerEvent) => {
      if (event.pointerType === 'mouse') return;
      pointer.known = false;
      wake();
    };

    const onPointerLeave = () => {
      pointer.known = false;
      wake();
    };

    const onMediaChange = (event: MediaQueryListEvent) => {
      osReduce = event.matches;
      if (osReduce) pointer.known = false;
      wake();
    };

    const onContextLost = (event: Event) => {
      event.preventDefault();
      contextLost = true;
      cancelAnimationFrame(raf);
      raf = 0;
      destroyGpuResources(gpu);
      gpu = null;
      setWebglInitializationFailed(true);
    };

    const onContextRestored = () => {
      gpu = initGpuResources();
      if (!gpu) {
        setWebglInitializationFailed(true);
        return;
      }
      contextLost = false;
      state.ready = false;
      setWebglInitializationFailed(false);
      measure();
    };

    const themeObserver = new MutationObserver(() => {
      wake();
    });
    themeObserver.observe(document.documentElement, {
      attributes: true,
      attributeFilter: ['data-density', 'data-reduced-motion']
    });

    const resizeObserver =
      typeof ResizeObserver !== 'undefined'
        ? new ResizeObserver(entries => measure(entries[entries.length - 1]))
        : null;
    resizeObserver?.observe(button);
    const intersection =
      typeof IntersectionObserver !== 'undefined'
        ? new IntersectionObserver(entries => {
            visible = entries.some(entry => entry.isIntersecting);
            if (visible) {
              last = 0;
              wake();
            }
          })
        : null;
    intersection?.observe(button);
    mediaQuery?.addEventListener('change', onMediaChange);
    canvas.addEventListener('webglcontextlost', onContextLost);
    canvas.addEventListener('webglcontextrestored', onContextRestored);
    window.addEventListener('pointermove', onPointerMove, { passive: true });
    window.addEventListener('pointerup', onPointerEnd, { passive: true });
    window.addEventListener('pointercancel', onPointerEnd, { passive: true });
    document.documentElement.addEventListener('pointerleave', onPointerLeave);
    button.addEventListener('pointerdown', onPointerDown);
    measure();
    wakeRef.current = wake;

    return () => {
      cancelAnimationFrame(raf);
      wakeRef.current = null;
      themeObserver.disconnect();
      resizeObserver?.disconnect();
      intersection?.disconnect();
      mediaQuery?.removeEventListener('change', onMediaChange);
      canvas.removeEventListener('webglcontextlost', onContextLost);
      canvas.removeEventListener('webglcontextrestored', onContextRestored);
      window.removeEventListener('pointermove', onPointerMove);
      window.removeEventListener('pointerup', onPointerEnd);
      window.removeEventListener('pointercancel', onPointerEnd);
      document.documentElement.removeEventListener('pointerleave', onPointerLeave);
      button.removeEventListener('pointerdown', onPointerDown);
      destroyGpuResources(gpu);
      gpu = null;
      // Wait until React has committed the DOM removal before releasing the
      // context. StrictMode replays effects while the canvas remains connected.
      if (!contextLost) {
        queueMicrotask(() => {
          if (!canvas.isConnected) gl.getExtension('WEBGL_lose_context')?.loseContext();
        });
      }
    };
  }, [webgl]);

  useEffect(() => {
    settingsRef.current = settings;
    wakeRef.current?.();
  });

  const sharedClassName = `${BUTTON} ${SIZES[size] ?? SIZES.md}${fallbackMode ? ' rf-specular-fallback' : ''}${className ? ` ${className}` : ''}`;
  const sharedStyle = {
    '--sb-radius': `${radius}px`,
    '--sb-tint': tint,
    '--sb-tint-opacity': tintOpacity,
    '--sb-blur': `${blur}px`,
    '--sb-text-color': textColor,
    ...style
  } as CSSProperties;

  const canvasNode = webgl ? (
    <canvas
      ref={canvasRef}
      className="pointer-events-none absolute top-1/2 left-1/2 z-[1] block h-[calc(100%+48px)] w-[calc(100%+48px)] -translate-x-1/2 -translate-y-1/2"
      aria-hidden="true"
    />
  ) : null;

  if (asChild) {
    const slottedChild = isValidElement<HTMLAttributes<HTMLElement> & { disabled?: boolean; type?: 'button' | 'submit' | 'reset' }>(children)
      ? cloneElement(children, {
          onClick: event => {
            if (disabled) {
              event.preventDefault();
              event.stopPropagation();
              return;
            }
            children.props.onClick?.(event);
            onClick?.(event as Parameters<NonNullable<typeof onClick>>[0]);
          },
          ...(children.type === 'button' ? { disabled, type: resolvedType } : {
            'aria-disabled': disabled ? true : children.props['aria-disabled'],
            tabIndex: disabled ? -1 : children.props.tabIndex,
          }),
        })
      : children;

    return (
      <Slot.Root
        ref={setMergedRef}
        className={sharedClassName}
        style={sharedStyle}
        {...rest}
        aria-disabled={disabled ? true : rest['aria-disabled']}
        data-specular-fallback={fallbackMode ? 'true' : 'false'}
        data-specular-mode={webgl ? 'webgl' : 'css'}
      >
        {canvasNode}
        <Slot.Slottable>{slottedChild}</Slot.Slottable>
      </Slot.Root>
    );
  }

  return (
    <button
      ref={setMergedRef}
      type={resolvedType}
      disabled={disabled}
      onClick={onClick}
      data-specular-fallback={fallbackMode ? 'true' : 'false'}
      data-specular-mode={webgl ? 'webgl' : 'css'}
      className={sharedClassName}
      style={sharedStyle}
      {...rest}
    >
      {canvasNode}
      <span className="relative z-[2] inline-flex items-center gap-[inherit]">{children}</span>
    </button>
  );
};

export default SpecularButton;
