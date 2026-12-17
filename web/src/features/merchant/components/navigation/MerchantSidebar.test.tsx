import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { Home, Package, Settings, ShoppingCart } from 'lucide-react'
import { Direction } from 'radix-ui'
import { describe, expect, it, vi } from 'vitest'
import {
  MerchantSidebar,
  type MerchantNavItem,
} from '@/features/merchant/components/navigation/MerchantSidebar'

const SAMPLE_ITEMS: MerchantNavItem[] = [
  { id: 'home', label: 'الرئيسية', icon: Home, href: '/merchant' },
  {
    id: 'catalog',
    label: 'الكتالوج',
    icon: Package,
    children: [
      { id: 'items', label: 'المنتجات', href: '/merchant/catalog/items' },
      { id: 'stock', label: 'المخزون', href: '/merchant/catalog/stock' },
    ],
  },
  { id: 'orders', label: 'الطلبات', icon: ShoppingCart, href: '/merchant/orders' },
  {
    id: 'settings',
    label: 'الإعدادات',
    icon: Settings,
    href: '/merchant/settings',
    anchorBottom: true,
  },
]

const LABELS = {
  navAriaLabel: 'تنقل التاجر',
  expandSidebar: 'توسيع القائمة الجانبية',
  collapseSidebar: 'طي القائمة الجانبية',
  openMobileMenu: 'فتح قائمة التاجر',
  closeMobileMenu: 'إغلاق قائمة التاجر',
}

describe('MerchantSidebar (RetailFlow adapted)', () => {
  it('renders a nav landmark with links for destinations and disclosure buttons for groups', () => {
    render(
      <MerchantSidebar
        brandName="دار الحرف"
        items={SAMPLE_ITEMS}
        activePath="/merchant/orders"
        labels={LABELS}
        onNavigate={vi.fn()}
      />
    )

    expect(screen.getByRole('navigation', { name: 'تنقل التاجر' })).toBeInTheDocument()
    const ordersLink = screen.getByRole('link', { name: 'الطلبات' })
    expect(ordersLink).toHaveAttribute('href', '/merchant/orders')
    expect(ordersLink).toHaveAttribute('aria-current', 'page')

    const catalogBtn = screen.getByRole('button', { name: 'الكتالوج' })
    expect(catalogBtn).toHaveAttribute('aria-expanded', 'false')
    expect(catalogBtn).toHaveAttribute('aria-controls')
  })

  it('auto-expands parent group when a child route is active and calls onNavigate on link click', () => {
    const onNavigate = vi.fn()
    render(
      <MerchantSidebar
        brandName="دار الحرف"
        items={SAMPLE_ITEMS}
        activePath="/merchant/catalog/items"
        labels={LABELS}
        onNavigate={onNavigate}
      />
    )

    const catalogBtn = screen.getByRole('button', { name: 'الكتالوج' })
    expect(catalogBtn).toHaveAttribute('aria-expanded', 'true')

    const itemsLink = screen.getByRole('link', { name: 'المنتجات' })
    expect(itemsLink).toHaveAttribute('aria-current', 'page')

    const ordersLink = screen.getByRole('link', { name: 'الطلبات' })
    fireEvent.click(ordersLink)
    expect(onNavigate).toHaveBeenCalledWith('/merchant/orders')
  })

  it('collapses sidebar while preserving accessible names and expands on collapsed group click', () => {
    render(
      <MerchantSidebar
        brandName="دار الحرف"
        items={SAMPLE_ITEMS}
        activePath="/merchant"
        labels={LABELS}
        onNavigate={vi.fn()}
      />
    )

    const toggle = screen.getByRole('button', { name: 'طي القائمة الجانبية' })
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    fireEvent.click(toggle)

    const expandToggle = screen.getByRole('button', { name: 'توسيع القائمة الجانبية' })
    expect(expandToggle).toBeInTheDocument()
    expect(expandToggle).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByRole('link', { name: 'الطلبات' })).toBeInTheDocument()

    // Clicking a group while collapsed expands the sidebar and opens its submenu
    const catalogBtn = screen.getByRole('button', { name: 'الكتالوج' })
    fireEvent.click(catalogBtn)
    expect(catalogBtn).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByRole('button', { name: 'طي القائمة الجانبية' })).toHaveAttribute('aria-expanded', 'true')
  })

  it('opens mobile drawer with portal tokens, navigates on link click, and restores focus on Escape', async () => {
    const onNavigate = vi.fn()
    render(
      <MerchantSidebar
        brandName="دار الحرف"
        items={SAMPLE_ITEMS}
        activePath="/merchant"
        labels={LABELS}
        onNavigate={onNavigate}
      />
    )

    const mobileTrigger = screen.getByRole('button', { name: 'تنقل التاجر (فتح قائمة التاجر)' })
    mobileTrigger.focus()
    fireEvent.click(mobileTrigger)

    const dialog = screen.getByRole('dialog', { name: 'تنقل التاجر' })
    expect(dialog).toBeInTheDocument()
    expect(dialog).toHaveClass('rf-merchant-portal')

    fireEvent.keyDown(dialog, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => {
      expect(document.activeElement).toBe(mobileTrigger)
    })

    // Re-open and select a link inside the mobile drawer -> closes drawer & navigates
    fireEvent.click(mobileTrigger)
    const drawer = screen.getByRole('dialog', { name: 'تنقل التاجر' })
    const drawerOrdersLink = drawer.querySelector('a[href="/merchant/orders"]')
    expect(drawerOrdersLink).not.toBeNull()
    fireEvent.click(drawerOrdersLink!)
    expect(onNavigate).toHaveBeenCalledWith('/merchant/orders')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('propagates RTL direction to portaled mobile drawer and restores focus via close button', async () => {
    const groupedItems: MerchantNavItem[] = [
      { id: 'home', sectionLabel: 'مساحة العمل', label: 'الرئيسية', icon: Home, href: '/merchant' },
      { id: 'orders', sectionLabel: 'المبيعات', label: 'الطلبات', icon: ShoppingCart, href: '/merchant/orders' },
    ]
    render(
      <Direction.Provider dir="rtl">
        <MerchantSidebar
          brandName="دار الحرف"
          items={groupedItems}
          activePath="/merchant"
          labels={LABELS}
          onNavigate={vi.fn()}
        />
      </Direction.Provider>
    )

    expect(screen.getByText('مساحة العمل')).toBeInTheDocument()
    const mobileTrigger = screen.getByRole('button', { name: 'تنقل التاجر (فتح قائمة التاجر)' })
    mobileTrigger.focus()
    fireEvent.click(mobileTrigger)

    const drawer = screen.getByRole('dialog', { name: 'تنقل التاجر' })
    expect(drawer).toHaveAttribute('dir', 'rtl')

    const closeBtn = screen.getByRole('button', { name: 'إغلاق قائمة التاجر' })
    fireEvent.click(closeBtn)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => {
      expect(document.activeElement).toBe(mobileTrigger)
    })
  })
})
