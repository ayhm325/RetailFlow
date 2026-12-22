import type { RefObject } from 'react';
import { HugeiconsIcon } from '@hugeicons/react';
import {
  ArrowDataTransferHorizontalIcon,
  FavouriteIcon,
  ShoppingCart02Icon,
} from '@hugeicons/core-free-icons';
import { BadgePercent, Store } from 'lucide-react';
import { followLocalLink } from '../../hooks/useAppHeaderData';

interface AppHeaderMobileDrawerProps {
  isAr: boolean;
  activePath: string;
  basePath: string;
  dealsPath: string;
  savedPath: string;
  comparePath: string;
  cartPath: string;
  savedCount: number;
  compareCount: number;
  cartCount: number;
  mobileNavRef: RefObject<HTMLElement | null>;
  onNavigate: (to: string) => void;
  onCloseFloatingUi: () => void;
}

export function AppHeaderMobileDrawer({
  isAr,
  activePath,
  basePath,
  dealsPath,
  savedPath,
  comparePath,
  cartPath,
  savedCount,
  compareCount,
  cartCount,
  mobileNavRef,
  onNavigate,
  onCloseFloatingUi,
}: AppHeaderMobileDrawerProps) {
  return (
    <nav ref={mobileNavRef} className="rf-mobile-bottom-nav" aria-label={isAr ? 'التنقل السريع' : 'Quick navigation'}>
      <a href={basePath} onClick={event => followLocalLink(event, basePath, onNavigate, onCloseFloatingUi)} aria-current={activePath === basePath ? 'page' : undefined}><Store className="size-5" /><span>{isAr ? 'الرئيسية' : 'Home'}</span></a>
      <a href={dealsPath} onClick={event => followLocalLink(event, dealsPath, onNavigate, onCloseFloatingUi)} aria-current={activePath.endsWith('/deals') ? 'page' : undefined}><BadgePercent className="size-5" /><span>{isAr ? 'العروض' : 'Deals'}</span></a>
      <a href={savedPath} onClick={event => followLocalLink(event, savedPath, onNavigate, onCloseFloatingUi)} aria-current={activePath.endsWith('/saved') ? 'page' : undefined}><HugeiconsIcon icon={FavouriteIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span>{isAr ? 'المفضلة' : 'Saved'}</span>{savedCount > 0 && <i>{savedCount}</i>}</a>
      <a href={comparePath} onClick={event => followLocalLink(event, comparePath, onNavigate, onCloseFloatingUi)} aria-current={activePath.endsWith('/compare') ? 'page' : undefined}><HugeiconsIcon icon={ArrowDataTransferHorizontalIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span>{isAr ? 'مقارنة' : 'Compare'}</span>{compareCount > 0 && <i>{compareCount}</i>}</a>
      <a href={cartPath} onClick={event => followLocalLink(event, cartPath, onNavigate, onCloseFloatingUi)} aria-current={activePath.endsWith('/cart') ? 'page' : undefined}><HugeiconsIcon icon={ShoppingCart02Icon} size={20} strokeWidth={1.85} aria-hidden="true" /><span>{isAr ? 'السلة' : 'Cart'}</span>{cartCount > 0 && <i>{cartCount}</i>}</a>
    </nav>
  );
}
