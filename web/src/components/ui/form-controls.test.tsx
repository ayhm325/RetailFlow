import { useState } from 'react'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { beforeAll, describe, expect, it, vi } from 'vitest'

beforeAll(() => {
  if (typeof globalThis.ResizeObserver === 'undefined') {
    globalThis.ResizeObserver = class ResizeObserver {
      observe() {}
      unobserve() {}
      disconnect() {}
    }
  }
})
import { Checkbox } from '@/components/ui/checkbox'
import { FormField } from '@/components/ui/form-field'
import { Label } from '@/components/ui/label'
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group'
import { Switch } from '@/components/ui/switch'

function ControlledCheckboxHarness() {
  const [checked, setChecked] = useState<boolean | 'indeterminate'>('indeterminate')
  return (
    <div className="flex items-center gap-2">
      <Checkbox id="selectAll" checked={checked} onCheckedChange={setChecked} />
      <Label htmlFor="selectAll">Select all</Label>
    </div>
  )
}

function ControlledRadioHarness() {
  const [value, setValue] = useState('cod')
  return (
    <RadioGroup value={value} onValueChange={setValue} aria-label="Payment method">
      <div className="flex items-center gap-2">
        <RadioGroupItem id="pm-cod" value="cod" />
        <Label htmlFor="pm-cod">Cash on Delivery</Label>
      </div>
      <div className="flex items-center gap-2">
        <RadioGroupItem id="pm-card" value="card" />
        <Label htmlFor="pm-card">Card</Label>
      </div>
    </RadioGroup>
  )
}

function ControlledSwitchHarness() {
  const [enabled, setEnabled] = useState(false)
  return (
    <div className="flex items-center gap-2">
      <Switch id="storeOpen" checked={enabled} onCheckedChange={setEnabled} />
      <Label htmlFor="storeOpen">Store open</Label>
    </div>
  )
}

describe('Shared Checkbox primitive', () => {
  it('supports unchecked, checked, indeterminate, controlled cycling, and disabled states', () => {
    render(
      <div dir="rtl">
        <ControlledCheckboxHarness />
        <div className="flex items-center gap-2">
          <Checkbox id="disabledCb" defaultChecked disabled />
          <Label htmlFor="disabledCb">Locked</Label>
        </div>
        <FormField label="Accept terms" required>
          {props => <Checkbox {...props} defaultChecked={false} />}
        </FormField>
      </div>
    )

    const selectAll = screen.getByRole('checkbox', { name: 'Select all' })
    expect(selectAll).toHaveAttribute('data-slot', 'checkbox')
    expect(selectAll).toHaveAttribute('data-state', 'indeterminate')
    expect(selectAll).toHaveAttribute('aria-checked', 'mixed')

    fireEvent.click(selectAll)
    expect(selectAll).toHaveAttribute('data-state', 'checked')
    expect(selectAll).toHaveAttribute('aria-checked', 'true')

    fireEvent.click(selectAll)
    expect(selectAll).toHaveAttribute('data-state', 'unchecked')
    expect(selectAll).toHaveAttribute('aria-checked', 'false')

    const locked = screen.getByRole('checkbox', { name: 'Locked' })
    expect(locked).toBeDisabled()
    expect(locked).toHaveAttribute('data-state', 'checked')
    expect(screen.getByRole('checkbox', { name: 'Accept terms' })).toBeInTheDocument()
  })

  it('submits named value and resets properly inside a native form', () => {
    const onSubmit = vi.fn((e: React.FormEvent<HTMLFormElement>) => {
      e.preventDefault()
      return new FormData(e.currentTarget)
    })

    render(
      <form onSubmit={onSubmit}>
        <Checkbox name="notify" value="yes" aria-label="Notify me" defaultChecked />
        <Checkbox name="requiredOpt" value="1" aria-label="Required option" required />
        <button type="submit">Submit</button>
        <button type="reset">Reset</button>
      </form>
    )

    const notify = screen.getByRole('checkbox', { name: 'Notify me' })
    const requiredOpt = screen.getByRole('checkbox', { name: 'Required option' })
    expect(requiredOpt).toHaveAttribute('aria-required', 'true')

    fireEvent.click(notify)
    expect(notify).toHaveAttribute('data-state', 'unchecked')

    fireEvent.click(screen.getByRole('button', { name: 'Reset' }))
    expect(notify).toHaveAttribute('data-state', 'checked')

    fireEvent.click(screen.getByRole('button', { name: 'Submit' }))
    expect(onSubmit).toHaveBeenCalledTimes(0) // blocked by native required validation

    fireEvent.click(requiredOpt)
    fireEvent.click(screen.getByRole('button', { name: 'Submit' }))
    expect(onSubmit).toHaveBeenCalledTimes(1)
    const data = onSubmit.mock.results[0].value as FormData
    expect(data.get('notify')).toBe('yes')
    expect(data.get('requiredOpt')).toBe('1')
  })
})

describe('Shared RadioGroup primitive', () => {
  it('supports uncontrolled default, controlled mode, disabled items/group, orientation, and form submit', () => {
    const onSubmit = vi.fn((e: React.FormEvent<HTMLFormElement>) => {
      e.preventDefault()
      return new FormData(e.currentTarget)
    })

    render(
      <form onSubmit={onSubmit}>
        <RadioGroup
          name="shipping"
          defaultValue="standard"
          orientation="horizontal"
          required
          aria-label="Shipping"
        >
          <div className="flex items-center gap-2">
            <RadioGroupItem id="sh-std" value="standard" />
            <Label htmlFor="sh-std">Standard</Label>
          </div>
          <div className="flex items-center gap-2">
            <RadioGroupItem id="sh-exp" value="express" />
            <Label htmlFor="sh-exp">Express</Label>
          </div>
          <div className="flex items-center gap-2">
            <RadioGroupItem id="sh-dis" value="drone" disabled />
            <Label htmlFor="sh-dis">Drone</Label>
          </div>
        </RadioGroup>

        <RadioGroup disabled defaultValue="a" aria-label="Disabled group">
          <RadioGroupItem value="a" aria-label="Option A" />
        </RadioGroup>

        <ControlledRadioHarness />
        <button type="submit">Send</button>
      </form>
    )

    const shippingGroup = screen.getByRole('radiogroup', { name: 'Shipping' })
    expect(shippingGroup).toHaveAttribute('data-slot', 'radio-group')
    expect(shippingGroup).toHaveAttribute('aria-orientation', 'horizontal')
    expect(shippingGroup).toHaveAttribute('aria-required', 'true')

    const std = screen.getByRole('radio', { name: 'Standard' })
    const exp = screen.getByRole('radio', { name: 'Express' })
    const drone = screen.getByRole('radio', { name: 'Drone' })
    expect(std).toBeChecked()
    expect(exp).not.toBeChecked()
    expect(drone).toBeDisabled()
    expect(screen.getByRole('radio', { name: 'Option A' })).toBeDisabled()

    fireEvent.click(exp)
    expect(exp).toBeChecked()
    expect(std).not.toBeChecked()

    const card = screen.getByRole('radio', { name: 'Card' })
    fireEvent.click(card)
    expect(card).toBeChecked()

    fireEvent.click(screen.getByRole('button', { name: 'Send' }))
    const data = onSubmit.mock.results[0].value as FormData
    expect(data.get('shipping')).toBe('express')
  })

  it('supports arrow-key focus navigation in vertical RTL mode', async () => {
    render(
      <div dir="rtl">
        <RadioGroup defaultValue="one" orientation="vertical" aria-label="Choices">
          <RadioGroupItem value="one" aria-label="One" />
          <RadioGroupItem value="two" aria-label="Two" />
        </RadioGroup>
      </div>
    )

    const one = screen.getByRole('radio', { name: 'One' })
    const two = screen.getByRole('radio', { name: 'Two' })
    one.focus()
    fireEvent.keyDown(one, { key: 'ArrowDown' })
    await waitFor(() => {
      expect(two).toHaveFocus()
    })
  })
})

describe('Shared Switch primitive', () => {
  it('supports controlled/uncontrolled, disabled, required, RTL thumb class, form submit & reset', () => {
    const onSubmit = vi.fn((e: React.FormEvent<HTMLFormElement>) => {
      e.preventDefault()
      return new FormData(e.currentTarget)
    })

    render(
      <form dir="rtl" onSubmit={onSubmit}>
        <ControlledSwitchHarness />
        <Switch name="alerts" value="on" aria-label="Alerts" defaultChecked required />
        <Switch aria-label="Locked switch" disabled defaultChecked />
        <button type="submit">Save</button>
        <button type="reset">Clear</button>
      </form>
    )

    const storeOpen = screen.getByRole('switch', { name: 'Store open' })
    expect(storeOpen).toHaveAttribute('data-slot', 'switch')
    expect(storeOpen).toHaveAttribute('aria-checked', 'false')
    fireEvent.click(storeOpen)
    expect(storeOpen).toHaveAttribute('aria-checked', 'true')

    const thumb = storeOpen.querySelector('[data-slot="switch-thumb"]')
    expect(thumb?.className).toContain('rtl:data-[state=checked]:-translate-x-4')

    const alerts = screen.getByRole('switch', { name: 'Alerts' })
    expect(alerts).toHaveAttribute('aria-required', 'true')
    expect(alerts).toHaveAttribute('aria-checked', 'true')

    fireEvent.click(alerts)
    expect(alerts).toHaveAttribute('aria-checked', 'false')

    fireEvent.click(screen.getByRole('button', { name: 'Clear' }))
    expect(alerts).toHaveAttribute('aria-checked', 'true')

    fireEvent.click(screen.getByRole('button', { name: 'Save' }))
    const data = onSubmit.mock.results[0].value as FormData
    expect(data.get('alerts')).toBe('on')

    expect(screen.getByRole('switch', { name: 'Locked switch' })).toBeDisabled()
  })
})
