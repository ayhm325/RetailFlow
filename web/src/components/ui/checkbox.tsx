"use client"

import * as React from "react"
import { cn } from "cn"
import { CheckIcon, MinusIcon } from "lucide-react"
import { Checkbox as CheckboxPrimitive } from "radix-ui"

function CheckboxIndicator({
  className,
  ...props
}: React.ComponentProps<typeof CheckboxPrimitive.Indicator>) {
  return (
    <CheckboxPrimitive.Indicator
      data-slot="checkbox-indicator"
      className={cn(
        "group/indicator flex items-center justify-center text-current transition-none",
        className
      )}
      {...props}
    />
  )
}

function Checkbox({
  className,
  children,
  ...props
}: React.ComponentProps<typeof CheckboxPrimitive.Root>) {
  return (
    <CheckboxPrimitive.Root
      data-slot="checkbox"
      className={cn(
        "peer group/checkbox inline-flex size-4 shrink-0 cursor-pointer items-center justify-center rounded-[4px] border border-input bg-card text-primary-foreground shadow-xs transition-[background-color,border-color,box-shadow] duration-150 outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-destructive/20 data-[state=checked]:border-primary data-[state=checked]:bg-primary data-[state=indeterminate]:border-primary data-[state=indeterminate]:bg-primary",
        className
      )}
      {...props}
    >
      {children ?? (
        <CheckboxIndicator>
          <CheckIcon
            className="hidden size-3.5 stroke-[2.5] group-data-[state=checked]/checkbox:block"
            aria-hidden="true"
          />
          <MinusIcon
            className="hidden size-3.5 stroke-[2.5] group-data-[state=indeterminate]/checkbox:block"
            aria-hidden="true"
          />
        </CheckboxIndicator>
      )}
    </CheckboxPrimitive.Root>
  )
}

export { Checkbox, CheckboxIndicator }
