import * as React from "react"
import { type VariantProps } from "class-variance-authority"
import { cn } from "cn"
import { Slot } from "radix-ui"
import SpecularButton, { type SpecularButtonProps, type SpecularButtonSize } from "@/components/SpecularButton"
import { buttonVariants } from "@/components/ui/variants"

export type ButtonEffect = "default" | "subtle" | "specular"

const SPECULAR_VARIANT_MAP: Record<
  NonNullable<VariantProps<typeof buttonVariants>["variant"]>,
  Pick<SpecularButtonProps, "tint" | "tintOpacity" | "textColor" | "lineColor" | "baseColor">
> = {
  default: {
    tint: "var(--primary)",
    tintOpacity: 0.94,
    textColor: "var(--primary-foreground)",
    lineColor: "var(--specular-rim)",
    baseColor: "var(--specular-base)",
  },
  secondary: {
    tint: "var(--secondary)",
    tintOpacity: 0.94,
    textColor: "var(--secondary-foreground)",
    lineColor: "var(--specular-rim)",
    baseColor: "var(--specular-base)",
  },
  destructive: {
    tint: "var(--destructive)",
    tintOpacity: 0.94,
    textColor: "var(--destructive-foreground)",
    lineColor: "var(--specular-rim)",
    baseColor: "var(--specular-base)",
  },
  outline: {
    tint: "var(--card)",
    tintOpacity: 0.88,
    textColor: "var(--foreground)",
    lineColor: "var(--primary)",
    baseColor: "var(--specular-base)",
  },
  ghost: {
    tint: "var(--well)",
    tintOpacity: 0.65,
    textColor: "var(--foreground)",
    lineColor: "var(--primary)",
    baseColor: "var(--specular-base)",
  },
  link: {
    tint: "var(--card)",
    tintOpacity: 0.35,
    textColor: "var(--primary)",
    lineColor: "var(--primary)",
    baseColor: "var(--specular-base)",
  },
}

const SPECULAR_SIZE_MAP: Record<NonNullable<VariantProps<typeof buttonVariants>["size"]>, SpecularButtonSize> = {
  default: "md",
  sm: "sm",
  lg: "lg",
  icon: "icon",
}

function Button({
  className,
  variant = "default",
  size = "default",
  effect = "default",
  specularProps,
  asChild = false,
  ...props
}: React.ComponentProps<"button"> &
  VariantProps<typeof buttonVariants> & {
    asChild?: boolean
    effect?: ButtonEffect
    specularProps?: Partial<Omit<SpecularButtonProps, "children" | "size" | "type" | "disabled" | "onClick" | "className">>
  }) {
  if (effect === "specular") {
    const resolvedVariant = variant ?? "default"
    const resolvedSize = size ?? "default"
    const themePreset = SPECULAR_VARIANT_MAP[resolvedVariant]
    return (
      <SpecularButton
        asChild={asChild}
        data-slot="button"
        data-variant={resolvedVariant}
        data-size={resolvedSize}
        data-effect="specular"
        size={SPECULAR_SIZE_MAP[resolvedSize]}
        className={className}
        {...themePreset}
        {...specularProps}
        {...props}
      />
    )
  }

  const Comp = asChild ? Slot.Root : "button"

  return (
    <Comp
      data-slot="button"
      data-variant={variant}
      data-size={size}
      data-effect={effect}
      className={cn(
        buttonVariants({ variant, size }),
        effect === "subtle" && "rf-specular-subtle",
        className
      )}
      {...props}
    />
  )
}

export { Button }
