/*
 * Adapted from React Bits (https://reactbits.dev / https://github.com/DavidHDev/react-bits)
 * Copyright (c) David Haz (React Bits). Licensed under MIT + Commons Clause License Condition v1.0.
 * Modified for RetailFlow: React 19 ref/effect lint compliance, jsdom ResizeObserver/WAAPI guards,
 * logical RTL alignment, localized disclosure labels, and WCAG 2.2 AA contrast preservation.
 */
'use client';

import {
  useEffect,
  useId,
  useRef,
  useState,
  type CSSProperties,
  type MouseEvent as ReactMouseEvent,
  type PointerEvent as ReactPointerEvent,
  type ReactNode
} from 'react';
import {
  BAR,
  clamp,
  contrastInk,
  DEFAULT_ITEMS,
  DOT,
  FACE,
  FACE_ALT,
  FILL,
  GLIDE,
  INK,
  INK_ITEM,
  ITEM,
  LIST,
  LOGO,
  LOGO_LINK,
  MARK,
  MEASURE,
  RIM,
  ROOT,
  ROOT_RIM,
  SIZES,
  SLOT,
  SURFACE,
  THEMES,
  TRACK,
  type LinkProps,
  type PillNavItem,
  type PillNavProps
} from './pill-nav/pill-nav.styles';
import { PillNavMobileMenu } from './pill-nav/PillNavMobileMenu';
import { usePillNavEngine } from './pill-nav/usePillNavEngine';

export type { PillNavItem, PillNavProps };

const PillNav = ({
  logo,
  logoAlt = 'Logo',
  logoHref = '#',
  onLogoClick,
  items = DEFAULT_ITEMS,
  activeHref,
  defaultActiveIndex = 0,
  onItemClick,
  linkComponent: LinkComponentProp = 'a',
  theme = 'dark',
  layout = 'split',
  size = 'md',
  surface = 'glass',
  itemStyle = 'pill',
  hoverEffect = 'fill',
  indicator = 'dot',
  highlightColor,
  highlightTextColor,
  barColor,
  textColor,
  bounce = 0.3,
  stretch = 0.5,
  intro = true,
  collapse = 'auto',
  onMenuToggle,
  openMenuLabel = 'Open menu',
  closeMenuLabel = 'Close menu',
  ariaLabel = 'Main',
  className = '',
  style
}: PillNavProps) => {
  const LinkComponent = LinkComponentProp as unknown as React.FC<Record<string, unknown>>;
  const panelId = useId();
  const markRef = useRef<HTMLSpanElement>(null);
  const [selected, setSelected] = useState(defaultActiveIndex);
  const [open, setOpen] = useState(false);
  const [panelShown, setPanelShown] = useState(false);

  const controlled = activeHref !== undefined;
  const activeIndex = controlled ? items.findIndex(item => item.href === activeHref) : selected;
  const joined = layout === 'joined';
  const hasLogo = Boolean(logo);
  const fill = hoverEffect === 'fill';
  const glide = !fill && (hoverEffect === 'glide' || indicator === 'pill');

  const {
    rootRef, barRef, trackRef, glideRef, inkRef, dotRef, logoRef, toggleRef,
    measureRef, measureListRef, slotRefs, engineRef, collapsed
  } = usePillNavEngine({
    itemsLength: items.length,
    collapse,
    joined,
    hasLogo,
    size,
    intro,
    settings: {
      hoverEffect,
      indicator,
      activeIndex,
      bounce: clamp(bounce, 0, 1),
      stretch: clamp(stretch, 0, 1)
    }
  });

  const palette = THEMES[theme] ?? THEMES.dark;
  const vars: Record<string, string> = { ...palette, ...(SIZES[size] ?? SIZES.md) };
  if (surface === 'glass') vars['--pn-blur'] = 'blur(20px) saturate(1.6)';
  if (surface === 'solid') { vars['--pn-surface'] = palette['--pn-solid']; vars['--pn-blur'] = 'none'; }
  if (surface === 'none') {
    vars['--pn-surface'] = 'transparent';
    vars['--pn-shadow'] = 'none';
    vars['--pn-blur'] = 'none';
    vars['--pn-edge'] = 'transparent';
    vars['--pn-rim'] = 'transparent';
  }
  if (barColor) { vars['--pn-surface'] = barColor; vars['--pn-solid'] = barColor; }
  if (textColor) { vars['--pn-strong'] = textColor; vars['--pn-text'] = `color-mix(in srgb, ${textColor} 88%, transparent)`; }
  if (highlightColor) {
    vars['--pn-pill'] = highlightColor;
    vars['--pn-dot'] = highlightColor;
    vars['--pn-pill-shadow'] = 'inset 0 1px 0 rgba(255, 255, 255, 0.22), 0 6px 16px -6px rgba(0, 0, 0, 0.45)';
    vars['--pn-pill-ink'] = highlightTextColor || contrastInk(highlightColor) || palette['--pn-pill-ink'];
  } else if (highlightTextColor) {
    vars['--pn-pill-ink'] = highlightTextColor;
  }

  useEffect(() => {
    if (!collapsed && open) {
      queueMicrotask(() => setOpen(false));
    }
  }, [collapsed, open]);

  useEffect(() => {
    if (!open) return undefined;
    const onPointerDown = (event: PointerEvent) => {
      const target = event.target;
      if (target instanceof Node && rootRef.current?.contains(target)) return;
      setOpen(false);
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      setOpen(false);
      toggleRef.current?.focus();
    };
    document.addEventListener('pointerdown', onPointerDown);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('pointerdown', onPointerDown);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [open, rootRef, toggleRef]);

  const spin = (event: ReactPointerEvent) => {
    const mark = markRef.current;
    if (!mark || event.pointerType === 'touch' || mark.getAnimations().length) return;
    if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;
    mark.animate([{ transform: 'rotate(0deg)' }, { transform: 'rotate(360deg)' }], {
      duration: 900,
      easing: 'cubic-bezier(0.65, 0, 0.25, 1)'
    });
  };

  const choose = (item: PillNavItem, index: number, event: ReactMouseEvent<HTMLElement>) => {
    onItemClick?.(item, index, event);
    if (!controlled) setSelected(index);
  };

  const toggle = () => {
    const next = !open;
    if (next) setPanelShown(true);
    setOpen(next);
    onMenuToggle?.(next);
  };

  const link = (item: PillNavItem, props: LinkProps, children: ReactNode) =>
    !item.href ? (
      <button type="button" {...props}>{children}</button>
    ) : (
      <LinkComponent href={item.href} {...props}>{children}</LinkComponent>
    );

  const face = (item: PillNavItem) => (
    <>
      {item.icon}
      {item.label}
    </>
  );

  return (
    <nav
      ref={rootRef}
      className={[ROOT, joined ? SURFACE : '', className].filter(Boolean).join(' ')}
      data-layout={layout}
      data-items={itemStyle}
      data-collapsed={collapsed ? '' : undefined}
      data-open={open ? '' : undefined}
      data-panel={panelShown ? '' : undefined}
      style={{ ...vars, ...style } as CSSProperties}
      aria-label={ariaLabel}
    >
      {logo && (
        <span ref={logoRef} className={[LOGO, joined ? '' : SURFACE].filter(Boolean).join(' ')}>
          <LinkComponent href={logoHref} className={LOGO_LINK} aria-label={logoAlt} onPointerEnter={spin} onClick={onLogoClick}>
            <span ref={markRef} className={MARK}>
              {typeof logo === 'string' ? <img src={logo} alt="" draggable={false} /> : logo}
            </span>
          </LinkComponent>
          {!joined && <span className={RIM} />}
        </span>
      )}

      {!collapsed && (
        <div ref={barRef} className={[BAR, joined ? '' : SURFACE].filter(Boolean).join(' ')}>
          <div ref={trackRef} className={TRACK} onPointerLeave={() => engineRef.current?.leave()}>
            <ul className={LIST}>
              {items.map((item, index) => (
                <li
                  key={`${item.label}-${index}`}
                  ref={element => { slotRefs.current[index] = element; }}
                  className={SLOT}
                  data-on={fill && indicator === 'pill' && index === activeIndex ? '' : undefined}
                  onPointerEnter={event => engineRef.current?.enter(index, event)}
                  onPointerDown={event => engineRef.current?.press(event)}
                  onFocus={event => engineRef.current?.focus(index, event)}
                  onBlur={() => engineRef.current?.blur()}
                >
                  {link(
                    item,
                    {
                      className: ITEM,
                      'aria-current': index === activeIndex ? 'page' : undefined,
                      'aria-label': item.ariaLabel,
                      onClick: event => choose(item, index, event)
                    },
                    <>
                      {fill && <span className={FILL} aria-hidden="true" />}
                      <span className={FACE}>{face(item)}</span>
                      {fill && <span className={FACE_ALT} aria-hidden="true">{face(item)}</span>}
                    </>
                  )}
                </li>
              ))}
            </ul>
            {glide && <span ref={glideRef} className={GLIDE} aria-hidden="true" />}
            {glide && (
              <div ref={inkRef} className={INK} aria-hidden="true">
                {items.map((item, index) => (
                  <span key={`${item.label}-${index}`} className={INK_ITEM}>{face(item)}</span>
                ))}
              </div>
            )}
            {indicator === 'dot' && <span ref={dotRef} className={DOT} aria-hidden="true" />}
          </div>
          {!joined && <span className={RIM} />}
        </div>
      )}

      {collapsed && (
        <PillNavMobileMenu
          rootRef={rootRef}
          toggleRef={toggleRef}
          panelId={panelId}
          joined={joined}
          open={open}
          panelShown={panelShown}
          setPanelShown={setPanelShown}
          openMenuLabel={openMenuLabel}
          closeMenuLabel={closeMenuLabel}
          items={items}
          activeIndex={activeIndex}
          onToggle={toggle}
          onChoose={choose}
          onClose={() => { setOpen(false); onMenuToggle?.(false); }}
          renderLink={link}
          renderFace={face}
        />
      )}

      <div className="pointer-events-none invisible absolute inset-0 overflow-hidden" aria-hidden="true">
        <div ref={measureRef} className={MEASURE}>
          <div ref={measureListRef} className={LIST}>
            {items.map((item, index) => (
              <span key={`${item.label}-${index}`} className={INK_ITEM}>{face(item)}</span>
            ))}
          </div>
        </div>
      </div>

      {joined && <span className={ROOT_RIM} />}
    </nav>
  );
};

export default PillNav;
