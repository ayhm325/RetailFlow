import { useEffect, useState, type ReactNode } from 'react';
import type { LucideIcon } from 'lucide-react';
import { ChevronsLeft, ChevronsRight, LogOut, Menu, Search } from 'lucide-react';
import { cn } from 'cn';
import { CommandPalette, type CommandPaletteItem } from '@/components/shared/CommandPalette';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { Sheet, SheetContent, SheetDescription, SheetTitle } from '@/components/ui/sheet';
import type { ConsoleAccountMenuItem, ConsoleNavGroup, ConsoleTone } from './console-types';

const COLLAPSE_STORAGE_KEY = 'retailflow.console.sidebar-collapsed';

function readCollapsed(): boolean {
  try {
    return window.localStorage.getItem(COLLAPSE_STORAGE_KEY) === '1';
  } catch {
    return false;
  }
}

const NAV_BADGE_TONE: Record<ConsoleTone, string> = {
  neutral: 'bg-white/12 text-white/85',
  info: 'bg-indigo-400/25 text-indigo-100',
  success: 'bg-emerald-400/20 text-emerald-100',
  warning: 'bg-amber-400/25 text-amber-100',
  danger: 'bg-rose-500/30 text-rose-100',
};

export interface ConsoleShellProps {
  isAr: boolean;
  productLabel: string;
  consoleLabel: string;
  brandIcon: LucideIcon;
  navLabel: string;
  navGroups: ConsoleNavGroup[];
  activeId: string;
  onSelect: (id: string) => void;
  /** Optional context block at the top of the sidebar (e.g. tenant name + status). */
  sidebarContext?: ReactNode;
  /** Label of the current view shown in the top bar. */
  topbarTitle: string;
  topbarActions?: ReactNode;
  accountName?: string;
  accountDetail?: string;
  accountMenuItems?: ConsoleAccountMenuItem[];
  /** Quick-jump actions exposed through the Ctrl/Cmd+K command palette. */
  commandItems?: CommandPaletteItem[];
  children: ReactNode;
}

function initials(value: string): string {
  const parts = value.trim().split(/[\s@._-]+/).filter(Boolean);
  return (parts[0]?.[0] ?? '?').concat(parts[1]?.[0] ?? '').toUpperCase();
}

function SidebarNav({
  groups,
  activeId,
  collapsed,
  onSelect,
}: {
  groups: ConsoleNavGroup[];
  activeId: string;
  collapsed: boolean;
  onSelect: (id: string) => void;
}) {
  return (
    <div className="flex flex-col gap-5">
      {groups.map((group) => (
        <div key={group.id} className="flex flex-col gap-1">
          {group.label && !collapsed ? (
            <p className="px-3 pb-1 text-[11px] font-semibold tracking-wide text-[var(--console-sidebar-muted)] uppercase">
              {group.label}
            </p>
          ) : null}
          <ul className="flex flex-col gap-0.5">
            {group.items.map((item) => {
              const active = item.id === activeId;
              const Icon = item.icon;
              return (
                <li key={item.id}>
                  <button
                    type="button"
                    onClick={() => onSelect(item.id)}
                    aria-current={active ? 'page' : undefined}
                    title={collapsed ? item.label : undefined}
                    data-active={active ? 'true' : undefined}
                    className={cn(
                      'rf-console-nav-item group flex w-full cursor-pointer items-center gap-3 rounded-lg px-3 py-2 text-sm font-medium transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-300/60',
                      collapsed && 'justify-center px-0'
                    )}
                  >
                    <Icon className="size-[18px] shrink-0" aria-hidden="true" />
                    {collapsed ? (
                      <span className="sr-only">{item.label}</span>
                    ) : (
                      <span className="min-w-0 flex-1 truncate text-start">{item.label}</span>
                    )}
                    {!collapsed && item.badge !== undefined && item.badge !== 0 ? (
                      <span
                        className={cn(
                          'min-w-5 rounded-full px-1.5 py-0.5 text-center text-[11px] font-semibold tabular-nums',
                          NAV_BADGE_TONE[item.badgeTone ?? 'neutral']
                        )}
                      >
                        {item.badge}
                      </span>
                    ) : null}
                  </button>
                </li>
              );
            })}
          </ul>
        </div>
      ))}
    </div>
  );
}

/**
 * Shared layout for operator consoles (Platform Admin, Company). Provides a
 * collapsible sidebar (sheet on small screens), a sticky top bar with an
 * account menu, and a bounded content area. Purely presentational: data,
 * routing and authorization stay in the owning feature.
 */
export function ConsoleShell({
  isAr,
  productLabel,
  consoleLabel,
  brandIcon: BrandIcon,
  navLabel,
  navGroups,
  activeId,
  onSelect,
  sidebarContext,
  topbarTitle,
  topbarActions,
  accountName,
  accountDetail,
  accountMenuItems = [],
  commandItems,
  children,
}: ConsoleShellProps) {
  const [collapsed, setCollapsed] = useState(readCollapsed);
  const [mobileOpen, setMobileOpen] = useState(false);
  const [paletteOpen, setPaletteOpen] = useState(false);
  const hasCommands = Boolean(commandItems && commandItems.length > 0);

  useEffect(() => {
    try {
      window.localStorage.setItem(COLLAPSE_STORAGE_KEY, collapsed ? '1' : '0');
    } catch {
      // Storage may be unavailable (private mode); collapse state is cosmetic.
    }
  }, [collapsed]);

  const handleSelect = (id: string) => {
    setMobileOpen(false);
    onSelect(id);
  };

  const brand = (compact: boolean) => (
    <div className={cn('flex items-center gap-3', compact && 'justify-center')}>
      <span className="flex size-9 shrink-0 items-center justify-center rounded-xl bg-gradient-to-br from-indigo-500 to-violet-600 text-white shadow-[0_6px_16px_-6px_rgba(99,102,241,0.8)]">
        <BrandIcon className="size-[18px]" aria-hidden="true" />
      </span>
      {compact ? null : (
        <div className="min-w-0 leading-tight">
          <p className="truncate text-sm font-semibold text-white">{productLabel}</p>
          <p className="truncate text-xs text-[var(--console-sidebar-muted)]">{consoleLabel}</p>
        </div>
      )}
    </div>
  );

  const CollapseIcon = (collapsed ? !isAr : isAr) ? ChevronsRight : ChevronsLeft;

  return (
    <div dir={isAr ? 'rtl' : 'ltr'} className="rf-admin-console rf-console flex min-h-screen bg-background text-foreground">
      <aside
        className={cn(
          'rf-console-sidebar sticky top-0 hidden h-screen shrink-0 flex-col border-e border-[var(--console-sidebar-border)] transition-[width] duration-200 lg:flex',
          collapsed ? 'w-[76px]' : 'w-64'
        )}
      >
        <div className={cn('flex h-16 items-center border-b border-[var(--console-sidebar-border)]', collapsed ? 'justify-center px-2' : 'px-4')}>
          {brand(collapsed)}
        </div>
        {sidebarContext && !collapsed ? <div className="px-3 pt-4">{sidebarContext}</div> : null}
        <nav aria-label={navLabel} className="flex-1 overflow-y-auto px-3 py-4">
          <SidebarNav groups={navGroups} activeId={activeId} collapsed={collapsed} onSelect={handleSelect} />
        </nav>
        <div className="border-t border-[var(--console-sidebar-border)] p-3">
          <button
            type="button"
            onClick={() => setCollapsed((v) => !v)}
            className={cn(
              'rf-console-nav-item flex w-full cursor-pointer items-center gap-3 rounded-lg px-3 py-2 text-xs font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-300/60',
              collapsed && 'justify-center px-0'
            )}
            aria-label={collapsed ? (isAr ? 'توسيع القائمة' : 'Expand sidebar') : isAr ? 'طي القائمة' : 'Collapse sidebar'}
          >
            <CollapseIcon className="size-4" aria-hidden="true" />
            {collapsed ? null : <span>{isAr ? 'طي القائمة' : 'Collapse'}</span>}
          </button>
        </div>
      </aside>

      <Sheet open={mobileOpen} onOpenChange={setMobileOpen}>
        <SheetContent
          side="start"
          className="rf-console-sidebar w-[min(86vw,18rem)] gap-0 border-[var(--console-sidebar-border)] p-0"
          closeLabel={isAr ? 'إغلاق القائمة' : 'Close menu'}
        >
          <SheetTitle className="sr-only">{consoleLabel}</SheetTitle>
          <SheetDescription className="sr-only">{navLabel}</SheetDescription>
          <div className="flex h-16 items-center border-b border-[var(--console-sidebar-border)] px-4">{brand(false)}</div>
          {sidebarContext ? <div className="px-3 pt-4">{sidebarContext}</div> : null}
          <nav aria-label={navLabel} className="px-3 py-4">
            <SidebarNav groups={navGroups} activeId={activeId} collapsed={false} onSelect={handleSelect} />
          </nav>
        </SheetContent>
      </Sheet>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-[var(--z-header)] flex h-16 items-center gap-3 border-b border-border bg-card/90 px-4 backdrop-blur-md sm:px-6">
          <Button
            type="button"
            variant="ghost"
            size="icon"
            className="size-9 lg:hidden"
            onClick={() => setMobileOpen(true)}
            aria-label={isAr ? 'فتح القائمة' : 'Open menu'}
          >
            <Menu className="size-5" aria-hidden="true" />
          </Button>
          <p className="min-w-0 flex-1 truncate text-sm font-semibold text-foreground">{topbarTitle}</p>
          {hasCommands ? (
            <button
              type="button"
              onClick={() => setPaletteOpen(true)}
              className="hidden cursor-pointer items-center gap-2 rounded-lg border border-border bg-well/60 px-2.5 py-1.5 text-xs text-muted-foreground transition-colors hover:bg-well hover:text-foreground focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-ring/40 md:inline-flex"
              aria-keyshortcuts="Control+K Meta+K"
            >
              <Search className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'انتقال سريع' : 'Quick jump'}</span>
              <kbd dir="ltr" className="rounded border border-border bg-card px-1.5 py-px text-[10px] font-medium">
                Ctrl K
              </kbd>
            </button>
          ) : null}
          <div className="flex items-center gap-1.5">{topbarActions}</div>
          {accountName ? (
            <DropdownMenu dir={isAr ? 'rtl' : 'ltr'}>
              <DropdownMenuTrigger asChild>
                <button
                  type="button"
                  className="flex cursor-pointer items-center gap-2 rounded-full border border-border bg-card py-1 ps-1 pe-1 text-start transition-colors hover:bg-well focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-ring/40 sm:pe-3"
                  aria-label={isAr ? `قائمة الحساب: ${accountName}` : `Account menu: ${accountName}`}
                >
                  <span className="flex size-7 items-center justify-center rounded-full bg-primary text-[11px] font-semibold text-primary-foreground">
                    {initials(accountName)}
                  </span>
                  <span className="hidden max-w-40 truncate text-xs font-medium sm:block">{accountName}</span>
                </button>
              </DropdownMenuTrigger>
              <DropdownMenuContent className="min-w-56">
                <div className="px-2.5 py-2">
                  <p className="truncate text-xs font-semibold">{accountName}</p>
                  {accountDetail ? <p className="truncate text-[11px] text-muted-foreground">{accountDetail}</p> : null}
                </div>
                {accountMenuItems.length > 0 ? <DropdownMenuSeparator /> : null}
                {accountMenuItems.map((item) => {
                  const ItemIcon = item.icon ?? (item.destructive ? LogOut : undefined);
                  return (
                    <DropdownMenuItem
                      key={item.id}
                      variant={item.destructive ? 'destructive' : 'default'}
                      disabled={item.disabled}
                      onSelect={item.onSelect}
                    >
                      {ItemIcon ? <ItemIcon aria-hidden="true" /> : null}
                      {item.label}
                    </DropdownMenuItem>
                  );
                })}
              </DropdownMenuContent>
            </DropdownMenu>
          ) : null}
        </header>

        <main id="main-content" className="mx-auto w-full max-w-[84rem] flex-1 space-y-6 px-4 py-6 sm:px-6 lg:px-8 lg:py-8">
          {children}
        </main>
      </div>

      {hasCommands ? (
        <CommandPalette
          open={paletteOpen}
          onOpenChange={setPaletteOpen}
          items={commandItems ?? []}
          isAr={isAr}
          title={isAr ? 'انتقال سريع' : 'Quick jump'}
          placeholder={isAr ? 'ابحث عن قسم أو إجراء...' : 'Search sections and actions...'}
        />
      ) : null}
    </div>
  );
}
