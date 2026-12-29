import { useEffect, useState } from 'react';
import '@/styles/themes/storefront/multi-vertical-foundation.css';
import '@/styles/themes/storefront/modern-editorial-commerce.css';
import WebThreads from '@/components/effects/WebThreads';

const COMPACT_QUERY = '(max-width: 700px)';
const ATMOSPHERE_COLORS = ['#CF2638', '#FF5E7E', '#E945F5', '#5227FF'];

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
      <WebThreads
        className="rf-store-atmosphere__canvas"
        colors={ATMOSPHERE_COLORS}
        coreColor="#FFFFFF"
        threadCount={compact ? 4 : 6}
        spread={0.18}
        lightMode
        speed={0.2}
        frequency={5}
        taper={1}
        position={0.5}
        pinch={0.5}
        nodes={1}
        angle={0}
        glow={0.02}
        falloff={0.6}
        thickness={1.1}
        brightness={0.6}
        opacity={1}
        depth={0}
        pulses={0}
        mirror
        shimmer={false}
        fade={0}
        grain={0.05}
        intro
        mouseInteraction={!compact}
        mouseStrength={0.5}
        pulseOnClick={!compact}
        paused={false}
        dpr={compact ? 1.25 : 2}
      />
    </div>
  );
}
