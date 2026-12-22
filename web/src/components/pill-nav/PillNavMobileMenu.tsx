import { useLayoutEffect, useRef, type MouseEvent as ReactMouseEvent, type ReactNode, type RefObject } from 'react';
import {
  BURGER,
  EASE_OUT,
  LINE_BOTTOM,
  LINE_TOP,
  MENU,
  PANEL,
  RIM,
  ROW,
  SURFACE,
  TOGGLE,
  TOGGLE_BARE,
  type LinkProps,
  type PillNavItem
} from './pill-nav.styles';

export function PillNavMobileMenu({
  rootRef,
  toggleRef,
  panelId,
  joined,
  open,
  panelShown,
  setPanelShown,
  openMenuLabel,
  closeMenuLabel,
  items,
  activeIndex,
  onToggle,
  onChoose,
  onClose,
  renderLink,
  renderFace
}: {
  rootRef: RefObject<HTMLElement | null>;
  toggleRef: RefObject<HTMLButtonElement | null>;
  panelId: string;
  joined: boolean;
  open: boolean;
  panelShown: boolean;
  setPanelShown: (shown: boolean) => void;
  openMenuLabel: string;
  closeMenuLabel: string;
  items: PillNavItem[];
  activeIndex: number;
  onToggle: () => void;
  onChoose: (item: PillNavItem, index: number, event: ReactMouseEvent<HTMLElement>) => void;
  onClose: () => void;
  renderLink: (item: PillNavItem, props: LinkProps, children: ReactNode) => ReactNode;
  renderFace: (item: PillNavItem) => ReactNode;
}) {
  const panelRef = useRef<HTMLDivElement>(null);

  useLayoutEffect(() => {
    const panel = panelRef.current;
    const root = rootRef.current;
    if (!panel || !root || typeof panel.animate !== 'function') return undefined;
    const reduce = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;
    const width = panel.offsetWidth;
    const height = panel.offsetHeight;
    const header = joined ? root.offsetHeight : (toggleRef.current?.offsetHeight ?? 44);
    const start = joined
      ? `inset(0px 0px ${Math.max(0, height - header)}px 0px round ${header / 2}px)`
      : `inset(0px 0px ${Math.max(0, height - header)}px ${Math.max(0, width - header)}px round ${header / 2}px)`;
    const end = 'inset(0px 0px 0px 0px round 24px)';
    const rows = panel.querySelectorAll('li');
    const running: Animation[] = [];
    if (open) {
      if (reduce) return undefined;
      running.push(panel.animate([{ clipPath: start }, { clipPath: end }], { duration: 560, easing: EASE_OUT }));
      rows.forEach((row, index) => {
        running.push(
          row.animate(
            [
              { opacity: 0, transform: 'translateY(-8px)' },
              { opacity: 1, transform: 'translateY(0)' }
            ],
            { duration: 420, delay: 90 + index * 40, easing: EASE_OUT, fill: 'backwards' }
          )
        );
      });
    } else {
      if (reduce) {
        queueMicrotask(() => setPanelShown(false));
        return undefined;
      }
      const morph = panel.animate([{ clipPath: end }, { clipPath: start }], {
        duration: 380,
        easing: 'cubic-bezier(0.4, 0, 0.2, 1)',
        fill: 'forwards'
      });
      morph.onfinish = () => setPanelShown(false);
      running.push(morph);
      rows.forEach(row => {
        running.push(row.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 160, fill: 'forwards' }));
      });
    }
    return () => {
      running.forEach(animation => {
        animation.onfinish = null;
        animation.cancel();
      });
    };
  }, [open, panelShown, joined, rootRef, toggleRef, setPanelShown]);

  return (
    <>
      <button
        ref={toggleRef}
        type="button"
        className={[TOGGLE, joined ? TOGGLE_BARE : SURFACE].join(' ')}
        aria-expanded={open}
        aria-controls={panelId}
        aria-label={open ? closeMenuLabel : openMenuLabel}
        onClick={onToggle}
      >
        <span className={BURGER} aria-hidden="true">
          <span className={LINE_TOP} />
          <span className={LINE_BOTTOM} />
        </span>
        {!joined && <span className={RIM} />}
      </button>

      {panelShown && (
        <div ref={panelRef} id={panelId} className={[PANEL, SURFACE].join(' ')}>
          <ul className={MENU}>
            {items.map((item, index) => (
              <li key={`${item.label}-${index}`}>
                {renderLink(
                  item,
                  {
                    className: ROW,
                    'aria-current': index === activeIndex ? 'page' : undefined,
                    tabIndex: open ? undefined : -1,
                    onClick: event => {
                      onChoose(item, index, event);
                      onClose();
                    }
                  },
                  renderFace(item)
                )}
              </li>
            ))}
          </ul>
          <span className={RIM} />
        </div>
      )}
    </>
  );
}
