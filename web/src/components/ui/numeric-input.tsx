import * as React from "react"
import { Input } from "@/components/ui/input"
import { normalizeLatinDigits } from "@/lib/format"

export interface NumericInputProps
  extends Omit<React.ComponentProps<typeof Input>, "type" | "onChange"> {
  value: string
  onValueChange: (normalizedValue: string) => void
  allowDecimal?: boolean
}

/**
 * FE-REQ-11 Numeric Input: displays Latin digits (0-9) and normalizes
 * Arabic-Indic / Eastern Arabic-Indic digits at the parsing boundary.
 */
function NumericInput({
  value,
  onValueChange,
  allowDecimal = true,
  inputMode,
  ...props
}: NumericInputProps) {
  const handleChange = (event: React.ChangeEvent<HTMLInputElement>) => {
    const el = event.currentTarget
    const caret = el.selectionStart
    const normalized = normalizeLatinDigits(el.value)
    const pattern = allowDecimal ? /[^0-9.]/g : /[^0-9]/g
    const cleaned = normalized.replace(pattern, "")
    onValueChange(cleaned)
    if (caret !== null && cleaned.length === el.value.length) {
      requestAnimationFrame(() => {
        el.setSelectionRange(caret, caret)
      })
    }
  }

  return (
    <Input
      type="text"
      inputMode={inputMode ?? (allowDecimal ? "decimal" : "numeric")}
      dir="ltr"
      value={value}
      onChange={handleChange}
      {...props}
    />
  )
}

export { NumericInput }
