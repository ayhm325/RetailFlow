"use client"

import * as React from "react"
import { cn } from "cn"
import { CircleIcon } from "lucide-react"
import { RadioGroup as RadioGroupPrimitive } from "radix-ui"

function RadioGroup({
  className,
  orientation = "vertical",
  ...props
}: React.ComponentProps<typeof RadioGroupPrimitive.Root>) {
  return (
    <RadioGroupPrimitive.Root
      data-slot="radio-group"
      orientation={orientation}
      className={cn(
        "flex gap-2.5",
        orientation === "horizontal" ? "flex-row flex-wrap items-center" : "flex-col",
        className
      )}
      {...props}
    />
  )
}

function RadioGroupIndicator({
  className,
  ...props
}: React.ComponentProps<typeof RadioGroupPrimitive.Indicator>) {
  return (
    <RadioGroupPrimitive.Indicator
      data-slot="radio-group-indicator"
      className={cn("relative flex items-center justify-center", className)}
      {...props}
    >
      <CircleIcon
        className="size-2 fill-primary text-primary"
        aria-hidden="true"
      />
    </RadioGroupPrimitive.Indicator>
  )
}

function RadioGroupItem({
  className,
  children,
  ...props
}: React.ComponentProps<typeof RadioGroupPrimitive.Item>) {
  return (
    <RadioGroupPrimitive.Item
      data-slot="radio-group-item"
      className={cn(
        "aspect-square size-4 shrink-0 cursor-pointer rounded-full border border-input bg-card text-primary shadow-xs transition-[border-color,box-shadow] duration-150 outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-destructive/20 data-[state=checked]:border-primary",
        className
      )}
      {...props}
    >
      {children ?? <RadioGroupIndicator />}
    </RadioGroupPrimitive.Item>
  )
}

export { RadioGroup, RadioGroupIndicator, RadioGroupItem }
