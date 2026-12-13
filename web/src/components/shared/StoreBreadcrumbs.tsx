import type { MouseEvent } from 'react';
import { ChevronRight } from 'lucide-react';
import { shouldHandleSpaNavigation } from '@/lib/navigation';
import { useAppPreferences } from '@/lib/app-preferences';

interface StoreBreadcrumbsProps {
  slug: string;
  current: string;
  parent?: { label: string; href: string };
  onNavigate: (to: string) => void;
}

export function StoreBreadcrumbs({ slug, current, parent, onNavigate }: StoreBreadcrumbsProps) {
  const { isAr } = useAppPreferences();
  const homeHref = `/s/${encodeURIComponent(slug)}`;
  const handleLink = (href: string) => (event: MouseEvent<HTMLAnchorElement>) => {
    if (!shouldHandleSpaNavigation(event)) return;
    event.preventDefault();
    onNavigate(href);
  };

  return (
    <nav className="rf-breadcrumbs" aria-label={isAr ? 'مسار التنقل' : 'Breadcrumb'}>
      <ol>
        <li><a href={homeHref} onClick={handleLink(homeHref)}>{isAr ? 'المتجر' : 'Store'}</a></li>
        {parent && <li><ChevronRight className="size-3.5 rtl:rotate-180" aria-hidden="true" /><a href={parent.href} onClick={handleLink(parent.href)}>{parent.label}</a></li>}
        <li aria-current="page"><ChevronRight className="size-3.5 rtl:rotate-180" aria-hidden="true" /><span>{current}</span></li>
      </ol>
    </nav>
  );
}
