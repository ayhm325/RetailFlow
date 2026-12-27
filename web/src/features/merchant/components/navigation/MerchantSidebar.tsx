import { Fragment, useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { ChevronDown, ChevronLeft, Menu, X, type LucideIcon } from 'lucide-react'
import { Dialog, Direction, Tooltip } from 'radix-ui'
import './MerchantSidebar.css'

export interface MerchantNavChild {
  id: string
  label: string
  href: string
}

export interface MerchantNavItem {
  id: string
  label: string
  icon: LucideIcon
  href?: string
  badge?: number
  sectionLabel?: string
  children?: MerchantNavChild[]
  anchorBottom?: boolean
}

export interface MerchantSidebarLabels {
  navAriaLabel: string
  expandSidebar: string
  collapseSidebar: string
  openMobileMenu: string
  closeMobileMenu: string
}

export interface MerchantSidebarProps {
  brandName: string
  logoUrl?: string | null
  items: MerchantNavItem[]
  activePath: string
  labels: MerchantSidebarLabels
  onNavigate?: (href: string) => void
  floating?: boolean
  defaultCollapsed?: boolean
  hideBrand?: boolean
  footerCard?: ReactNode
}

interface NavGroupProps {
  item: MerchantNavItem
  isOpen: boolean
  isCollapsed: boolean
  activePath: string
  onToggleGroup: () => void
  onSelectLink: (href: string) => void
}

function SidebarItem({
  item,
  isOpen,
  isCollapsed,
  activePath,
  onToggleGroup,
  onSelectLink,
}: NavGroupProps) {
  const submenuId = useId()
  const listRef = useRef<HTMLUListElement | null>(null)
  const [height, setHeight] = useState(0)
  const [tooltipOpen, setTooltipOpen] = useState(false)
  const dir = Direction.useDirection()
  const Icon = item.icon

  const hasChildren = Boolean(item.children && item.children.length > 0)
  const isLeafActive = !hasChildren && item.href === activePath

  useLayoutEffect(() => {
    const el = listRef.current
    if (!el || !hasChildren) return

    const update = () => {
      setHeight(isOpen && !isCollapsed ? el.getBoundingClientRect().height : 0)
    }
    update()

    if (typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(update)
    observer.observe(el)
    return () => observer.disconnect()
  }, [isOpen, isCollapsed, hasChildren, item.children])

  const control = hasChildren ? (
    <button
      type="button"
      className="rf-sidebar-control"
      aria-expanded={isOpen && !isCollapsed}
      aria-controls={submenuId}
      aria-label={isCollapsed ? item.label : undefined}
      onClick={onToggleGroup}
    >
      <Icon size={18} aria-hidden="true" />
      <span className="rf-sidebar-label">{item.label}</span>
      <ChevronDown size={16} className="rf-sidebar-chevron" aria-hidden="true" />
    </button>
  ) : (
    <a
      href={item.href ?? '#'}
      className="rf-sidebar-control"
      aria-current={isLeafActive ? 'page' : undefined}
      aria-label={isCollapsed ? item.label : undefined}
      onClick={e => {
        if (onNavigateHref(item.href, onSelectLink)) {
          e.preventDefault()
        }
      }}
    >
      <Icon size={18} aria-hidden="true" />
      <span className="rf-sidebar-label">{item.label}</span>
      {typeof item.badge === 'number' && item.badge > 0 && (
        <span className="rf-sidebar-badge">{item.badge > 99 ? '99+' : item.badge}</span>
      )}
    </a>
  )

  return (
    <li className={item.anchorBottom ? 'rf-sidebar-item--bottom' : undefined}>
      <Tooltip.Root
        open={isCollapsed ? tooltipOpen : false}
        onOpenChange={setTooltipOpen}
      >
        <Tooltip.Trigger asChild>{control}</Tooltip.Trigger>
        <Tooltip.Portal>
          <Tooltip.Content
            side={dir === 'rtl' ? 'left' : 'right'}
            sideOffset={10}
            className="rf-merchant-portal z-50 rounded-[var(--radius-control)] bg-foreground px-2.5 py-1 text-xs font-medium text-card shadow-md"
          >
            {item.label}
          </Tooltip.Content>
        </Tooltip.Portal>
      </Tooltip.Root>

      {hasChildren && item.children && (
        <div
          id={submenuId}
          className="rf-sidebar-submenu"
          style={{ height }}
          hidden={!isOpen || isCollapsed ? height === 0 : false}
        >
          <ul ref={listRef} className="rf-sidebar-sublist">
            {item.children.map(child => {
              const childActive = child.href === activePath
              return (
                <li key={child.id}>
                  <a
                    href={child.href}
                    className="rf-sidebar-sublink"
                    aria-current={childActive ? 'page' : undefined}
                    onClick={e => {
                      if (onNavigateHref(child.href, onSelectLink)) {
                        e.preventDefault()
                      }
                    }}
                  >
                    {child.label}
                  </a>
                </li>
              )
            })}
          </ul>
        </div>
      )}
    </li>
  )
}

function onNavigateHref(
  href: string | undefined,
  onSelectLink: (href: string) => void
): boolean {
  if (!href) return false
  onSelectLink(href)
  return true
}

export function MerchantSidebar({
  brandName,
  logoUrl,
  items,
  activePath,
  labels,
  onNavigate,
  floating = false,
  defaultCollapsed = false,
  hideBrand = false,
  footerCard,
}: MerchantSidebarProps) {
  const activeGroup = items.find(item =>
    item.children?.some(child => child.href === activePath)
  )
  const [manualOpenId, setManualOpenId] = useState<string | null>(
    activeGroup?.id ?? null
  )
  const [prevActiveGroupId, setPrevActiveGroupId] = useState<string | null>(
    activeGroup?.id ?? null
  )
  const [isCollapsed, setIsCollapsed] = useState(defaultCollapsed)
  const [mobileOpen, setMobileOpen] = useState(false)
  const [failedLogoUrl, setFailedLogoUrl] = useState<string | null>(null)
  const dir = Direction.useDirection()
  const trimmedLogoUrl = logoUrl?.trim() ?? ''
  const showLogo =
    trimmedLogoUrl.length > 0 &&
    (trimmedLogoUrl.startsWith('https://') || trimmedLogoUrl.startsWith('/')) &&
    failedLogoUrl !== trimmedLogoUrl

  if ((activeGroup?.id ?? null) !== prevActiveGroupId) {
    setPrevActiveGroupId(activeGroup?.id ?? null)
    if (activeGroup?.id) {
      setManualOpenId(activeGroup.id)
    }
  }

  const handleToggleGroup = (item: MerchantNavItem) => {
    if (isCollapsed) {
      setIsCollapsed(false)
      setManualOpenId(item.id)
      return
    }
    setManualOpenId(prev => (prev === item.id ? null : item.id))
  }

  const handleSelectLink = (href: string) => {
    onNavigate?.(href)
    setMobileOpen(false)
  }

  const renderPanel = (collapsed: boolean, isMobileDrawer: boolean) => (
    <aside
      className={`rf-sidebar rf-merchant-sidebar ${floating && !isMobileDrawer ? 'rf-sidebar--floating' : ''} ${collapsed ? 'is-collapsed' : ''}`}
    >
      {(!hideBrand || isMobileDrawer) && (
        <header className="rf-sidebar-header">
          {!hideBrand && showLogo && !collapsed && (
            <img
              src={trimmedLogoUrl}
              alt=""
              className="size-8 shrink-0 rounded-md border border-border bg-white object-contain p-0.5"
              onError={() => setFailedLogoUrl(trimmedLogoUrl)}
            />
          )}
          {!hideBrand && (
            <span className="rf-sidebar-brand" dir="auto">
              <bdi dir="auto">{brandName}</bdi>
            </span>
          )}
          {isMobileDrawer ? (
            <Dialog.Close asChild>
              <button
                type="button"
                className="rf-sidebar-toggle"
                aria-label={labels.closeMobileMenu}
              >
                <X size={18} aria-hidden="true" />
              </button>
            </Dialog.Close>
          ) : (
            <button
              type="button"
              className="rf-sidebar-toggle"
              onClick={() => setIsCollapsed(prev => !prev)}
              aria-expanded={!collapsed}
              aria-label={collapsed ? labels.expandSidebar : labels.collapseSidebar}
              title={collapsed ? labels.expandSidebar : labels.collapseSidebar}
            >
              <Menu size={18} aria-hidden="true" />
            </button>
          )}
        </header>
      )}

      <nav className="rf-sidebar-nav" aria-label={labels.navAriaLabel}>
        <ul className="rf-sidebar-list">
          {items.map((item, index) => (
            <Fragment key={item.id}>
              {item.sectionLabel && (
                <li
                  aria-hidden={collapsed ? true : undefined}
                  className={
                    collapsed
                      ? 'rf-sidebar-divider'
                      : `rf-sidebar-section-label${index === 0 ? ' is-first' : ''}`
                  }
                >
                  {!collapsed ? item.sectionLabel : null}
                </li>
              )}
              <SidebarItem
                item={item}
                isOpen={manualOpenId === item.id && !collapsed}
                isCollapsed={collapsed}
                activePath={activePath}
                onToggleGroup={() => handleToggleGroup(item)}
                onSelectLink={handleSelectLink}
              />
            </Fragment>
          ))}
        </ul>
      </nav>
      {!collapsed && footerCard}
    </aside>
  )

  return (
    <Tooltip.Provider delayDuration={200}>
      <div className="rf-sidebar-desktop-only relative shrink-0">
        {renderPanel(isCollapsed, false)}
        {hideBrand && (
          <button
            type="button"
            className="rf-sidebar-edge-toggle"
            onClick={() => setIsCollapsed(prev => !prev)}
            aria-expanded={!isCollapsed}
            aria-label={isCollapsed ? labels.expandSidebar : labels.collapseSidebar}
            title={isCollapsed ? labels.expandSidebar : labels.collapseSidebar}
          >
            <ChevronLeft
              size={14}
              aria-hidden="true"
              className={`transition-transform duration-200 rtl:rotate-180 ${isCollapsed ? 'rotate-180 rtl:rotate-0' : ''}`}
            />
          </button>
        )}
      </div>

      <div className="rf-sidebar-mobile-only">
        <Dialog.Root open={mobileOpen} onOpenChange={setMobileOpen}>
          <Dialog.Trigger asChild>
            <button
              id="mobileSidebarTrigger"
              type="button"
              className="rf-sidebar-mobile-trigger"
              aria-label={`${labels.navAriaLabel} (${labels.openMobileMenu})`}
            >
              <Menu size={18} aria-hidden="true" />
              <span>{labels.navAriaLabel}</span>
            </button>
          </Dialog.Trigger>
          <Dialog.Portal>
            <Dialog.Overlay className="rf-drawer-overlay" />
            <Dialog.Content
              dir={dir}
              className="rf-drawer-content rf-merchant-portal"
              aria-label={labels.navAriaLabel}
            >
              <Dialog.Title className="sr-only">{labels.navAriaLabel}</Dialog.Title>
              {renderPanel(false, true)}
            </Dialog.Content>
          </Dialog.Portal>
        </Dialog.Root>
      </div>
    </Tooltip.Provider>
  )
}

export default MerchantSidebar
