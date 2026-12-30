import type { ReactNode } from 'react';
import { motion, useReducedMotion, type Variants } from 'motion/react';
import { Building2, Crown, Sparkles } from 'lucide-react';
import LiquidEther from '@/components/effects/LiquidEther';

export interface CompanyHeroProps {
  isAr: boolean;
  companyName: string;
  merchantAccountId: string;
  children?: ReactNode;
}

/**
 * Full-width atmospheric hero inspired directly by PlatformAdminHero,
 * tailored for the RetailFlow Company (MerchantAccount) Dashboard.
 */
export function CompanyHero({
  isAr,
  companyName,
  merchantAccountId,
  children,
}: CompanyHeroProps) {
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
      aria-label={isAr ? 'واجهة لوحة تحكم الشركة' : 'Company Dashboard Hero'}
      className="relative z-20 w-full border-b border-white/10 bg-[var(--platform-hero-bg)] text-white shadow-[var(--shadow-raised)]"
    >
      <div aria-hidden="true" className="pointer-events-none absolute inset-0 overflow-hidden select-none">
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
        <div
          className="absolute inset-0"
          style={{
            backgroundImage:
              'linear-gradient(to bottom, var(--platform-hero-scrim-top), transparent, var(--platform-hero-scrim-bottom))',
          }}
        />
      </div>

      <div className="relative z-10 flex flex-col">
        {children ? (
          <div className="relative z-30 mx-auto w-full max-w-[90rem] px-3 pt-3 sm:px-6 sm:pt-4 lg:px-8">
            {children}
          </div>
        ) : (
          <div aria-hidden="true" className="h-10 sm:h-12" />
        )}

        <div className="mx-auto flex w-full max-w-[90rem] flex-col items-start gap-3 px-3 pt-8 pb-5 sm:flex-row sm:items-end sm:justify-between sm:px-6 sm:pt-12 sm:pb-6 lg:px-8">
          <div className="flex flex-col items-start gap-3">
            <motion.span
              variants={itemVariants}
              initial="hidden"
              animate="show"
              className="rf-admin-title__eyebrow"
            >
              <Sparkles className="size-3.5" aria-hidden="true" />
              {isAr ? 'لوحة الشركة' : 'Company Console'}
            </motion.span>

            <div className="flex items-center gap-4">
              <motion.span
                variants={itemVariants}
                initial="hidden"
                animate="show"
                aria-hidden="true"
                className="rf-admin-title__mark"
              >
                <Building2 className="size-6 sm:size-7" />
              </motion.span>

              <div className="flex flex-col gap-1.5">
                <motion.h1
                  variants={itemVariants}
                  initial="hidden"
                  animate="show"
                  className="font-semibold tracking-tight text-2xl text-white sm:text-3xl"
                >
                  {companyName || (isAr ? 'إدارة الشركة والمتاجر' : 'Company & Store Management')}
                </motion.h1>
                <motion.p
                  variants={itemVariants}
                  initial="hidden"
                  animate="show"
                  className="max-w-xl text-xs text-white/75 sm:text-sm"
                >
                  {isAr
                    ? 'إدارة اسم الشركة، إنشاء المتاجر الجديدة بانتظار موافقة المنصة، وتعيين مدير واحد نشط لكل متجر.'
                    : 'Manage company identity, create new stores pending platform approval, and appoint one active StoreManager per store.'}
                </motion.p>
              </div>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <span className="inline-flex items-center gap-1.5 rounded-full border border-white/20 bg-white/10 px-3 py-1 text-xs font-medium text-white backdrop-blur-md">
              <Crown className="size-3.5 text-amber-300" aria-hidden="true" />
              {isAr ? 'المالك الرئيسي (Prime Owner)' : 'Prime Owner (Founding Owner)'}
            </span>
            <span className="inline-flex items-center rounded-full border border-white/15 bg-black/25 px-3 py-1 font-mono text-[11px] text-white/85 backdrop-blur-md">
              <bdi dir="ltr">{merchantAccountId.slice(0, 8)}…</bdi>
            </span>
          </div>
        </div>
      </div>
    </section>
  );
}
