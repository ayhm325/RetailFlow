import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { CornerDownLeft, Search } from 'lucide-react';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';

export interface CommandPaletteItem {
  id: string;
  group: string;
  label: string;
  description?: string;
  keywords?: string[];
  icon?: ReactNode;
  onSelect: () => void;
}

export interface CommandPaletteProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  items: CommandPaletteItem[];
  isAr: boolean;
  title?: string;
  placeholder?: string;
  portalClassName?: string;
}

export function CommandPalette({
  open,
  onOpenChange,
  items,
  isAr,
  title,
  placeholder,
  portalClassName,
}: CommandPaletteProps) {
  const [query, setQuery] = useState('');
  const [activeIndex, setActiveIndex] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
        const target = event.target as HTMLElement | null;
        if (target?.isContentEditable) return;
        event.preventDefault();
        onOpenChange(!open);
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [open, onOpenChange]);

  const handleOpenChange = (next: boolean) => {
    if (!next) {
      setQuery('');
      setActiveIndex(0);
    }
    onOpenChange(next);
  };

  const filtered = useMemo(() => {
    const needle = query.trim().toLowerCase();
    if (!needle) return items;
    return items.filter(item => {
      const hay = [item.label, item.group, item.description ?? '', ...(item.keywords ?? [])]
        .join(' ')
        .toLowerCase();
      return hay.includes(needle);
    });
  }, [items, query]);

  const safeIndex = filtered.length > 0 ? Math.min(activeIndex, filtered.length - 1) : 0;

  const grouped = useMemo(() => {
    const groups: Array<{ name: string; entries: Array<{ item: CommandPaletteItem; index: number }> }> = [];
    const indexMap = new Map<string, number>();
    filtered.forEach((item, index) => {
      let groupIdx = indexMap.get(item.group);
      if (groupIdx === undefined) {
        groupIdx = groups.length;
        indexMap.set(item.group, groupIdx);
        groups.push({ name: item.group, entries: [] });
      }
      groups[groupIdx].entries.push({ item, index });
    });
    return groups;
  }, [filtered]);

  const selectItem = (item: CommandPaletteItem | undefined) => {
    if (!item) return;
    handleOpenChange(false);
    item.onSelect();
  };

  const handleKeyDown = (event: React.KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      if (filtered.length > 0) {
        setActiveIndex(prev => (prev + 1) % filtered.length);
      }
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      if (filtered.length > 0) {
        setActiveIndex(prev => (prev - 1 + filtered.length) % filtered.length);
      }
    } else if (event.key === 'Enter' && filtered.length > 0) {
      event.preventDefault();
      selectItem(filtered[safeIndex]);
    }
  };

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogContent
        showCloseButton={false}
        className={`gap-0 overflow-hidden p-0 sm:max-w-lg ${portalClassName ?? ''}`}
        onOpenAutoFocus={e => {
          e.preventDefault();
          inputRef.current?.focus();
        }}
      >
        <DialogHeader className="sr-only">
          <DialogTitle>{title ?? (isAr ? 'البحث السريع' : 'Command Palette')}</DialogTitle>
          <DialogDescription>
            {isAr
              ? 'ابحث للانتقال بسرعة بين الأقسام والعناصر.'
              : 'Search to jump quickly to sections and loaded items.'}
          </DialogDescription>
        </DialogHeader>

        <div className="flex items-center gap-2 border-b border-border px-3 py-2.5">
          <Search className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
          <Input
            ref={inputRef}
            value={query}
            onChange={e => {
              setQuery(e.target.value);
              setActiveIndex(0);
            }}
            onKeyDown={handleKeyDown}
            placeholder={
              placeholder ?? (isAr ? 'ابحث عن قسم أو عنصر...' : 'Jump to a section or item...')
            }
            aria-label={title ?? (isAr ? 'البحث السريع' : 'Command Palette')}
            className="h-8 border-0 bg-transparent px-0 shadow-none focus-visible:ring-0"
          />
          <kbd
            dir="ltr"
            className="hidden shrink-0 rounded border border-border bg-muted/60 px-1.5 py-0.5 font-mono text-[10px] text-muted-foreground sm:inline-block"
          >
            Esc
          </kbd>
        </div>

        <div
          role="listbox"
          aria-label={isAr ? 'نتائج البحث السريع' : 'Command palette results'}
          className="max-h-72 overflow-y-auto p-2"
        >
          {grouped.length === 0 ? (
            <p className="py-8 text-center text-xs text-muted-foreground">
              {isAr ? 'لا توجد نتائج مطابقة.' : 'No matching commands found.'}
            </p>
          ) : (
            <div className="flex flex-col gap-3">
              {grouped.map(group => (
                <div key={group.name} className="flex flex-col gap-1">
                  <p className="px-2 text-[11px] font-semibold tracking-wider text-muted-foreground uppercase">
                    {group.name}
                  </p>
                  {group.entries.map(({ item, index }) => {
                    const isActive = index === safeIndex;
                    return (
                      <button
                        key={item.id}
                        type="button"
                        role="option"
                        aria-selected={isActive}
                        onMouseEnter={() => setActiveIndex(index)}
                        onClick={() => selectItem(item)}
                        className={`flex w-full items-center justify-between gap-2 rounded-[var(--radius-control)] border-0 px-2.5 py-2 text-start text-xs shadow-none transition-colors ${
                          isActive
                            ? 'bg-primary/15 text-foreground'
                            : 'bg-transparent text-muted-foreground hover:bg-muted/60 hover:text-foreground'
                        }`}
                      >
                        <div className="flex min-w-0 items-center gap-2.5">
                          {item.icon && (
                            <span className="shrink-0 text-muted-foreground" aria-hidden="true">
                              {item.icon}
                            </span>
                          )}
                          <div className="flex min-w-0 flex-col">
                            <span className="truncate font-medium text-foreground">{item.label}</span>
                            {item.description && (
                              <span className="truncate text-[11px] text-muted-foreground">
                                {item.description}
                              </span>
                            )}
                          </div>
                        </div>
                        {isActive && (
                          <CornerDownLeft className="size-3.5 shrink-0 text-muted-foreground rtl:rotate-180" aria-hidden="true" />
                        )}
                      </button>
                    );
                  })}
                </div>
              ))}
            </div>
          )}
        </div>

        <div className="flex items-center justify-between border-t border-border bg-muted/20 px-3 py-1.5 text-[10px] text-muted-foreground">
          <span>
            {isAr ? '↑↓ للتنقل · Enter للفتح · Esc للإغلاق' : '↑↓ Navigate · Enter Select · Esc Close'}
          </span>
          <kbd dir="ltr" className="font-mono">Ctrl+K</kbd>
        </div>
      </DialogContent>
    </Dialog>
  );
}
