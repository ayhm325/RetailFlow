import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { Home, Package, Settings, ShoppingCart } from 'lucide-react'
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
    fireEvent.click(toggle)

    expect(screen.getByRole('button', { name: 'توسيع القائمة الجانبية' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'الطلبات' })).toBeInTheDocument()

    // Clicking a group while collapsed expands the sidebar and opens its submenu
    const catalogBtn = screen.getByRole('button', { name: 'الكتالوج' })
    fireEvent.click(catalogBtn)
    expect(catalogBtn).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByRole('button', { name: 'طي القائمة الجانبية' })).toBeInTheDocument()
  })

  it('opens mobile drawer and restores focus on Escape', async () => {
    render(
      <MerchantSidebar
        brandName="دار الحرف"
        items={SAMPLE_ITEMS}
        activePath="/merchant"
        labels={LABELS}
        onNavigate={vi.fn()}
      />
    )

    const mobileTrigger = screen.getByRole('button', { name: 'فتح قائمة التاجر' })
    mobileTrigger.focus()
    fireEvent.click(mobileTrigger)

    const dialog = screen.getByRole('dialog', { name: 'تنقل التاجر' })
    expect(dialog).toBeInTheDocument()

    fireEvent.keyDown(dialog, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => {
      expect(document.activeElement).toBe(mobileTrigger)
    })
  })
})
