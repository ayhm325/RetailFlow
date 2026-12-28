import { useState } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Button } from '@/components/ui/button'
import {
  Popover,
  PopoverContent,
  PopoverTitle,
  PopoverTrigger,
} from '@/components/ui/popover'
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetFooter,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '@/components/ui/sheet'

function ControlledSheetHarness({ side = 'end' }: { side?: 'start' | 'end' | 'top' | 'bottom' }) {
  const [open, setOpen] = useState(false)
  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>
        <Button>Open sheet</Button>
      </SheetTrigger>
      <SheetContent side={side}>
        <SheetHeader>
          <SheetTitle>Filter Drawer</SheetTitle>
          <SheetDescription>Configure filters safely.</SheetDescription>
        </SheetHeader>
        <div>Body content</div>
        <SheetFooter>
          <SheetClose asChild>
            <Button variant="outline">Cancel</Button>
          </SheetClose>
        </SheetFooter>
      </SheetContent>
    </Sheet>
  )
}

describe('Shared Sheet primitive', () => {
  it('supports trigger open, logical side attribute, header/footer, theme isolation, and Escape close', () => {
    render(
      <div dir="rtl">
        <ControlledSheetHarness side="start" />
      </div>
    )

    expect(document.querySelector('[data-slot="sheet-content"]')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Open sheet' }))
    const content = document.querySelector('[data-slot="sheet-content"]')
    const overlay = document.querySelector('[data-slot="sheet-overlay"]')

    expect(content).not.toBeNull()
    expect(content).toHaveAttribute('data-side', 'start')
    expect(content).toHaveClass('z-[var(--z-overlay)]')
    expect(content).not.toHaveClass('rf-merchant-portal')
    expect(overlay).toHaveClass('z-[var(--z-overlay)]')
    expect(screen.getByRole('dialog', { name: 'Filter Drawer' })).toBeVisible()
    expect(screen.getByText('Configure filters safely.')).toBeVisible()
    expect(screen.getByText('Body content')).toBeVisible()

    fireEvent.keyDown(document.activeElement ?? document.body, { key: 'Escape' })
    expect(document.querySelector('[data-slot="sheet-content"]')).toBeNull()
  })

  it('supports all four sides (start, end, top, bottom)', () => {
    const { rerender } = render(
      <Sheet open>
        <SheetContent side="top">
          <SheetTitle>Top Sheet</SheetTitle>
          <SheetDescription>Top drawer</SheetDescription>
        </SheetContent>
      </Sheet>
    )
    expect(document.querySelector('[data-slot="sheet-content"]')).toHaveAttribute('data-side', 'top')

    rerender(
      <Sheet open>
        <SheetContent side="bottom">
          <SheetTitle>Bottom Sheet</SheetTitle>
          <SheetDescription>Bottom drawer</SheetDescription>
        </SheetContent>
      </Sheet>
    )
    expect(document.querySelector('[data-slot="sheet-content"]')).toHaveAttribute('data-side', 'bottom')

    rerender(
      <Sheet open>
        <SheetContent side="end">
          <SheetTitle>End Sheet</SheetTitle>
          <SheetDescription>End drawer</SheetDescription>
        </SheetContent>
      </Sheet>
    )
    expect(document.querySelector('[data-slot="sheet-content"]')).toHaveAttribute('data-side', 'end')
  })

  it('allows nested Popover inside Sheet and closes Popover first on Escape', () => {
    render(
      <Sheet defaultOpen>
        <SheetContent>
          <SheetTitle>Sheet with Popover</SheetTitle>
          <SheetDescription>Nested overlay test</SheetDescription>
          <Popover>
            <PopoverTrigger asChild>
              <Button>Open nested popover</Button>
            </PopoverTrigger>
            <PopoverContent>
              <PopoverTitle>Nested info</PopoverTitle>
            </PopoverContent>
          </Popover>
        </SheetContent>
      </Sheet>
    )

    fireEvent.click(screen.getByRole('button', { name: 'Open nested popover' }))
    expect(screen.getByText('Nested info')).toBeVisible()

    // First Escape closes only the Popover
    fireEvent.keyDown(document.activeElement ?? document.body, { key: 'Escape' })
    expect(screen.queryByText('Nested info')).toBeNull()
    expect(screen.getByRole('dialog', { name: 'Sheet with Popover' })).toBeVisible()

    // Second Escape closes the Sheet
    fireEvent.keyDown(document.activeElement ?? document.body, { key: 'Escape' })
    expect(screen.queryByRole('dialog', { name: 'Sheet with Popover' })).toBeNull()
  })
})
