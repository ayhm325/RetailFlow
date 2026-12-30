import type { ReactNode } from 'react';
import { motion, useReducedMotion, type Variants } from 'motion/react';
import { ShieldCheck, Sparkles } from 'lucide-react';
import LiquidEther from '@/components/effects/LiquidEther';

export interface PlatformAdminHeroProps {
  isAr: boolean;
  adminEmail: string;
  children?: ReactNode;
}

/**
 * Full-width Hero38-inspired atmospheric banner tailored for RetailFlow Platform Admin.
 * Uses pure CSS layered horizon lighting (zero external CDN URLs), motion/react
 * with full prefers-reduced-motion compliance, Readex Pro, and RTL support.
 */
export function PlatformAdminHero({
  isAr,
  adminEmail,
  children,
}: PlatformAdminHeroProps) {
  const prefersReducedMotion = useReducedMotion();

  const itemVariants: Variants = {
    hidden: prefersReducedMotion ? { opacity: 1, y: 0 } : { opacity: 0, y: 14 },
    show: {
      opacity: 1,
      y: 0,
      transition: prefersReducedMotion
        ? { duration: 0 }
        : { type: 'spring', damping: 26, stiffness: 130 },
    },
  };

  return (
    <section
      aria-label={isAr ? 'واجهة وحدة تحكم إدارة المنصة' : 'Platform Admin Console Hero'}
      className="relative z-20 w-full border-b border-white/10 bg-[var(--platform-hero-bg)] text-white shadow-[var(--shadow-raised)]"
    >
      {/* Clipped background layers so PillNav dropdown is never clipped by the hero bounds */}
      <div aria-hidden="true" className="pointer-events-none absolute inset-0 overflow-hidden select-none">
        {/* Pure CSS atmospheric fallback glow (visible when WebGL2 is unavailable / reduced-motion) */}
        <div
          className="absolute inset-0"
          style={{
            backgroundImage: [
              'radial-gradient(ellipse 85% 65% at 50% 118%, rgba(99, 102, 241, 0.42) 0%, rgba(59, 63, 196, 0.22) 34%, transparent 72%)',
              'radial-gradient(ellipse 55% 42% at 22% 96%, rgba(11, 122, 112, 0.34) 0%, transparent 66%)',
              'radial-gradient(circle, rgba(255, 255, 255, 0.06) 1px, transparent 1px)',
            ].join(', '),
            backgroundSize: 'auto, auto, 22px 22px',
          }}
        />
        {/* Interactive LiquidEther WebGL2 fluid background */}
        <div className="absolute inset-0">
          <LiquidEther
            colors={['#5227FF', '#FF9FFC', '#B497CF']}
            mouseForce={20}
            cursorSize={100}
            persistence={0.75}
            autoDemo
            autoSpeed={0.5}
            autoIntensity={2.2}
            intensity={1}
            viscosity={0}
            resolution={0.5}
            clickBurst
            bounceEdges={false}
            intro
            lightMode={false}
          />
        </div>
        {/* Subtle scrim so white headline and glass navbar keep high contrast */}
        <div
          className="absolute inset-0"
          style={{
            backgroundImage:
              'linear-gradient(to bottom, var(--platform-hero-scrim-top), transparent, var(--platform-hero-scrim-bottom))',
          }}
        />
      </div>

      <div className="relative z-10 flex flex-col">
        {/* Top floating navbar slot aligned with page content max-width (reserved height when navbar is fixed) */}
        {children ? (
          <div className="relative z-30 mx-auto w-full max-w-[90rem] px-3 pt-3 sm:px-6 sm:pt-4 lg:px-8">
            {children}
          </div>
        ) : (
          <div aria-hidden="true" className="h-14 sm:h-16" />
        )}

        {/* Bottom row: side-aligned headline + email status pill */}
        <div className="mx-auto flex w-full max-w-[90rem] flex-col items-start gap-3 px-3 pt-10 pb-5 sm:flex-row sm:items-end sm:justify-between sm:px-6 sm:pt-14 sm:pb-6 lg:px-8">
          <div className="flex flex-col items-start gap-3">
            <motion.span
              variants={itemVariants}
              initial="hidden"
              animate="show"
              className="rf-admin-title__eyebrow"
            >
              <Sparkles className="size-3.5" aria-hidden="true" />
              {isAr ? 'مركز التحكم' : 'Control Center'}
            </motion.span>

            <div className="flex items-center gap-4">
              <motion.span
                variants={itemVariants}
                initial="hidden"
                animate="show"
                aria-hidden="true"
                className="rf-admin-title__mark"
              >
                <ShieldCheck className="size-6 sm:size-7" />
              </motion.span>

              <div className="flex flex-col gap-2">
                <motion.h1
                  variants={itemVariants}
                  initial="hidden"
                  animate="show"
                  className="rf-admin-title text-start text-3xl leading-[1.2] font-bold tracking-tight sm:text-4xl lg:text-5xl"
                >
                  <span className="rf-admin-title__text">{isAr ? 'إدارة المنصة' : 'Platform Admin'}</span>
                </motion.h1>
                <span aria-hidden="true" className="rf-admin-title__rail" />
              </div>
            </div>
          </div>

          {/* Status pill matching PillNav purple glass surface (email + green dot only) */}
          <motion.div
            variants={itemVariants}
            initial="hidden"
            animate="show"
            className="relative inline-flex shrink-0 items-center gap-2 rounded-full bg-[var(--platform-glass-bg)] px-3.5 py-2 text-xs font-medium text-[var(--platform-glass-ink)] shadow-[var(--platform-glass-shadow),var(--platform-glass-rim)] backdrop-blur-[20px] backdrop-saturate-[1.6] transition-transform duration-200 hover:-translate-y-px motion-reduce:transition-none"
          >
            <span
              className="size-2 shrink-0 rounded-full bg-[var(--platform-status-live)] shadow-[0_0_8px_var(--platform-status-live-glow)]"
              aria-hidden="true"
            />
            <bdi dir="ltr" className="text-xs leading-none font-medium text-[var(--platform-glass-ink)]/90">
              {adminEmail}
            </bdi>
          </motion.div>
        </div>
      </div>
    </section>
  );
}
