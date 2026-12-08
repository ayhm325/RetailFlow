import { useState } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NumericInput } from '@/components/ui/numeric-input'
import { Separator } from '@/components/ui/separator'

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
})
