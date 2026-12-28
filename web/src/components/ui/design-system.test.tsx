import { useState } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NumericInput } from '@/components/ui/numeric-input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select'
import { Separator } from '@/components/ui/separator'
import {
  Toast,
  ToastProvider,
  ToastTitle,
  ToastViewport,
} from '@/components/ui/toast'

function NumericHarness() {
  const [val, setVal] = useState('28.50')
  return (
    <div>
      <Label htmlFor="qtyInput">Quantity</Label>
      <NumericInput
        id="qtyInput"
        value={val}
        onValueChange={setVal}
      />
      <Label htmlFor="nameInput">Store Name</Label>
      <Input id="nameInput" defaultValue="دار الحرف" />
    </div>
  )
}

describe('RetailFlow Design System Foundation components', () => {
  it('renders Button variants and disabled state with accessible name', () => {
    render(
      <div>
        <Button>تأكيد الطلب</Button>
        <Button variant="secondary" disabled>
          غير متاح
        </Button>
      </div>
    )
    expect(screen.getByRole('button', { name: 'تأكيد الطلب' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'غير متاح' })).toBeDisabled()
  })

  it('normalizes Arabic-Indic and Eastern Arabic digits in NumericInput without altering ordinary Input', () => {
    render(<NumericHarness />)
    const numInput = screen.getByLabelText('Quantity') as HTMLInputElement
    const textInput = screen.getByLabelText('Store Name') as HTMLInputElement

    fireEvent.change(numInput, { target: { value: '١٢٥.٥٠' } })
    expect(numInput.value).toBe('125.50')

    fireEvent.change(numInput, { target: { value: '۱۲۳abc.۴' } })
    expect(numInput.value).toBe('123.4')

    fireEvent.change(textInput, { target: { value: 'متجر ١' } })
    expect(textInput.value).toBe('متجر ١')
  })

  it('renders Card, Badge, and Separator semantics', () => {
    render(
      <Card>
        <CardHeader>
          <CardTitle>ملخص الطلب</CardTitle>
        </CardHeader>
        <Separator />
        <CardContent>
          <Badge variant="warning">◐ دفع عند الاستلام</Badge>
        </CardContent>
      </Card>
    )
    expect(screen.getByText('ملخص الطلب')).toBeInTheDocument()
    expect(screen.getByText('◐ دفع عند الاستلام')).toBeInTheDocument()
  })

  it('keeps DropdownMenu theme-isolated and binds overlay/toast z-index tokens without dead animate utilities', async () => {
    render(
      <div>
        <DropdownMenu open>
          <DropdownMenuTrigger asChild>
            <Button>Menu</Button>
          </DropdownMenuTrigger>
          <DropdownMenuContent>
            <DropdownMenuItem variant="destructive">Delete</DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>

        <Dialog open>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>Confirm</DialogTitle>
              <DialogDescription>Check overlay tokens</DialogDescription>
            </DialogHeader>
          </DialogContent>
        </Dialog>

        <Select open defaultValue="a">
          <SelectTrigger aria-label="Choice">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="a">Alpha</SelectItem>
          </SelectContent>
        </Select>

        <ToastProvider>
          <Toast open>
            <ToastTitle>Saved</ToastTitle>
          </Toast>
          <ToastViewport />
        </ToastProvider>
      </div>
    )

    const menu = await document.querySelector('[data-slot="dropdown-menu-content"]')
    const dialogOverlay = document.querySelector('[data-slot="dialog-overlay"]')
    const dialogContent = document.querySelector('[data-slot="dialog-content"]')
    const selectContent = document.querySelector('[data-slot="select-content"]')
    const toastViewport = document.querySelector('[data-slot="toast-viewport"]')
    const toastRoot = document.querySelector('[data-slot="toast"]')

    expect(menu).not.toBeNull()
    expect(menu).not.toHaveClass('rf-merchant-portal')
    expect(menu).toHaveClass('z-[var(--z-overlay)]')
    expect(menu?.className).not.toMatch(/\banimate-(?:in|out)\b/)

    expect(dialogOverlay).toHaveClass('z-[var(--z-overlay)]')
    expect(dialogOverlay?.className).not.toMatch(/\banimate-(?:in|out)\b/)
    expect(dialogContent).toHaveClass('z-[var(--z-overlay)]')
    expect(dialogContent?.className).not.toMatch(/\banimate-(?:in|out)\b/)

    expect(selectContent).toHaveClass('z-[var(--z-overlay)]')
    expect(selectContent?.className).not.toMatch(/\banimate-(?:in|out)\b/)

    expect(toastViewport).toHaveClass('z-[var(--z-toast)]')
    expect(toastRoot?.className).not.toMatch(/\banimate-(?:in|out)\b/)
  })
})
