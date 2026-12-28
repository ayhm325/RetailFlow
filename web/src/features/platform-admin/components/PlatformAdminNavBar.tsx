import { useEffect, useState, type CSSProperties } from 'react';
import {
  History,
  LayoutDashboard,
  LogOut,
  PlusCircle,
  RefreshCw,
  Settings,
  ShieldCheck,
  Store as StoreIcon,
} from 'lucide-react';
import { LanguageToggle } from '@/app/components/header/AppHeaderActions';
import PillNav from '@/components/effects/PillNav';
import { Button } from '@/components/ui/button';
import type { PlatformSectionId } from '../pages/PlatformAdminPage';

export interface PlatformAdminNavBarProps {
  isAr: boolean;
  activeSection: PlatformSectionId;
  refreshing: boolean;
  onSelectSection: (section: PlatformSectionId) => void;
  onToggleLang: () => void;
  onRefresh: () => void;
  onLogout: () => void;
}

/**
 * Fixed floating PillNav glass navbar + end actions capsule (Language, Refresh, Sign Out)
 * for the authenticated Platform Admin Console.
 */
export function PlatformAdminNavBar({
  isAr,
  activeSection,
  refreshing,
  onSelectSection,
  onToggleLang,
  onRefresh,
  onLogout,
}: PlatformAdminNavBarProps) {
  const navItems: Array<{
    id: PlatformSectionId;
    label: string;
    href: string;
    icon: typeof LayoutDashboard;
  }> = [
    { id: 'all', label: isAr ? 'نظرة عامة' : 'Overview', href: '/platform', icon: LayoutDashboard },
    { id: 'stores', label: isAr ? 'دليل المتاجر' : 'Stores Directory', href: '/platform/stores', icon: StoreIcon },
    { id: 'provision', label: isAr ? 'متجر جديد' : 'Provision Store', href: '/platform/provision', icon: PlusCircle },
    { id: 'audit', label: isAr ? 'سجل التدقيق' : 'Audit Log', href: '/platform/audit', icon: History },
    { id: 'operations', label: isAr ? 'العمليات' : 'Operations', href: '/platform/operations', icon: Settings },
    { id: 'access', label: isAr ? 'المشرفون والصلاحيات' : 'Access & Admins', href: '/platform/access', icon: ShieldCheck },
  ];

  const activeNavHref = activeSection === 'all' ? '/platform' : `/platform/${activeSection}`;
  const [scrolled, setScrolled] = useState(false);

  useEffect(() => {
    const onScroll = () => setScrolled(window.scrollY > 40);
    onScroll();
    window.addEventListener('scroll', onScroll, { passive: true });
    return () => window.removeEventListener('scroll', onScroll);
  }, []);

  return (
    <div
      className={`pointer-events-none fixed inset-x-0 top-0 z-40 transition-colors duration-200 motion-reduce:transition-none ${
        scrolled
          ? 'bg-gradient-to-b from-[var(--platform-hero-bg)]/55 via-[var(--platform-hero-bg)]/20 to-transparent pb-3'
          : ''
      }`}
    >
      <div className="mx-auto w-full max-w-[90rem] px-3 pt-3 sm:px-6 sm:pt-4 lg:px-8">
        <header className="pointer-events-auto flex w-full items-center justify-between gap-2.5">
          <div className="min-w-0 flex-1">
            <PillNav
              logo={<StoreIcon className="size-4" aria-hidden="true" />}
              logoAlt={isAr ? 'نظرة عامة' : 'Overview'}
              logoHref="/platform"
              onLogoClick={event => {
                event.preventDefault();
                onSelectSection('all');
              }}
              items={navItems.map(item => {
                const Icon = item.icon;
                return {
                  label: item.label,
                  href: item.href,
                  icon: <Icon aria-hidden="true" />,
                  ariaLabel: item.label,
                };
              })}
              activeHref={activeNavHref}
              onItemClick={(_item, index, event) => {
                const target = navItems[index];
                if (!target) return;
                event.preventDefault();
                onSelectSection(target.id);
              }}
              theme="dark"
              barColor="var(--platform-glass-bg)"
              layout="split"
              size="md"
              surface="glass"
              itemStyle="pill"
              hoverEffect="fill"
              indicator="dot"
              bounce={0.3}
              stretch={0.5}
              collapse="auto"
              intro
              ariaLabel={isAr ? 'أقسام وحدة تحكم المنصة' : 'Platform console sections'}
              openMenuLabel={isAr ? 'فتح القائمة' : 'Open menu'}
              closeMenuLabel={isAr ? 'إغلاق القائمة' : 'Close menu'}
              className="w-full justify-start"
              style={
                {
                  '--pn-tile': 'var(--platform-pill-tile)',
                  '--pn-tile-rim': 'var(--platform-pill-tile-rim)',
                } as CSSProperties
              }
            />
          </div>

          {/* End Actions: Language, Refresh, Sign Out */}
          <div className="flex h-11 shrink-0 items-center gap-1 rounded-full border border-white/10 bg-[var(--platform-glass-bg)] px-1.5 text-[var(--platform-glass-ink)] shadow-[var(--platform-glass-shadow)] backdrop-blur-xl">
            <div className="flex items-center gap-1 [&_button]:text-[var(--platform-glass-ink)] [&_button:hover]:bg-white/10">
              <LanguageToggle
                id="btnPlatformLang"
                isAr={isAr}
                onToggle={onToggleLang}
              />
              <Button
                type="button"
                variant="ghost"
                size="icon"
                className="size-8 rounded-full"
                onClick={onRefresh}
                disabled={refreshing}
                aria-label={isAr ? 'تحديث' : 'Refresh'}
                title={isAr ? 'تحديث' : 'Refresh'}
              >
                <RefreshCw
                  className={refreshing ? 'size-4 animate-spin' : 'size-4'}
                  aria-hidden="true"
                />
              </Button>
            </div>
            <Button
              type="button"
              variant="ghost"
              size="sm"
              className="h-8 gap-1.5 rounded-full px-2.5 text-xs font-semibold text-[var(--platform-danger-ink)] hover:bg-[var(--platform-danger-hover-bg)] hover:text-[var(--platform-danger-ink-hover)] sm:px-3"
              onClick={onLogout}
              aria-label={isAr ? 'تسجيل الخروج' : 'Sign Out'}
            >
              <LogOut className="size-4 shrink-0" aria-hidden="true" />
              <span className="hidden md:inline">{isAr ? 'تسجيل الخروج' : 'Sign Out'}</span>
            </Button>
          </div>
        </header>
      </div>
    </div>
  );
}
