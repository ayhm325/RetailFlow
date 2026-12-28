import { useState } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { beforeAll, describe, expect, it } from 'vitest'

beforeAll(() => {
  if (typeof globalThis.ResizeObserver === 'undefined') {
    globalThis.ResizeObserver = class ResizeObserver {
      observe() {}
      unobserve() {}
      disconnect() {}
    }
  }
})
import { Button } from '@/components/ui/button'
import {
  Popover,
  PopoverAnchor,
  PopoverArrow,
  PopoverClose,
  PopoverContent,
  PopoverDescription,
  PopoverTitle,
  PopoverTrigger,
} from '@/components/ui/popover'

function ControlledPopoverHarness() {
  const [open, setOpen] = useState(false)
  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverAnchor asChild>
        <div data-testid="anchor">Anchor</div>
      </PopoverAnchor>
      <PopoverTrigger asChild>
        <Button>Toggle controlled</Button>
      </PopoverTrigger>
      <PopoverContent side="bottom" align="start" sideOffset={8}>
        <PopoverTitle>Quick config</PopoverTitle>
        <PopoverDescription>Adjust contextual settings.</PopoverDescription>
        <PopoverClose asChild>
          <Button size="sm" variant="outline">
            Done
          </Button>
        </PopoverClose>
        <PopoverArrow />
      </PopoverContent>
    </Popover>
  )
}

describe('Shared Popover primitive', () => {
  it('supports uncontrolled open/close, data-slot, theme isolation, and Escape dismissal', () => {
    render(
      <div dir="rtl">
        <Popover>
          <PopoverTrigger asChild>
            <Button>Open info</Button>
          </PopoverTrigger>
          <PopoverContent>
            <PopoverTitle>Details</PopoverTitle>
            <PopoverDescription>Anchored contextual panel.</PopoverDescription>
          </PopoverContent>
        </Popover>
      </div>
    )

    expect(document.querySelector('[data-slot="popover-content"]')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Open info' }))
    const content = document.querySelector('[data-slot="popover-content"]')
    expect(content).not.toBeNull()
    expect(content).toHaveClass('z-[var(--z-overlay)]')
    expect(content).not.toHaveClass('rf-merchant-portal')
    expect(screen.getByText('Details')).toBeVisible()
    expect(screen.getByText('Anchored contextual panel.')).toBeVisible()

    fireEvent.keyDown(document.activeElement ?? document.body, { key: 'Escape' })
    expect(document.querySelector('[data-slot="popover-content"]')).toBeNull()
  })

  it('supports controlled mode, custom anchor, arrow, and PopoverClose', () => {
    render(<ControlledPopoverHarness />)

    fireEvent.click(screen.getByRole('button', { name: 'Toggle controlled' }))
    expect(screen.getByText('Quick config')).toBeVisible()
    expect(document.querySelector('[data-slot="popover-arrow"]')).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Done' }))
    expect(screen.queryByText('Quick config')).toBeNull()
  })

  it('supports defaultOpen state', () => {
    render(
      <Popover defaultOpen>
        <PopoverTrigger asChild>
          <Button>Trigger</Button>
        </PopoverTrigger>
        <PopoverContent>Initially visible popover</PopoverContent>
      </Popover>
    )

    expect(screen.getByText('Initially visible popover')).toBeVisible()
  })
})
