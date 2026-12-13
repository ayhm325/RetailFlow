import { useEffect, useState } from 'react';
import FloatingLines from '@/components/ui/FloatingLines';

const COMPACT_QUERY = '(max-width: 700px)';

function getCompactViewport(): boolean {
  return typeof window !== 'undefined'
    && typeof window.matchMedia === 'function'
    && window.matchMedia(COMPACT_QUERY).matches;
}

/**
 * A single, decorative WebGL background shared by all public store routes.
 * It is intentionally mounted by AppShell rather than by individual pages,
 * so navigation between store pages never creates duplicate WebGL contexts.
 */
export function StorefrontAtmosphere() {
  const [compact, setCompact] = useState(getCompactViewport);

  useEffect(() => {
    if (typeof window.matchMedia !== 'function') return undefined;

    const media = window.matchMedia(COMPACT_QUERY);
    const update = () => setCompact(media.matches);
    update();
    media.addEventListener?.('change', update);

    return () => media.removeEventListener?.('change', update);
  }, []);

  return (
    <div className="rf-store-atmosphere" aria-hidden="true" data-testid="storefront-atmosphere">
      <FloatingLines
        className="rf-store-atmosphere__canvas"
        linesGradient={['#e945f5', '#cf2638']}
        enabledWaves={['top', 'middle', 'bottom']}
        lineCount={compact ? 5 : 10}
        lineDistance={compact ? 7 : 6}
        bendStrength={compact ? -0.25 : -0.5}
        interactive={!compact}
        clickSwirl={!compact}
        lineStyle="solid"
        lineWidth={compact ? 1.25 : 1.5}
        glow={compact ? 0.45 : 0.72}
        brightness={compact ? 0.8 : 0.95}
        animationSpeed={compact ? 0.42 : 0.72}
        amplitude={compact ? 0.62 : 0.85}
        depthOfField={0.42}
        edgeFade={0.18}
        bendRadius={5}
        parallax={!compact}
        parallaxStrength={0.14}
        intro
        lightMode
        opacity={compact ? 0.5 : 0.72}
        dpr={compact ? 1.25 : 1.75}
        mixBlendMode="normal"
      />
    </div>
  );
}
