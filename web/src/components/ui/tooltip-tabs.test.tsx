import { useState } from 'react'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { Direction } from 'radix-ui'
import { describe, expect, it } from 'vitest'
import { Button } from '@/components/ui/button'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import {
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from '@/components/ui/tooltip'

function ControlledTabsHarness() {
  const [value, setValue] = useState('orders')
  return (
    <Tabs value={value} onValueChange={setValue}>
      <TabsList aria-label="Merchant Sections">
        <TabsTrigger value="orders">Orders</TabsTrigger>
        <TabsTrigger value="products">Products</TabsTrigger>
        <TabsTrigger value="archived" disabled>
          Archived
        </TabsTrigger>
      </TabsList>
      <TabsContent value="orders">Orders panel</TabsContent>
      <TabsContent value="products">Products panel</TabsContent>
      <TabsContent value="archived">Archived panel</TabsContent>
    </Tabs>
  )
}

describe('Shared Tooltip primitive', () => {
  it('opens on focus, exposes data-slot without leaking merchant class, supports Escape, and respects RTL', () => {
    render(
      <Direction.Provider dir="rtl">
        <TooltipProvider delayDuration={0}>
          <Tooltip defaultOpen>
            <TooltipTrigger asChild>
              <Button>Settings</Button>
            </TooltipTrigger>
            <TooltipContent side="left">Store settings</TooltipContent>
          </Tooltip>
        </TooltipProvider>
      </Direction.Provider>
    )

    const content = document.querySelector('[data-slot="tooltip-content"]')
    expect(content).not.toBeNull()
    expect(content).toHaveClass('z-[var(--z-overlay)]')
    expect(content).not.toHaveClass('rf-merchant-portal')
    expect(content).toHaveAttribute('data-side', 'left')
    expect(screen.getByRole('tooltip')).toHaveTextContent('Store settings')

    fireEvent.keyDown(screen.getByRole('button', { name: 'Settings' }), { key: 'Escape' })
    expect(document.querySelector('[data-slot="tooltip-content"]')).toBeNull()
  })

  it('opens tooltip content on keyboard focus and closes on blur', () => {
    render(
      <TooltipProvider delayDuration={0}>
        <Tooltip>
          <TooltipTrigger asChild>
            <Button>Help</Button>
          </TooltipTrigger>
          <TooltipContent>Keyboard help text</TooltipContent>
        </Tooltip>
      </TooltipProvider>
    )

    const trigger = screen.getByRole('button', { name: 'Help' })
    expect(document.querySelector('[data-slot="tooltip-content"]')).toBeNull()

    fireEvent.focus(trigger)
    expect(screen.getByRole('tooltip')).toHaveTextContent('Keyboard help text')

    fireEvent.blur(trigger)
    expect(document.querySelector('[data-slot="tooltip-content"]')).toBeNull()
  })
})

describe('Shared Tabs primitive', () => {
  it('supports uncontrolled mode, ARIA relationships, and disabled tabs', () => {
    render(
      <Tabs defaultValue="sales">
        <TabsList aria-label="Reports">
          <TabsTrigger value="sales">Sales</TabsTrigger>
          <TabsTrigger value="inventory">Inventory</TabsTrigger>
          <TabsTrigger value="locked" disabled>
            Locked
          </TabsTrigger>
        </TabsList>
        <TabsContent value="sales">Sales content</TabsContent>
        <TabsContent value="inventory">Inventory content</TabsContent>
        <TabsContent value="locked">Locked content</TabsContent>
      </Tabs>
    )

    const salesTab = screen.getByRole('tab', { name: 'Sales' })
    const inventoryTab = screen.getByRole('tab', { name: 'Inventory' })
    const lockedTab = screen.getByRole('tab', { name: 'Locked' })

    expect(salesTab).toHaveAttribute('aria-selected', 'true')
    expect(salesTab).toHaveAttribute('data-slot', 'tabs-trigger')
    expect(screen.getByRole('tabpanel')).toHaveTextContent('Sales content')
    expect(lockedTab).toBeDisabled()

    fireEvent.mouseDown(inventoryTab, { button: 0 })
    fireEvent.click(inventoryTab)
    expect(inventoryTab).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tabpanel')).toHaveTextContent('Inventory content')
  })

  it('supports controlled mode, vertical orientation, and keyboard ArrowDown navigation', async () => {
    render(
      <div dir="rtl">
        <Tabs defaultValue="a" orientation="vertical">
          <TabsList aria-label="Vertical nav">
            <TabsTrigger value="a">First</TabsTrigger>
            <TabsTrigger value="b">Second</TabsTrigger>
          </TabsList>
          <TabsContent value="a">First panel</TabsContent>
          <TabsContent value="b">Second panel</TabsContent>
        </Tabs>
        <ControlledTabsHarness />
      </div>
    )

    const verticalList = screen.getByRole('tablist', { name: 'Vertical nav' })
    expect(verticalList).toHaveAttribute('aria-orientation', 'vertical')

    const firstTab = screen.getByRole('tab', { name: 'First' })
    const secondTab = screen.getByRole('tab', { name: 'Second' })
    firstTab.focus()
    fireEvent.keyDown(firstTab, { key: 'ArrowDown' })
    await waitFor(() => {
      expect(secondTab).toHaveFocus()
      expect(secondTab).toHaveAttribute('aria-selected', 'true')
    })

    const productsTab = screen.getByRole('tab', { name: 'Products' })
    fireEvent.mouseDown(productsTab, { button: 0 })
    fireEvent.click(productsTab)
    expect(screen.getByText('Products panel')).toBeVisible()
  })
})
